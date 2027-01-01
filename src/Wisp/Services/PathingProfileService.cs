using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Persistence;

namespace Wisp.Services
{
    // 0.22.0 (docs/PER-CHARACTER-DESIGN.md): named Pathing profiles, and with PerCharacter on a layer per character over the one
    // it uses. What's live is in Pathing itself, and in the hide service for Restore; the files are written when it's left.
    //
    // A swap: write down what's on (if that fails, nothing changes), record the new one as "being applied", then set only the
    // categories that differ. Wisp's own routes are taken out first and shown again after (HuntService.ForgetRoutes). "Being
    // applied" is cleared once Pathing and Wisp have had time to save; a start that still finds it applies the profile again
    // instead of taking a half-changed state for the player's.
    //
    // Blish-free, so the test project links it. Everything runs on the main thread, except the file work, and in the hide
    // service's one-at-a-time turn.
    public sealed class PathingProfileService : IDisposable
    {
        public const string FirstName = "Main";

        // Pathing saves every 5 seconds, and so does Wisp after a change.
        private const double SettleSeconds = 10;
        private const double FileRetrySeconds = 30;
        private const double PathingRetrySeconds = 3;
        private const int MaxFailedPasses = 3;

        private const string CouldntSave = "Couldn't save the profile you have now, so nothing was changed";
        private const string StillFinishing = "Still finishing the last change; try again in a moment";

        private readonly IPathingBridge pathingBridge;
        private readonly IHuntService huntService;
        private readonly IPathingHideService hideService;
        private readonly IPathingProfileStore store;
        private readonly Func<PackItemsMode> mode;
        private readonly Func<string> characterName;
        private readonly Func<Task> toMainThread;
        private readonly Action<string> logInfo;

        private PathingProfileIndex index = NewIndex();
        private bool loaded;

        // The live profile and layer as last saved or loaded; null until they're needed. The layer is null when there is none.
        private PathingChoices liveProfile;
        private PathingChoices liveLayer;
        private bool liveProfileSaved;

        // What's live hasn't been (wholly) put on in Pathing yet.
        private bool redo;
        private bool passRunning;
        private bool loadingSeen;
        private int failedPasses;

        private double settled;
        private double wait;
        private string note;
        private bool disposed;

        private int? countedVersion;
        private Stopwatch sinceCount;

        public PathingProfileService(IPathingBridge pathingBridge, IHuntService huntService, IPathingHideService hideService, IPathingProfileStore store, Func<PackItemsMode> mode, Func<string> characterName, Func<Task> toMainThread, Action<string> logInfo)
        {
            this.pathingBridge = pathingBridge;
            this.huntService = huntService;
            this.hideService = hideService;
            this.store = store;
            this.mode = mode;
            this.characterName = characterName;
            this.toMainThread = toMainThread ?? (() => Task.CompletedTask);
            this.logInfo = logInfo ?? (_ => { });
        }

        public IReadOnlyList<PathingProfileEntry> Profiles => this.index.Profiles;

        public PathingProfileEntry Loaded => this.index.Find(this.index.Live);

        public bool PerCharacter => this.index.PerCharacter;

        // Whose changes are on top now; null when there's no such character.
        public string LiveCharacter => this.index.LiveCharacter;

        // The id, or null for "the loaded one".
        public string NewCharacters => this.index.NewCharacters;

        // 0.28.0: by character, the name of the profile it used last; null when that isn't known.
        public IEnumerable<KeyValuePair<string, string>> Characters => this.index.Characters.Select(c => new KeyValuePair<string, string>(c.Key, this.index.Find(c.Value.Profile)?.Name));

        // Who's in the game now; empty at character select. Not LiveCharacter while a switch waits, or on Leave alone.
        public string Playing => this.characterName();

        // How many categories this character has different from the profile; null when that isn't known (yet).
        public int? LayerCount { get; private set; }

        // The last change's result line, or null.
        public string LastResult { get; private set; }

        // Null when the profiles can be changed; otherwise a short reason, for a tooltip.
        public string Unavailable => !this.loaded ? "Your saved profiles can't be read right now." : this.hideService.Unavailable;

