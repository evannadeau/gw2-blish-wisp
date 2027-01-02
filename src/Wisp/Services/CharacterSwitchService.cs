using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models.Persistence;

namespace Wisp.Services
{
    public enum TrackedOn
    {
        Nothing,
        ThisCharacter,
        AllCharacters,
    }

    // 0.21.0 (docs/PER-CHARACTER-DESIGN.md): with the setting on, each character keeps its own Target List, points/paths
    // choices and hand-shown routes. The live character's are in the services themselves, as they are with the setting off;
    // this holds the other characters'. Blish-free, so the test project links it. Update runs on the main thread.
    //
    // 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): "All characters" is a list shown along with the live character's. The tracker keeps
    // one list, both together; only this class knows which items are for all.
    public class CharacterSwitchService
    {
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IHuntService huntService;
        private readonly IRoutePartsService routePartsService;
        private readonly Func<bool> enabled;
        private readonly Func<string> characterName;
        private readonly Action<string> logInfo;
        private readonly Dictionary<string, CharacterList> others = new Dictionary<string, CharacterList>(StringComparer.Ordinal);

        // Always a subset of what's tracked. Replaced as a whole, never changed in place, so it can be read without the lock.
        private volatile IReadOnlyList<int> forAll = Array.Empty<int>();

        // What the live character has of its own among the "for all" items: it had one before it became for all on another
        // character. It isn't shown twice, and it's still there when the item leaves All characters elsewhere.
        private CharacterList ownCopies = new CharacterList();
        private bool asking;

        public CharacterSwitchService(IAchievementTrackerService achievementTrackerService, IHuntService huntService, IRoutePartsService routePartsService, Func<bool> enabled, Func<string> characterName, Action<string> logInfo)
        {
            this.achievementTrackerService = achievementTrackerService;
            this.huntService = huntService;
            this.routePartsService = routePartsService;
            this.enabled = enabled;
            this.characterName = characterName;
            this.logInfo = logInfo ?? (_ => { });
            this.achievementTrackerService.AchievementUntracked += this.OnUntracked;
        }

        // Raised after a switch, or when the setting was turned on or off, so the module saves soon after.
        public event Action Changed;

        // Raised when an item went into or out of All characters. Can come from a background thread (an outside edit of the file).
        public event Action ForAllChanged;

        // 0.31.0: one of a card's eyes was clicked (UsageStats).
        public event Action<UsageAction> Used;

        // Held for a whole switch. A save takes it too, so it can't write one character's list under another's name.
        public object SyncRoot { get; } = new object();

        // Whose list is live; null while the setting is off or no character has been seen since it was turned on.
        public string LiveCharacter { get; private set; }

        // 0.28.0: whose list it was when the setting was turned off; null while it's on, or when that isn't known.
        public string TurnedOffOn { get; private set; }

        public bool IsOn => this.LiveCharacter != null;

        // Turned on, and no character has been seen since.
        public bool IsWaiting => !this.IsOn && this.enabled();

        // 0.30.1: the setting is off, and a character other than the one it was turned off on has a list that comes back when it's turned
        // on again. An empty list doesn't count.
        public bool OthersComeBack
        {
            get
            {
                if (this.IsOn || this.enabled())
                {
                    return false;
                }

                lock (this.SyncRoot)
                {
                    return this.others.Any(o => o.Key != this.TurnedOffOn && o.Value.Tracked.Count > 0);
                }
            }
        }

        // The items in All characters. Remembered while the setting is off, when they're part of the one list.
        public IReadOnlyList<int> ForAll => this.forAll;

        public bool IsForAll(int achievementId) => this.IsOn && this.forAll.Contains(achievementId);

        // 0.25.0: which of a card's two eyes is lit. With the setting off it's the one list.
        public TrackedOn Where(int achievementId)
            => !this.achievementTrackerService.IsBeingTracked(achievementId) ? TrackedOn.Nothing
                : this.IsForAll(achievementId) ? TrackedOn.AllCharacters
                : TrackedOn.ThisCharacter;

        // A click on one of the eyes: the lit one untracks (for all characters, that's off every one), the other tracks it there.
        public void ClickEye(int achievementId, bool all)
        {
            this.Used?.Invoke(UsageAction.CardEye);

            if (this.Where(achievementId) == (all ? TrackedOn.AllCharacters : TrackedOn.ThisCharacter))
            {
                this.achievementTrackerService.RemoveAchievement(achievementId);
                return;
            }

            this.Track(achievementId, all);
        }

        // Tracks it if it isn't, and puts it in that list.
        public void Track(int achievementId, bool all)
        {
            this.achievementTrackerService.TrackAchievement(achievementId);
            this.SetForAll(achievementId, all);
        }

        // The setting was just turned on with something tracked: does that stay on this character, or go to All characters? No
        // answer means it stays, so nothing waits for one.
        public bool Asking => this.asking && this.IsOn;

        // What's tracked on the live character itself.
        public IReadOnlyList<int> Own => this.achievementTrackerService.ActiveAchievements.Except(this.forAll).ToList();

