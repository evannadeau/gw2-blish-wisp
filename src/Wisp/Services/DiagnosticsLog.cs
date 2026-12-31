// 0.29.0 (docs/DIAGNOSTICS-DESIGN.md): reads Blish's log, finds the names in it, and picks and shortens what goes in the diagnostics
// file. Pure, so the tests compile it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Wisp.Services
{
    // One entry: its first line taken apart, and the lines under it (an exception).
    public sealed class LogEntry
    {
        public string Time { get; set; }

        public string Level { get; set; }

        public string Logger { get; set; }

        public string Message { get; set; }

        public List<string> More { get; } = new List<string>();
    }

    // The chosen entries of one session, as they're written, oldest first.
    public sealed class LogText
    {
        private readonly List<string> entries;

        public LogText(IEnumerable<string> entries, int leftOut = 0)
        {
            this.entries = entries.ToList();
            this.LeftOut = leftOut;
        }

        // How many older ones aren't in it.
        public int LeftOut { get; private set; }

        // Leaves out the oldest entries until size says at least enough is gone. Returns how much that was, 0 when there's nothing left.
        public int DropOldest(int enough, Func<string, int> size)
        {
            var gone = 0;
            var count = 0;

            while (gone < enough && count < this.entries.Count)
            {
                gone += size(this.entries[count++]);
            }

            this.entries.RemoveRange(0, count);
            this.LeftOut += count;
            return gone;
        }

        public override string ToString()
            => (this.LeftOut > 0 ? $"({this.LeftOut} older entries left out)\n" : string.Empty)
                + (this.entries.Count == 0 && this.LeftOut == 0 ? "(nothing)\n" : string.Concat(this.entries));
    }

    public static class DiagnosticsLog
    {
        public const int CurrentLimit = 200000;
        public const int PreviousLimit = 60000;
        public const int EntryLimit = 4000;
        public const int EntryLines = 40;
        public const int OtherLines = 12;

        public const string LeftOut = "(text left out: it can have a name Wisp doesn't know)";

        private static readonly Regex Head = new Regex(@"^(\d\d:\d\d:\d\d[.,]\d+(?: [+-]\d\d:\d\d)?) \| ([A-Z]+) *\| ([^|]*?) \| (.*)$", RegexOptions.CultureInvariant);
        private static readonly Regex Frame = new Regex(@"^\s{2,}\p{L}+ [^\s(]+\.[^\s(]+\(", RegexOptions.CultureInvariant);
        // What async code adds between the frames that matter.
        private static readonly Regex Noise = new Regex(@"^(?:-{3} .* -{3}$|\s+\p{L}+ System\.Runtime\.(?:ExceptionServices\.ExceptionDispatchInfo|CompilerServices\.\w*Awaiter)\b)", RegexOptions.CultureInvariant);
        private static readonly Regex ExceptionType = new Regex(@"^\s*(?:-+> ?(?:\(Inner Exception #\d+\) )?)?((?:[A-Za-z_][\w`+]*\.)+[A-Za-z_][\w`+]*)(?=:|\s*$)", RegexOptions.CultureInvariant);
        private static readonly Regex NamesSomeone = new Regex(@"\b(?:characters?|players?|guilds?|friends?|squads?|whispers?|nick ?names?|user ?names?|display ?names?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // What a player copied, pasted or sent in the game's chat.
        private static readonly Regex PlayersText = new Regex(@"^Failed to (?:set clipboard text to|send message|paste)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Blish's lines about the API key, and Wisp's about the character, with names in a known place.
        private static readonly Regex[] BlishNames =
        {
            new Regex("^Associated API key \"?(?<account>.*?)\"? with characters: \"?(?<characters>.*?)\"?$", RegexOptions.CultureInvariant),
            new Regex("^Associated key .* with user (?<character>.*)\\.$", RegexOptions.CultureInvariant),
            new Regex("^Could not find registered API key associated with character \"?(?<character>.*?)\"?$", RegexOptions.CultureInvariant),
            new Regex("^Failed to get list of associated characters for API key \"?(?<account>.*?)\"?\\.$", RegexOptions.CultureInvariant),
        };

        private static readonly Regex[] WispNames =
        {
            new Regex("^Story: character changed \\('(?<character>.*)' -> '(?<character>.*)'\\)\\.$", RegexOptions.CultureInvariant),
            new Regex("^Story: pruned saved story state for .* no longer on the account: (?<characters>.*)\\.$", RegexOptions.CultureInvariant),
        };

        // A last line without its end is still being written, and is left out.
        public static List<LogEntry> Parse(string text)
        {
            var entries = new List<LogEntry>();
            var end = (text ?? string.Empty).LastIndexOf('\n');

            if (end < 0)
            {
                return entries;
            }

            foreach (var line in text.Substring(0, end).Split('\n').Select(l => l.TrimEnd('\r')))
            {
                var head = Head.Match(line);
                if (head.Success)
                {
                    entries.Add(new LogEntry { Time = head.Groups[1].Value, Level = head.Groups[2].Value, Logger = head.Groups[3].Value.Trim(), Message = head.Groups[4].Value });
                }
                else if (entries.Count > 0 && !Noise.IsMatch(line))
                {
                    entries[entries.Count - 1].More.Add(line);
                }
            }

            return entries;
        }

        public static void FindNames(IEnumerable<LogEntry> entries, ICollection<string> characters, ICollection<string> accounts)
        {
            foreach (var match in entries.Select(Names).Where(m => m != null))
            {
                foreach (Capture account in match.Groups["account"].Captures)
                {
                    accounts.Add(account.Value);
                }

                var found = match.Groups["character"].Captures.Cast<Capture>().Select(c => c.Value)
                    .Concat(match.Groups["characters"].Captures.Cast<Capture>().SelectMany(c => c.Value.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries)));

                foreach (var character in found.Where(c => c.Length > 0 && c != "(none)"))
                {
                    characters.Add(character);
                }
            }
        }

        private static Match Names(LogEntry entry)
            => (entry.Logger == "Blish_HUD.Gw2WebApiService" ? BlishNames : IsWisp(entry) ? WispNames : new Regex[0])
                .Select(r => r.Match(entry.Message)).FirstOrDefault(m => m.Success);

        public static bool IsWisp(LogEntry entry) => entry.Logger.StartsWith("Wisp.", StringComparison.Ordinal);

        public static bool IsWanted(LogEntry entry) => IsWisp(entry) || entry.Level == "WARN" || entry.Level == "ERROR" || entry.Level == "FATAL";

        // The newest wanted entries that fit in limit characters, oldest first. ownText: whether a logger's text can be shown at all
        // (Blish itself, and the modules Wisp works with).
        public static LogText Select(IReadOnlyList<LogEntry> entries, DiagnosticsRedactor redactor, Func<string, bool> ownText, int limit)
        {
            var wanted = entries.Where(IsWanted).ToList();
            var kept = new List<string>();
            var size = 0;

            for (var i = wanted.Count - 1; i >= 0; i--)
            {
                var text = Write(wanted[i], redactor, ownText);
                if (size + text.Length > limit)
                {
                    break;
                }

                size += text.Length;
                kept.Add(text);
            }

            kept.Reverse();
            return new LogText(kept, wanted.Count - kept.Count);
        }

        // Replaced first and shortened after, so half a name can't stay behind.
        public static string Write(LogEntry entry, DiagnosticsRedactor redactor, Func<string, bool> ownText)
        {
            var start = $"{entry.Time} | {entry.Level.PadRight(5)} | {entry.Logger} | ";

            if (IsWisp(entry) || ownText(entry.Logger))
            {
                var text = redactor.Redact(string.Join("\n", new[] { entry.Message }.Concat(entry.More)), out var unsure);

                // Wisp's own lines, and the ones whose names are in a known place, are sure.
                if (IsWisp(entry) || Names(entry) != null || !(unsure || PlayersText.IsMatch(entry.Message) || Prose(entry).Any(l => NamesSomeone.IsMatch(l))))
                {
                    return start + Shorten(text, EntryLines) + "\n";
                }
            }

            // What kind of error it was and where in the code still says a lot.
            var code = entry.More
                .Select(l => Frame.IsMatch(l) ? l : ExceptionType.Match(l) is Match type && type.Success ? type.Groups[1].Value : null)
                .Where(l => l != null);

            return start + Shorten(redactor.Redact(string.Join("\n", new[] { LeftOut }.Concat(code))), OtherLines) + "\n";
        }

        private static IEnumerable<string> Prose(LogEntry entry) => new[] { entry.Message }.Concat(entry.More.Where(l => !Frame.IsMatch(l)));

        private static string Shorten(string text, int lines)
        {
            var all = text.TrimEnd().Split('\n');
            var kept = string.Join("\n", all.Take(lines));
            var cut = kept.Length > EntryLimit;
            return (cut ? kept.Substring(0, EntryLimit) : kept) + (cut || all.Length > lines ? "\n   (the rest of this entry is left out)" : string.Empty);
        }

        // Blish starts a file per run, blishhud.<date>-<time>.log, and moves a full one aside as blishhud.<date>-<time>.<n>.log.
        private static readonly Regex FileName = new Regex(@"^blishhud\.(\d{8}-\d{6})(?:\.(\d+))?\.log$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // The files of this run and of the one before it, each oldest first. started: when this Blish started, local time. A second
        // Blish that finds the first one running and closes also leaves a file, so the newest one isn't always ours.
        public static (IReadOnlyList<string> Current, IReadOnlyList<string> Previous) Sessions(IEnumerable<string> fileNames, DateTime started)
        {
            var sessions = fileNames
                .Select(f => (Name: f, Match: FileName.Match(f)))
                .Where(f => f.Match.Success)
                .GroupBy(f => f.Match.Groups[1].Value)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (g.Key, Files: (IReadOnlyList<string>)g.OrderBy(f => f.Match.Groups[2].Success ? int.Parse(f.Match.Groups[2].Value, CultureInfo.InvariantCulture) : int.MaxValue).Select(f => f.Name).ToList()))
                .ToList();

            var none = (IReadOnlyList<string>)new string[0];
            var from = started.AddSeconds(-2).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var current = sessions.FindIndex(s => string.CompareOrdinal(s.Key, from) >= 0);

            if (current < 0)
            {
                current = sessions.Count - 1;
            }

            return (current < 0 ? none : sessions[current].Files, current < 1 ? none : sessions[current - 1].Files);
        }
    }
}
