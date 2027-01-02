using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Input;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Win32;

namespace Wisp.Services
{
    // 0.29.0 (docs/DIAGNOSTICS-DESIGN.md): saves one text file for a problem report. 0.30.0: with what the player wrote in it, and sends
    // it. SubmitAsync is called on the main thread and reads what Blish and Wisp have in memory there; files and network are for a pool
    // thread.
    public sealed class DiagnosticsService
    {
        // Pathing, BhudLens and NexusShim: what Wisp works with.
        private static readonly (string Name, string Namespace)[] RelatedModules =
        {
            ("Pathing", "bh.community.pathing"),
            ("BhudLens", Wisp.Guide.LiveWispStatus.BhudLensNamespace),
            ("NexusShim", "fs.nexusshim"),
        };

        private static readonly TokenPermission[] Permissions = { TokenPermission.Account, TokenPermission.Progression, TokenPermission.Characters };

        private readonly DirectoriesManager directoriesManager;
        private readonly Gw2ApiManager gw2ApiManager;
        private readonly DependencyInjectionContainer container;
        private readonly SettingCollection settings;
        private readonly SettingCollection defaults;
        private readonly Func<bool> keyReceived;
        private readonly Logger logger;
        private readonly SupportSender sender;

        // defaults: Wisp's settings defined over an empty collection.
        public DiagnosticsService(DirectoriesManager directoriesManager, Gw2ApiManager gw2ApiManager, DependencyInjectionContainer container, SettingCollection settings, SettingCollection defaults, Func<bool> keyReceived, SupportSender sender, Logger logger)
        {
            this.sender = sender;
            this.directoriesManager = directoriesManager;
            this.gw2ApiManager = gw2ApiManager;
            this.container = container;
            this.settings = settings;
            this.defaults = defaults;
            this.keyReceived = keyReceived;
            this.logger = logger;
        }

        // For SupportForm. What the player wrote is never logged.
        public async Task<ReportResult> SubmitAsync(SupportAnswers answers, CancellationToken stop)
        {
            void Warn(Exception ex, string what) => this.logger.Warn(ex, $"Report: {what}, so nothing was sent.");

            ReportResult result;

            try
            {
                var info = this.Read(out var names, out var accounts, out var ownText, out var version);
                var dataFolder = this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName);
                var markersFolder = this.directoriesManager.GetFullDirectoryPath(ModuleConstants.MarkerPacksDirectoryName);
                result = await ReportSteps.RunAsync(
                    () => Make(info, names, accounts, ownText, version, answers, dataFolder, markersFolder),
                    file => this.Save(dataFolder, file),
                    this.sender.SendAsync,
                    Warn,
                    stop).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Warn(ex, "couldn't put it together");
                return new ReportResult(ReportOutcome.NotMade);
            }

            if (result.Outcome == ReportOutcome.NotMade || result.Outcome == ReportOutcome.NotSaved || result.Outcome == ReportOutcome.Stopped)
            {
                return result;
            }

            if (result.Outcome == ReportOutcome.Sent)
            {
                this.logger.Info($"Report: sent, number {result.Number}.");
            }
            else
            {
                this.logger.Warn($"Report: not sent, {result.Outcome} ({result.Detail}).");
            }

            return result;
        }

        // Main thread.
        private DiagnosticsInfo Read(out List<string> names, out List<string> accounts, out Func<string, bool> ownText, out string version)
        {
            var info = new DiagnosticsInfo { NowUtc = DateTime.UtcNow };
            var graphics = GameService.Graphics;

            version = WispVersion();
            info.Versions.Add(("Wisp", version));
            info.Versions.Add(("Blish HUD", typeof(Program).GetProperty("OverlayVersion")?.GetValue(null)?.ToString() ?? "unknown"));
            info.Versions.Add(("Windows", WindowsVersion()));
            info.Versions.Add((".NET", RuntimeInformation.FrameworkDescription));
            info.Versions.Add(("Screen", $"{graphics.WindowWidth} x {graphics.WindowHeight}"));
            info.Versions.Add(("Interface size", $"{GameService.Gw2Mumble.UI.UISize} in the game, {graphics.UIScalingMethod} in Blish, drawn at {graphics.UIScaleMultiplier.ToString("0.000", CultureInfo.InvariantCulture)}"));

            // Loggers are named after the type that writes the line.
            var assemblies = new List<Assembly> { typeof(GameService).Assembly };
            foreach (var (name, moduleNamespace) in RelatedModules)
            {
                var module = GameService.Module.Modules.FirstOrDefault(m => m.Manifest?.Namespace == moduleNamespace);
                info.Modules.Add((name, module is null ? "not installed" : $"{(module.Enabled ? "on" : "off")}, {Version(module.Manifest)}"));

                if (module?.ModuleInstance != null)
                {
                    assemblies.Add(module.ModuleInstance.GetType().Assembly);
                }
            }

            ownText = logger => assemblies.Any(a => HasType(a, logger));

            info.ApiKey.Add(("Reached Wisp", this.keyReceived() ? "yes" : "no"));
            info.ApiKey.AddRange(Permissions.Select(p => (p.ToString(), this.gw2ApiManager.HasPermission(p) ? "yes" : "no")));
            info.ApiKey.Add(("Achievement progress", this.container.AchievementService.ApiStatus.ToString()));
            var access = this.container.AchievementService.AccountAccess;
            info.ApiKey.Add(("Game and expansions, as the game's API lists them", access is null ? "no answer yet" : string.Join(", ", access)));

            foreach (var entry in this.settings.Where(e => e.SessionDefined).OrderBy(e => SettingGroups.SortKey(e.EntryKey)))
            {
                info.Settings.Add(new DiagnosticsSetting
                {
                    Key = entry.EntryKey,
                    Name = entry.DisplayName,
                    Value = Value(entry),
                    Default = this.defaults?[entry.EntryKey] is SettingEntry unset ? Value(unset) : null,
                });
            }

            var switcher = this.container.CharacterSwitchService;
            info.Counts.Add(("Tracked", this.container.AchievementTrackerService.ActiveAchievements.Count.ToString(CultureInfo.InvariantCulture)));
            info.Counts.Add(("For all characters", switcher.IsOn ? switcher.ForAll.Count.ToString(CultureInfo.InvariantCulture) : "one list for everyone"));
            info.Counts.Add(("Pathing profiles", this.container.PathingProfileService.Profiles.Count.ToString(CultureInfo.InvariantCulture)));

            // The one being played first, so it's Character 1.
            names = new List<string> { GameService.Gw2Mumble.PlayerCharacter.Name, switcher.LiveCharacter, switcher.TurnedOffOn, this.container.PathingProfileService.LiveCharacter };
            names.AddRange(switcher.Snapshot().Keys);
            names.AddRange(this.container.StoryService.SnapshotState().Keys);

            // From the game's API: characters Wisp hasn't seen being played, and the account's own name.
            names.AddRange(this.container.StoryService.AccountCharacters);
            accounts = new List<string> { this.container.AchievementService.AccountName };
            return info;
        }