        private static PathingProfileIndex NewIndex()
        {
            var id = PathingProfileIndex.NewId();
            return new PathingProfileIndex { Live = id, Profiles = { new PathingProfileEntry { Id = id, Name = FirstName } } };
        }

        // Reads which profiles there are. Not when they can't be read right now: Update tries again.
        public void Load()
        {
            var status = this.store.LoadIndex(out var saved);
            if (status == StoreRead.Failed)
            {
                this.wait = FileRetrySeconds;
                return;
            }

            this.loaded = true;

            if (saved is null)
            {
                return;
            }

            this.index = saved;
            this.redo = saved.Applying;

            if (status == StoreRead.Unreadable)
            {
                this.LastResult = $"The list of profiles was lost. Your profiles are back; what's on now is \"{this.Loaded.Name}\"";
            }
        }

        // Every frame. Does nothing while there's one profile for everyone.
        public void Update(double seconds)
        {
            if (this.passRunning && this.pathingBridge.IsLoading)
            {
                this.loadingSeen = true;
            }

            if (this.disposed)
            {
                return;
            }

            this.wait = Math.Max(0, this.wait - seconds);

            if (!this.loaded)
            {
                if (this.wait <= 0)
                {
                    this.Load();
                }

                return;
            }

            var name = this.index.PerCharacter ? this.characterName() : null;
            var switchTo = string.IsNullOrWhiteSpace(name) || name == this.index.LiveCharacter ? null : name;

            if ((!this.redo && switchTo is null && !this.index.Applying) || this.wait > 0 || this.hideService.Busy || !this.pathingBridge.IsTreeReady)
            {
                return;
            }

            // Also on Leave alone: it's over, and the player's changes after it are theirs. A swap that wasn't finished isn't
            // finished then either: that could be weeks later, over everything they've changed since.
            var leaveAlone = this.mode() == PackItemsMode.LeaveAlone;
            if (this.redo ? leaveAlone : this.index.Applying && (this.settled += seconds) >= SettleSeconds)
            {
                this.Start(async () =>
                {
                    var next = this.index.Clone();
                    next.Applying = false;
                    var saved = await this.CommitAsync(next);
                    this.redo = this.redo && !saved;
                    return (saved, null);
                });
            }
            else if (leaveAlone)
            {
                return;
            }
            else if (this.redo)
            {
                this.Start(async () => (await this.ApplyLiveAsync(false), null));
            }
            else if (switchTo != null)
            {
                this.Start(() => this.SwitchCharacterAsync(switchTo));
            }
        }

        public Task<string> LoadProfileAsync(string id) => this.RunAsync(async () =>
        {
            if (this.index.Find(id) is null || id == this.index.Live)
            {
                return this.LastResult;
            }

            var next = this.index.Clone();
            SetLive(next, id);
            return await this.SwitchAsync(next, true) ?? $"Loaded {this.Loaded.Name}";
        });

        // New profile: from what's on now, layer included, and on to it.
        public Task<string> CopyAsync() => this.RunAsync(async () =>
        {
            if (!await this.CaptureAsync())
            {
                return CouldntSave;
            }

            var next = this.index.Clone();
            var from = this.Loaded.Name;
            var copy = new PathingProfileEntry { Id = PathingProfileIndex.NewId(), Name = PathingChoices.UniqueName(from + " copy", next.Profiles.Select(p => p.Name)) };
            next.Profiles.Add(copy);
            SetLive(next, copy.Id);

            var choices = this.Merged();
            choices.Name = copy.Name;

            if (!await this.SaveAsync(copy.Id, null, choices) || !await this.CommitAsync(next))
            {
                return "Couldn't save the new profile, so nothing was changed";
            }

            this.SetLiveChoices(choices, this.liveLayer is null ? null : new PathingChoices());
            return $"{copy.Name} has what's on now, and you're on it";
        });

