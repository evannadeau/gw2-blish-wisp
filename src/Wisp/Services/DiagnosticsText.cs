// 0.29.0 (docs/DIAGNOSTICS-DESIGN.md): the diagnostics file's text. Pure, so the tests compile it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Wisp.Services
{
    public sealed class DiagnosticsSetting
    {
        public string Key { get; set; }

        public string Name { get; set; }

        public string Value { get; set; }

        // Null when it isn't known.
        public string Default { get; set; }
    }

    public sealed class DiagnosticsDataFile
    {
        public string Name { get; set; }

        public long Bytes { get; set; }

        public DateTime ChangedUtc { get; set; }
    }

    // Everything but the log and the files is filled in on the main thread.
    public sealed class DiagnosticsInfo
    {
        public DateTime NowUtc { get; set; }

        // Label and value.
        public List<(string Label, string Value)> Versions { get; } = new List<(string, string)>();

        public List<(string Label, string Value)> Modules { get; } = new List<(string, string)>();

        public List<(string Label, string Value)> ApiKey { get; } = new List<(string, string)>();

        public List<DiagnosticsSetting> Settings { get; } = new List<DiagnosticsSetting>();

        public List<(string Label, string Value)> Counts { get; } = new List<(string, string)>();

        public List<DiagnosticsDataFile> Files { get; } = new List<DiagnosticsDataFile>();

        // What couldn't be read, for the player: names that are only in there aren't replaced.
        public List<string> Warnings { get; } = new List<string>();

        // Written by DiagnosticsLog.Select.
        public LogText CurrentLog { get; set; }

        public LogText PreviousLog { get; set; }

        // What the player wrote, with the names replaced (SupportPackage).
        public SupportAnswers Answers { get; set; } = new SupportAnswers();
    }

    public static class DiagnosticsText
    {
        public const int MaxFiles = 60;

        public static string Build(DiagnosticsInfo info, DiagnosticsRedactor redactor)
        {
            var text = new StringBuilder();
            text.Append("A problem report from Wisp's Support tab. This is all that's sent with a report, and it stays on your PC too.\n");
            text.Append("Character and account names, home folders and API keys are replaced.\n");

            foreach (var warning in info.Warnings)
            {
                text.Append(redactor.Redact(warning)).Append('\n');
            }

            Heading(text, "Report");
            Answer(text, SupportText.WhatLabel, info.Answers.What);
            Answer(text, SupportText.DoingLabel, info.Answers.Doing);
            Answer(text, SupportText.ContactLabel, info.Answers.Contact);

            Heading(text, "Versions and screen");
            Lines(text, info.Versions);

            Heading(text, "Related modules");
            Lines(text, info.Modules);

            Heading(text, "API key");
            Lines(text, info.ApiKey);

            Heading(text, "Settings that differ from the default");
            var changed = info.Settings.Where(s => s.Default != null && s.Default != s.Value).ToList();
            Lines(text, changed.Select(s => (Label(s), $"{s.Value} (default {s.Default})")));

            Heading(text, "All settings");
            Lines(text, info.Settings.Select(s => (Label(s), s.Value)));

            Heading(text, "Saved data, counted");
            Lines(text, info.Counts);

            Heading(text, "Wisp's data files");
            var files = info.Files.OrderByDescending(f => f.ChangedUtc).ThenBy(f => f.Name, StringComparer.Ordinal).ToList();
            Lines(text, files.Take(MaxFiles).Select(f => (redactor.Redact(f.Name), $"{Size(f.Bytes)}, changed {Age(info.NowUtc - f.ChangedUtc)}")));
            if (files.Count > MaxFiles)
            {
                text.Append($"(and {files.Count - MaxFiles} older ones)\n");
            }

            Heading(text, "Log, this session (Wisp's lines, and all warnings and errors)");
            text.Append(info.CurrentLog?.ToString() ?? "(not found)\n");

            Heading(text, "Log, the session before");
            text.Append(info.PreviousLog?.ToString() ?? "(none)\n");

            return WindowsLines(text.ToString());
        }

        public static string WindowsLines(string text) => text.Replace("\r\n", "\n").Replace("\n", "\r\n");

        private static string Label(DiagnosticsSetting setting) => string.IsNullOrEmpty(setting.Name) ? setting.Key : $"{setting.Name} [{setting.Key}]";

        // Set in from the edge, so a line of it can't look like a heading of the file.
        private static void Answer(StringBuilder text, string question, string answer)
        {
            text.Append(question).Append('\n');
            foreach (var line in (string.IsNullOrEmpty(answer) ? "(nothing)" : answer).Split('\n'))
            {
                text.Append("    ").Append(line).Append('\n');
            }
        }

        private static void Heading(StringBuilder text, string heading) => text.Append("\n== ").Append(heading).Append(" ==\n");

        private static void Lines(StringBuilder text, IEnumerable<(string Label, string Value)> lines)
        {
            var any = false;
            foreach (var (label, value) in lines)
            {
                any = true;
                text.Append(label).Append(": ").Append(value).Append('\n');
            }

            if (!any)
            {
                text.Append("(none)\n");
            }
        }

        public static string Size(long bytes)
            => bytes < 1024 ? $"{bytes} bytes"
                : bytes < 1024 * 1024 ? $"{bytes / 1024} KB"
                : (bytes / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

        public static string Age(TimeSpan age)
            => age.TotalMinutes < 1 ? "just now"
                : age.TotalHours < 1 ? Count((int)age.TotalMinutes, "minute")
                : age.TotalDays < 1 ? Count((int)age.TotalHours, "hour")
                : Count((int)age.TotalDays, "day");

        private static string Count(int number, string unit) => $"{number} {unit}{(number == 1 ? string.Empty : "s")} ago";

        // The registry still says Windows 10 on 11; the build tells them apart.
        public static string Windows(string product, string release, int build, int update)
        {
            var name = string.IsNullOrEmpty(product) ? "Windows" : build >= 22000 ? product.Replace("Windows 10", "Windows 11") : product;
            return $"{name}{(string.IsNullOrEmpty(release) ? string.Empty : " " + release)} (build {build}.{update})";
        }
    }
}