        // Pool thread.
        private static SupportPackage Make(DiagnosticsInfo info, List<string> names, List<string> accounts, Func<string, bool> ownText, string version, SupportAnswers answers, string dataFolder, string markersFolder)
        {
            var unreadable = new List<string>();
            var characters = names.Concat(DiagnosticsFiles.CharacterNames(dataFolder, unreadable)).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            info.Counts.Add(("Characters", characters.Distinct(StringComparer.OrdinalIgnoreCase).Count().ToString(CultureInfo.InvariantCulture)));
            info.Counts.Add(("Marker packs", Count(markersFolder)));
            info.Warnings.AddRange(unreadable.Select(f => $"Wisp's file {f} is damaged or in use."));

            // From both sessions before anything is replaced: a name can come up long after the line that has it.
            var logFolder = Path.Combine(DirectoryUtil.BasePath, "logs");
            var logFiles = Directory.Exists(logFolder) ? Directory.GetFiles(logFolder, "*.log").Select(Path.GetFileName) : new string[0];
            var (currentFiles, previousFiles) = DiagnosticsLog.Sessions(logFiles, Started());
            var current = DiagnosticsFiles.ReadSession(logFolder, currentFiles);
            var previous = DiagnosticsFiles.ReadSession(logFolder, previousFiles);
            var currentEntries = DiagnosticsLog.Parse(current);
            var previousEntries = DiagnosticsLog.Parse(previous);
            DiagnosticsLog.FindNames(currentEntries.Concat(previousEntries), characters, accounts);

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var redactor = new DiagnosticsRedactor(characters, accounts, new[] { Environment.UserName, Path.GetFileName(home) }, new[] { home }, Environment.MachineName);

            info.Files.AddRange(DiagnosticsFiles.List(dataFolder));
            info.CurrentLog = current is null ? null : DiagnosticsLog.Select(currentEntries, redactor, ownText, DiagnosticsLog.CurrentLimit);
            info.PreviousLog = previous is null ? null : DiagnosticsLog.Select(previousEntries, redactor, ownText, DiagnosticsLog.PreviousLimit);

            return SupportPackage.Make(info, redactor, version, answers);
        }

        private void Save(string dataFolder, string file)
        {
            var path = DiagnosticsFiles.Save(dataFolder, DateTime.Now, file);
            this.logger.Info($"Report: saved {Path.GetFileName(path)} ({DiagnosticsText.Size(new FileInfo(path).Length)}).");
        }

        private static string Count(string markersFolder)
        {
            if (!Directory.Exists(markersFolder))
            {
                return "0";
            }

            // As MarkerPackIndexService counts them.
            return new[] { "*.taco", "*.zip" }.Sum(p => Directory.GetFiles(markersFolder, p, SearchOption.AllDirectories).Length).ToString(CultureInfo.InvariantCulture);
        }

        private static DateTime Started()
        {
            using (var process = Process.GetCurrentProcess())
            {
                return process.StartTime;
            }
        }

        private static bool HasType(Assembly assembly, string name)
        {
            try
            {
                return assembly.GetType(name, false) != null;
            }
            catch (Exception)
            {
                // Not a type's name.
                return false;
            }
        }

        // SettingEntry<T>.Value; the base class doesn't show it.
        private static string Value(SettingEntry entry)
        {
            var value = entry.GetType().GetProperty("Value")?.GetValue(entry);
            return value is KeyBinding binding
                ? binding.PrimaryKey == Microsoft.Xna.Framework.Input.Keys.None && binding.ModifierKeys == 0 ? "no key" : binding.GetBindingDisplayText()
                : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static string WispVersion() => Version(GameService.Module.Modules.FirstOrDefault(m => m.Manifest?.Namespace == "schmevn.wisp")?.Manifest);

        // By name: the version's type is in a package Wisp doesn't use.
        private static string Version(object manifest) => manifest?.GetType().GetProperty("Version")?.GetValue(manifest)?.ToString() ?? "unknown";

        // Environment.OSVersion says 6.2 to a program that doesn't list newer ones.
        private static string WindowsVersion()
        {
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    _ = int.TryParse(key?.GetValue("CurrentBuildNumber") as string, out var build);
                    return DiagnosticsText.Windows(key?.GetValue("ProductName") as string, key?.GetValue("DisplayVersion") as string, build, key?.GetValue("UBR") as int? ?? 0);
                }
            }
            catch (Exception)
            {
                return Environment.OSVersion.VersionString;
            }
        }
    }
}