        // The other characters' lists, copied for a save. The live character is among them only for its own copies of "for all" items.
        public Dictionary<string, CharacterList> Snapshot()
        {
            lock (this.SyncRoot)
            {
                var all = this.Others();

                if (this.LiveCharacter != null && !this.ownCopies.IsEmpty)
                {
                    all[this.LiveCharacter] = this.ownCopies.Clone();
                }

                return all;
            }
        }

        // The other characters' lists, for the Profiles page.
        public Dictionary<string, CharacterList> Others()
        {
            lock (this.SyncRoot)
            {
                return this.others.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal);
            }
        }

        public void KeepOnThisCharacter() => this.asking = false;

        public void MoveAllToForAll()
        {
            if (this.IsOn)
            {
                this.SetForAll(_ => this.achievementTrackerService.ActiveAchievements);
            }

            this.asking = false;
        }

        // Track for all characters, or only on the one you're on. The item stays shown either way.
        public void SetForAll(int achievementId, bool all)
        {
            if (!this.IsOn || !this.achievementTrackerService.IsBeingTracked(achievementId))
            {
                return;
            }

            this.SetForAll(now => all ? now.Append(achievementId) : now.Where(id => id != achievementId));
        }

        // Untrack all: the live character's list, or the one list while the setting is off.
        public void UntrackOwn()
        {
            lock (this.SyncRoot)
            {
                this.ownCopies = new CharacterList();
            }

            this.achievementTrackerService.Replace(this.IsOn ? this.forAll : (IReadOnlyCollection<int>)Array.Empty<int>());
        }

        private void SetForAll(Func<IReadOnlyList<int>, IEnumerable<int>> change)
        {
            lock (this.SyncRoot)
            {
                var next = change(this.forAll).Distinct().Where(this.achievementTrackerService.IsBeingTracked).ToList();

                if (next.SequenceEqual(this.forAll))
                {
                    return;
                }

                this.forAll = next;
                this.ownCopies = Part(this.ownCopies, this.forAll.Contains);
                this.asking &= this.Own.Count > 0;
            }

            this.ForAllChanged?.Invoke();
        }

        // Off whichever list it was in. A switch untracks too, but never a "for all" item.
        private void OnUntracked(int achievementId)
        {
            this.SetForAll(now => now.Where(id => id != achievementId));
            this.asking &= this.Own.Count > 0;
        }

        // forgetRevealed: "Turn off Wisp's routes on disable" is on, so routes shown by hand don't outlive a restart.
        // After the tracker has its list back.
        public void Load(string liveCharacter, IReadOnlyDictionary<string, CharacterList> saved, bool forgetRevealed, IReadOnlyCollection<int> forAll = null, string turnedOffOn = null)
        {
            lock (this.SyncRoot)
            {
                this.LiveCharacter = string.IsNullOrWhiteSpace(liveCharacter) ? null : liveCharacter;
                this.TurnedOffOn = this.IsOn ? null : turnedOffOn;
                this.forAll = (forAll ?? Array.Empty<int>()).Distinct().Where(this.achievementTrackerService.IsBeingTracked).ToList();

                foreach (var entry in saved ?? new Dictionary<string, CharacterList>())
                {
                    if (entry.Value is null)
                    {
                        continue;
                    }

                    var list = entry.Value.Clone();
                    if (forgetRevealed)
                    {
                        list.Revealed.Clear();
                    }

                    this.others[entry.Key] = list;
                }

                this.TakeOwnCopies(this.LiveCharacter);
            }
        }

        // The saved file was edited outside Wisp: tracks what's new in it, in the list it was in there. character is the one
        // that was live in the file, whose items are among the tracked ones. Never untracks or moves anything.
        public void Merge(string character, IReadOnlyCollection<int> tracked, IReadOnlyCollection<int> trackedForAll)
        {
            var added = new List<int>();

            lock (this.SyncRoot)
            {
                CharacterList theirs = null;

                if (character != null && this.LiveCharacter != null && character != this.LiveCharacter)
                {
                    _ = this.others.TryGetValue(character, out theirs);
                }

                foreach (var id in tracked.Distinct().Except(this.forAll).ToList())
                {
                    if (trackedForAll != null && trackedForAll.Contains(id))
                    {
                        // Taken back to one character since the file was written: it stays there.
                        if (theirs?.Tracked.Contains(id) != true && !this.achievementTrackerService.IsBeingTracked(id))
                        {
                            this.achievementTrackerService.TrackAchievement(id);
                            added.Add(id);
                        }
                    }
                    else if (theirs is null)
                    {
                        this.achievementTrackerService.TrackAchievement(id);
                    }
                    else if (!theirs.Tracked.Contains(id))
                    {
                        theirs.Tracked.Add(id);
                    }
                }
            }

            this.SetForAll(now => now.Concat(added));
        }