        public Task<string> RenameAsync(string id, string name) => this.RunAsync(async () =>
        {
            var next = this.index.Clone();
            var entry = next.Find(id);
            if (entry is null)
            {
                return this.LastResult;
            }

            entry.Name = string.IsNullOrWhiteSpace(name) ? entry.Name : PathingChoices.UniqueName(name, next.Profiles.Where(p => p != entry).Select(p => p.Name));
            return await this.CommitAsync(next) ? $"The profile is called {entry.Name}" : "Couldn't save the name";
        });

        // Deletes the loaded one and loads the first of the others, for every character that used it.
        public Task<string> DeleteAsync() => this.RunAsync(async () =>
        {
            var next = this.index.Clone();
            var gone = next.Find(next.Live);
            _ = next.Profiles.Remove(gone);

            if (next.Profiles.Count == 0)
            {
                return "The last profile can't be deleted";
            }

            SetLive(next, next.Profiles[0].Id);
            next.NewCharacters = next.NewCharacters == gone.Id ? null : next.NewCharacters;

            foreach (var character in next.Characters.Values.Where(c => c.Profile == gone.Id))
            {
                character.Profile = next.Live;
            }

            var files = next.Characters.Values.Select(c => (gone.Id, c.Id)).Concat(new[] { (gone.Id, (string)null) }).ToList();
            return await this.SwitchAsync(next, false, files) ?? $"Deleted {gone.Name}. You're on {this.Loaded.Name} now";
        });

        public Task<string> SetPerCharacterAsync(bool on) => this.RunAsync(async () =>
        {
            if (on == this.index.PerCharacter)
            {
                return this.LastResult;
            }

            // On: what's on now is the profile. Off: what's on now, layer included, is too.
            if (!await this.MergeAsync())
            {
                return CouldntSave;
            }

            var next = this.index.Clone();
            next.PerCharacter = on;
            next.LiveCharacter = null;

            // Changes that are part of the profile now mustn't be there when it's turned on again.
            var live = this.index.LiveCharacter;
            if ((live != null && !await this.DeleteAsync(this.index.Live, this.index.CharacterOf(live).Id)) || !await this.CommitAsync(next))
            {
                return on ? CouldntSave : $"Couldn't turn it off. This character's changes are part of {this.Loaded.Name} already";
            }

            this.liveLayer = null;

            if (on && !string.IsNullOrWhiteSpace(this.characterName()))
            {
                // If this fails, Update tries again.
                _ = await this.SwitchCharacterAsync(this.characterName());
            }

            return on ? "Each character keeps its own changes now" : $"Every character uses {this.Loaded.Name} now";
        });

        public Task<string> SetNewCharactersAsync(string id) => this.RunAsync(async () =>
        {
            var next = this.index.Clone();
            next.NewCharacters = next.Find(id)?.Id;
            return await this.CommitAsync(next) ? $"New characters start with {next.Find(next.NewCharacters)?.Name ?? "the loaded profile"}" : "Couldn't save that";
        });

        // The live character's changes become the profile's.
        public Task<string> AddLayerToProfileAsync() => this.RunAsync(async () =>
            await this.MergeAsync() ? $"Added this character's changes to {this.Loaded.Name}" : CouldntSave);

        // Back to the profile, without the live character's changes.
        public Task<string> DropLayerAsync() => this.RunAsync(async () =>
        {
            if (this.index.LiveCharacter is null)
            {
                return this.LastResult;
            }

            var layer = (this.index.Live, this.index.CharacterOf(this.index.LiveCharacter).Id);
            return await this.SwitchAsync(this.index.Clone(), false, new[] { layer }) ?? $"This character is back to {this.Loaded.Name}";
        });

        // For a page that shows LayerCount, now and then. Counts again only when something changed in Pathing.
        public void PollLayerCount()
        {
            if (this.index.LiveCharacter is null || this.redo || this.disposed)
            {
                this.LayerCount = null;
                this.countedVersion = null;
                this.sinceCount = null;
                return;
            }

            if (this.Unavailable != null)
            {
                return;
            }

            var version = this.pathingBridge.ChangeVersion;
            if (this.sinceCount != null && (version.HasValue ? version == this.countedVersion : this.sinceCount.Elapsed.TotalSeconds < 5))
            {
                return;
            }

            if (this.liveProfile is null)
            {
                this.Start(async () => (await this.EnsureLiveAsync(), null));
                return;
            }

            if (!this.pathingBridge.TryGetCategories(out var categories))
            {
                return;
            }

            var own = PathingChoices.OwnStates(categories, this.huntService.HeldNamespaces);
            this.LayerCount = PathingChoices.LayerOf(this.liveLayer, this.liveProfile, own, this.hideService.CurrentSnapshot(), out _).States.Count;
            this.countedVersion = version;
            this.sinceCount = Stopwatch.StartNew();
        }

        // A pass still running ends without touching anything after this; the next start picks it up.
        public void Dispose() => this.disposed = true;

        private static void SetLive(PathingProfileIndex index, string id)
        {
            index.Live = id;

            if (index.LiveCharacter != null)
            {
                index.CharacterOf(index.LiveCharacter).Profile = id;
            }
        }

        private async Task<string> RunAsync(Func<Task<string>> body)
        {
            var why = this.Unavailable;
            if (why != null)
            {
                return why;
            }

            this.note = null;
            var line = await this.hideService.RunExclusiveAsync(async () => this.redo && !await this.ApplyLiveAsync(false) ? StillFinishing : await body());
            this.Finish(line);
            return this.LastResult;
        }

        // The same without a click. When it didn't work it's tried again later. A null line leaves the last one.
        private void Start(Func<Task<(bool Worked, string Line)>> body)
        {
            // Until body says otherwise, so one that throws isn't tried every frame.
            this.wait = FileRetrySeconds;
            this.note = null;

            _ = this.hideService.RunExclusiveAsync(async () =>
            {
                var result = await body();
                if (result.Worked || this.redo)
                {
                    this.wait = this.redo ? PathingRetrySeconds : 0;
                }

                this.Finish(result.Line);
                return result.Line;
            }, evenLeaveAlone: true);
        }

        private void Finish(string line)
        {
            var parts = new[] { line, this.note }.Where(p => p != null).ToList();
            this.LastResult = parts.Count == 0 ? this.LastResult : string.Join(". ", parts);
            this.note = null;
            this.sinceCount = null;
        }