        // Every frame. Does nothing until the setting or the character changes.
        public void Update()
        {
            var on = this.enabled();
            var name = on ? this.characterName() : null;

            // On, and no character yet (character select, loading): whatever is live stays.
            if (on ? string.IsNullOrWhiteSpace(name) || name == this.LiveCharacter : this.LiveCharacter is null)
            {
                return;
            }

            lock (this.SyncRoot)
            {
                if (this.LiveCharacter != null)
                {
                    this.others[this.LiveCharacter] = this.Capture();
                }

                this.asking = false;

                if (!on)
                {
                    this.ownCopies = new CharacterList();
                    this.TurnedOffOn = this.LiveCharacter;
                    this.logInfo("Target List per character: off; the current list is now everyone's.");
                }
                else if (this.LiveCharacter is null)
                {
                    // On the character it was turned off on, what's tracked now is its list, less what was untracked since. Another
                    // one gets its own back on top of it.
                    var own = name != this.TurnedOffOn && this.others.TryGetValue(name, out var saved) ? saved : new CharacterList();
                    this.TakeOwnCopies(name);
                    this.Add(own);
                    this.TurnedOffOn = null;
                    this.asking = this.Own.Count > 0;
                    this.logInfo($"Target List per character: on; this character keeps the current list, with {own.Tracked.Count} it had ({this.forAll.Count} for all characters).");
                }
                else
                {
                    var seen = this.others.TryGetValue(name, out var next);
                    next = next ?? new CharacterList();
                    this.TakeOwnCopies(name);
                    this.Apply(next);
                    this.logInfo($"Target List per character: {(seen ? "switched to this character's list" : "new character")} ({next.Tracked.Count} tracked, {this.forAll.Count} for all characters).");
                }

                this.LiveCharacter = name;
            }

            this.Changed?.Invoke();
        }

        // The character's saved list becomes the live one; only its own copies of "for all" items are still kept apart.
        private void TakeOwnCopies(string name)
        {
            this.ownCopies = new CharacterList();

            if (name != null && this.others.TryGetValue(name, out var list))
            {
                this.ownCopies = Part(list, this.forAll.Contains);
                _ = this.others.Remove(name);
            }
        }

        // The live character's own list: everything that isn't for all, and its copies of what is.
        private CharacterList Capture()
        {
            var own = Part(this.Live(), id => !this.forAll.Contains(id));
            own.Tracked.AddRange(this.ownCopies.Tracked);
            own.Revealed.AddRange(this.ownCopies.Revealed);

            foreach (var choice in this.ownCopies.RouteParts)
            {
                own.RouteParts[choice.Key] = choice.Value;
            }

            foreach (var maps in this.ownCopies.DoneMaps)
            {
                own.DoneMaps[maps.Key] = maps.Value;
            }

            return own;
        }

        private CharacterList Live() => new CharacterList
        {
            Tracked = this.achievementTrackerService.ActiveAchievements.ToList(),
            RouteParts = this.routePartsService.Choices.ToDictionary(kv => kv.Key, kv => kv.Value),
            DoneMaps = this.routePartsService.DoneMaps.ToDictionary(kv => kv.Key, kv => kv.Value),
            Revealed = this.huntService.RevealedIds.ToList(),
        };

        private static CharacterList Part(CharacterList list, Func<int, bool> of) => new CharacterList
        {
            Tracked = list.Tracked.Where(of).ToList(),
            RouteParts = list.RouteParts.Where(kv => of(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
            DoneMaps = list.DoneMaps.Where(kv => of(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
            Revealed = list.Revealed.Where(of).ToList(),
        };

        // Instead of the live character's list. The "for all" items stay as they are, with their choices and routes: nothing of
        // theirs is turned off and on again.
        private void Apply(CharacterList list)
        {
            var coming = Part(list, id => !this.forAll.Contains(id));
            this.Apply(Part(this.Live(), this.forAll.Contains), coming, coming.Tracked.Concat(this.forAll).ToList());
        }

        // Along with everything that's live. A points/paths choice that's live wins from the saved one.
        private void Add(CharacterList list)
        {
            var live = this.Live();
            var coming = Part(list, id => !this.forAll.Contains(id));

            if (!coming.IsEmpty)
            {
                coming.RouteParts = coming.RouteParts.Where(kv => !live.RouteParts.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                this.Apply(live, coming, live.Tracked.Union(coming.Tracked).ToList());
            }
        }

        // The choices go last: dropping an achievement forgets its choice. A step that fails (a window that listens, say) doesn't
        // stop the next: half a list must never be saved as this character's.
        private void Apply(CharacterList staying, CharacterList coming, IReadOnlyCollection<int> tracked)
        {
            var choices = staying.RouteParts.Concat(coming.RouteParts).ToDictionary(kv => kv.Key, kv => kv.Value);
            var doneMaps = staying.DoneMaps.Concat(coming.DoneMaps).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.First().Value);

            foreach (var step in new Action[]
            {
                () => this.huntService.ReplaceReveals(staying.Revealed),
                () => this.achievementTrackerService.Replace(tracked),
                () => this.huntService.ReplaceReveals(staying.Revealed.Concat(coming.Revealed).ToList()),
                () => this.routePartsService.Replace(choices, doneMaps),
            })
            {
                try
                {
                    step();
                }
                catch (Exception ex)
                {
                    this.logInfo($"Target List per character: a step of the switch failed: {ex}");
                }
            }
        }
    }
}