        private async Task<(bool Worked, string Line)> SwitchCharacterAsync(string name)
        {
            var next = this.index.Clone();
            var seen = next.Characters.ContainsKey(name);
            var character = next.CharacterOf(name);
            next.LiveCharacter = name;

            if (this.index.LiveCharacter is null)
            {
                character.Profile = next.Live;
                return await this.StartLayersAsync(next, character.Id);
            }

            SetLive(next, (next.Find(character.Profile) ?? next.Find(next.NewCharacters) ?? next.Find(next.Live)).Id);

            var failed = await this.SwitchAsync(next, true);
            if (failed != null)
            {
                return (false, failed);
            }

            this.logInfo($"Pathing profiles: {(seen ? "switched to this character's profile" : "new character")}, {this.liveLayer?.States.Count ?? 0} changes of its own.");
            return (true, $"Loaded {this.Loaded.Name} for this character");
        }

        // PerCharacter was just turned on: what's on now stays, as the loaded profile. 0.28.0: the changes this character has on that
        // profile from before it was turned off come back on top. The one it was turned off on has none: they went into the profile.
        private async Task<(bool Worked, string Line)> StartLayersAsync(PathingProfileIndex next, string character)
        {
            if (!await this.EnsureLiveAsync())
            {
                return (false, null);
            }

            var read = await this.LoadAsync(next.Live, character);
            if (read.Status == StoreRead.Failed)
            {
                return (false, null);
            }

            if (read.Choices is null)
            {
                if (!await this.CommitAsync(next))
                {
                    return (false, null);
                }

                this.note = read.Status == StoreRead.Unreadable ? "This character's changes couldn't be read, so it has the profile's" : this.note;
                this.liveLayer = new PathingChoices();
                return (true, null);
            }

            if (!this.pathingBridge.TryGetCategories(out var categories))
            {
                return (false, null);
            }

            // Turned on at character select, there can be changes since. They're this character's too, and the newer ones.
            var own = PathingChoices.OwnStates(categories, this.huntService.HeldNamespaces);
            var hidden = this.hideService.CurrentSnapshot();
            var since = PathingChoices.LayerOf(null, this.liveProfile, own, hidden, out _);
            var hiddenSince = !PathingChoices.SameHidden(hidden, this.liveProfile.Hidden);

            if (since.States.Count > 0 || hiddenSince)
            {
                var layer = read.Choices.With(since.States);

                if (hiddenSince)
                {
                    layer.Hidden = PathingChoices.Combine(read.Choices, hidden, ns => own.TryGetValue(ns, out var on) && on);
                }

                if (!await this.SaveAsync(next.Live, character, layer))
                {
                    return (false, null);
                }
            }

            var failed = await this.SwitchAsync(next, false);
            if (failed != null)
            {
                return (false, failed);
            }

            this.logInfo($"Pathing profiles: on again, with this character's {this.liveLayer.States.Count} changes back.");
            return (true, null);
        }

        // Puts next's live profile and layer on. Null when it worked, else why not; nothing has changed then, unless redo is set.
        // drop: files that go with the old state; a layer among them starts empty.
        private async Task<string> SwitchAsync(PathingProfileIndex next, bool capture, IReadOnlyCollection<(string Profile, string Character)> drop = null)
        {
            if (capture && !await this.CaptureAsync())
            {
                return CouldntSave;
            }

            var character = next.LiveCharacter is null ? null : next.CharacterOf(next.LiveCharacter).Id;
            var name = next.Find(next.Live).Name;
            var profile = this.liveProfile;

            if (next.Live != this.index.Live || profile is null)
            {
                var read = await this.LoadAsync(next.Live, null);
                if (read.Status == StoreRead.Failed)
                {
                    return $"Couldn't read {name}, so nothing was changed";
                }

                profile = read.Choices;

                if (profile is null)
                {
                    // Lost: it takes what's on now.
                    if (!this.pathingBridge.TryGetCategories(out var categories))
                    {
                        return StillFinishing;
                    }

                    profile = this.OnNow(categories);
                    profile.Name = name;
                    this.note = $"The saved copy of {name} couldn't be used, so it has what was on";

                    if (!await this.SaveAsync(next.Live, null, profile))
                    {
                        return CouldntSave;
                    }
                }
            }

            else if (!this.liveProfileSaved && !await this.SaveLiveProfileAsync(profile, profile.Hidden))
            {
                return CouldntSave;
            }

            PathingChoices layer = null;
            if (character != null)
            {
                var read = drop != null && drop.Contains((next.Live, character)) ? (Status: StoreRead.Missing, Choices: null) : await this.LoadAsync(next.Live, character);
                if (read.Status == StoreRead.Failed)
                {
                    return "Couldn't read this character's changes, so nothing was changed";
                }

                if (read.Status == StoreRead.Unreadable)
                {
                    this.note = "This character's changes couldn't be read, so it has the profile's";
                }

                layer = read.Choices ?? new PathingChoices();
            }

            // Saved before anything changes, so a pass that's cut off still ends right.
            if (PathingChoices.AddHidden(ref profile, layer, this.hideService.CurrentSnapshot()) && !await this.SaveAsync(next.Live, null, profile))
            {
                return CouldntSave;
            }

            var before = this.index;
            next.Applying = true;

            if (!await this.CommitAsync(next))
            {
                return CouldntSave;
            }

            if (!await this.hideService.ReplaceSnapshotAsync(PathingChoices.HiddenOf(profile, layer)))
            {
                // Nothing in Pathing has changed yet.
                _ = await this.CommitAsync(before);
                this.index = before;
                return CouldntSave;
            }

            this.SetLiveChoices(profile, layer);

            foreach (var file in drop ?? Array.Empty<(string, string)>())
            {
                _ = await this.DeleteAsync(file.Profile, file.Character);
            }

            return await this.ApplyLiveAsync(true) ? null : "Pathing is loading; the rest follows when it's ready";
        }

        // Makes Pathing show the live profile and layer. False when that has to be done again (redo).
        private async Task<bool> ApplyLiveAsync(bool snapshotReplaced)
        {
            this.redo = true;

            if (!await this.EnsureLiveAsync())
            {
                return false;
            }

            var profile = this.liveProfile;
            if (PathingChoices.AddHidden(ref profile, this.liveLayer, this.hideService.CurrentSnapshot()) && !await this.SaveLiveProfileAsync(profile, profile.Hidden))
            {
                return false;
            }

            if (!(snapshotReplaced || await this.hideService.ReplaceSnapshotAsync(PathingChoices.HiddenOf(this.liveProfile, this.liveLayer)))
                || this.disposed || !this.pathingBridge.TryGetCategories(out var categories))
            {
                return false;
            }

            this.huntService.HoldRoutes();

            try
            {
                var stopwatch = Stopwatch.StartNew();
                var own = PathingChoices.OwnStates(categories, this.huntService.HeldNamespaces);
                PathingChoices.Plan(categories, own, this.liveProfile, this.liveLayer, out var turnOn, out var turnOff);
                var staying = this.huntService.ForgetRoutes(new HashSet<string>(own.Keys, StringComparer.OrdinalIgnoreCase), turnOff.Select(c => c.Namespace).ToList());
                _ = turnOff.RemoveAll(c => staying.Contains(c.Namespace));

                this.loadingSeen = false;
                this.passRunning = true;
                var off = await this.pathingBridge.SetInactiveManyAsync(turnOff, true);
                var on = await this.pathingBridge.SetInactiveManyAsync(turnOn, false);
                this.passRunning = false;

                // Pathing rereads its choices from disk when it loads, which can drop some of these.
                if (this.disposed || this.loadingSeen || !this.pathingBridge.IsTreeReady)
                {
                    this.logInfo("Pathing profiles: Pathing went away or started loading; the profile is put on again when it's ready.");
                    return false;
                }

                var failed = off.Failed.Count + on.Failed.Count;
                this.logInfo($"Pathing profiles: turned off {off.Done} and on {on.Done} of {categories.Count} categories in {stopwatch.ElapsedMilliseconds} ms over {off.Chunks + on.Chunks} frame(s){(failed > 0 ? $", {failed} failed" : string.Empty)}.");

                if (failed > 0 && ++this.failedPasses < MaxFailedPasses)
                {
                    return false;
                }

                this.failedPasses = 0;
                this.redo = false;
                this.settled = 0;
                return true;
            }
            finally
            {
                this.passRunning = false;

                if (!this.disposed)
                {
                    this.huntService.ReleaseRoutes();
                }
            }
        }

        // Writes what's on now to the live profile, or to the live character's layer over it.
        private async Task<bool> CaptureAsync()
        {
            if (!await this.EnsureLiveAsync() || !this.pathingBridge.TryGetCategories(out var categories))
            {
                return false;
            }

            var own = PathingChoices.OwnStates(categories, this.huntService.HeldNamespaces);
            var hidden = this.hideService.CurrentSnapshot();

            if (this.index.LiveCharacter is null)
            {
                return await this.SaveLiveProfileAsync(this.liveProfile.With(own), hidden);
            }

            var layer = PathingChoices.LayerOf(this.liveLayer, this.liveProfile, own, hidden, out var unknown);

            if ((unknown.Count > 0 || !this.liveProfileSaved) && !await this.SaveLiveProfileAsync(this.liveProfile.With(unknown), this.liveProfile.Hidden))
            {
                return false;
            }

            layer.Name = this.index.LiveCharacter;
            layer.Hidden = PathingChoices.SameHidden(hidden, this.liveProfile.Hidden) ? null : hidden;
            var character = this.index.CharacterOf(this.index.LiveCharacter).Id;

            if (!(layer.IsEmpty ? await this.DeleteAsync(this.index.Live, character) : await this.SaveAsync(this.index.Live, character, layer)))
            {
                return false;
            }

            this.liveLayer = layer;
            return true;
        }

        // What's on now, layer included, becomes the profile, and the layer is empty.
        private async Task<bool> MergeAsync()
        {
            if (!await this.CaptureAsync())
            {
                return false;
            }

            if (this.index.LiveCharacter is null)
            {
                return true;
            }

            var merged = this.Merged();
            if (!await this.SaveLiveProfileAsync(merged, merged.Hidden))
            {
                return false;
            }

            // The profile says the same by now, so a layer that can't be deleted does no harm.
            _ = await this.DeleteAsync(this.index.Live, this.index.CharacterOf(this.index.LiveCharacter).Id);
            this.liveLayer = new PathingChoices();
            return true;
        }

        // The live profile with the live layer over it.
        private PathingChoices Merged()
        {
            var merged = this.liveProfile.With(this.liveLayer?.States ?? new Dictionary<string, bool>());
            merged.Hidden = this.liveLayer?.Hidden?.Clone() ?? merged.Hidden;
            return merged;
        }

        private PathingChoices OnNow(IEnumerable<PathingCategoryInfo> categories)
            => new PathingChoices { Hidden = this.hideService.CurrentSnapshot() }.With(PathingChoices.OwnStates(categories, this.huntService.HeldNamespaces));

        private async Task<bool> SaveLiveProfileAsync(PathingChoices choices, PathingSnapshot hidden)
        {
            choices.Name = this.Loaded.Name;
            choices.Hidden = hidden is null || hidden.IsEmpty ? null : hidden;

            if (!await this.SaveAsync(this.index.Live, null, choices))
            {
                return false;
            }

            this.liveProfile = choices;
            this.liveProfileSaved = true;
            return true;
        }

        private void SetLiveChoices(PathingChoices profile, PathingChoices layer)
        {
            this.liveProfile = profile;
            this.liveLayer = layer;
            this.liveProfileSaved = true;
        }

        // Has the live profile and layer in memory. A profile that was never saved, or is lost, takes what's on now.
        private async Task<bool> EnsureLiveAsync()
        {
            if (this.liveProfile != null)
            {
                return true;
            }

            var read = await this.LoadAsync(this.index.Live, null);
            var character = this.index.LiveCharacter is null ? null : this.index.CharacterOf(this.index.LiveCharacter).Id;
            var profile = read.Choices;
            PathingChoices layer = null;

            if (read.Status == StoreRead.Failed)
            {
                return false;
            }

            if (profile is null)
            {
                if (!this.pathingBridge.TryGetCategories(out var categories))
                {
                    return false;
                }

                profile = this.OnNow(categories);

                if (read.Status == StoreRead.Unreadable || character != null || this.redo)
                {
                    this.note = $"The saved copy of {this.Loaded.Name} couldn't be used, so it has what's on now";
                }
            }
            else if (character != null)
            {
                var layerRead = await this.LoadAsync(this.index.Live, character);
                if (layerRead.Status == StoreRead.Failed)
                {
                    return false;
                }

                layer = layerRead.Choices;
            }

            this.liveProfile = profile;
            this.liveProfileSaved = read.Choices != null;
            this.liveLayer = character is null ? null : layer ?? new PathingChoices();
            return true;
        }

        private async Task<(StoreRead Status, PathingChoices Choices)> LoadAsync(string profile, string character)
        {
            var result = await Task.Run(() => (Status: this.store.Load(profile, character, out var choices), Choices: choices));
            await this.toMainThread();
            return result;
        }

        private async Task<bool> SaveAsync(string profile, string character, PathingChoices choices)
        {
            var saved = await Task.Run(() => this.store.Save(profile, character, choices));
            await this.toMainThread();
            return saved;
        }

        private async Task<bool> DeleteAsync(string profile, string character)
        {
            var deleted = await Task.Run(() => this.store.Delete(profile, character));
            await this.toMainThread();
            return deleted;
        }

        private async Task<bool> CommitAsync(PathingProfileIndex next)
        {
            var saved = await Task.Run(() => this.store.SaveIndex(next));
            await this.toMainThread();

            if (saved)
            {
                this.index = next;
            }

            return saved;
        }
    }
}
