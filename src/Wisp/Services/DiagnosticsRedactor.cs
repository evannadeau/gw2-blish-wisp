// 0.29.0 (docs/DIAGNOSTICS-DESIGN.md): takes names, accounts, home folders and keys out of a text. Pure, so the tests compile it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Wisp.Services
{
    public sealed class DiagnosticsRedactor
    {
        public const string Home = "(home folder)";
        public const string Key = "(key)";
        public const string Account = "(account)";
        public const string Email = "(email)";
        public const string Computer = "(computer)";
        public const string WindowsUser = "(Windows user)";
        public const string UnknownCharacter = "(character)";

        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // A slash either way, doubled (JSON) or percent-encoded (a URL).
        private const string Slash = @"(?:[\\/]|%5C|%2F){1,8}";

        // A word starts here: nothing that belongs to a word before it, or a percent-encoded character, or an escape in JSON (\n, \u0022).
        // A folder that starts with an n or a t looks the same; then too much is replaced, not too little.
        private const string Start = @"(?:(?<![\p{L}\p{M}\p{N}])|(?<=%[0-9A-F]{2})|(?<=\\[nrtbf])|(?<=\\u[0-9A-F]{4}))";
        private const string End = @"(?![\p{L}\p{M}\p{N}])";

        private const string NextName = @"(?-i:(?<=\p{Ll})(?=\p{Lu}))";

        // Every repeat in the patterns below has a limit, so a very long text without a space takes no longer than any other.
        private const string PathLetter = @"(?!%5C|%2F)[^\\/:*?""<>|\r\n]";
        private const string Drive = Start + "[A-Z](?::|%3A)";
        private const string Host = @"(?:(?<![\w:\\/])(?:[\\/]|%5C|%2F){2,8}|(?<=\b(?:" + Schemes + @"):)(?:[\\/]{4,5}|[\\/]{2}))(?:(?!%5C|%2F)[^\\/\s]){1,255}";
        private const string Schemes = "file|smb|cifs|nfs|davs?|s?ftp";
        private const string Root = @"(?:(?<![\w.:/\\%-])|(?<=\bfile://))";
        private const string Folders = "(?:" + Slash + "(?:" + PathLetter + "){1,255}){0,12}?";

        // A name is never cut off at a limit: what's left of it would stay in the text. A folder's name has at most 255 letters, and
        // percent-encoded a letter takes up to nine.
        private const string All = "{1,4000}";

        // Words after a name that can be the rest of it: they start with a capital.
        private const string MoreWords = @"(?-i:(?: \p{Lu}[\p{L}\p{M}\p{N}_-]{0,4000}){0,3})";

        // A user's folder: up to the next slash, the quote that closes the path, or the end of the line. Else one word, and capitalized
        // ones after it.
        private const string UserFolder = "(?:(?:" + PathLetter + ")" + All + @"(?=[\\/]|%5C|%2F)"
            + @"|(?<=[""'][^\s""']{0,1000})(?:" + PathLetter + ")" + All + @"?(?=[""']|%2[27])"
            + @"|(?:(?!%5C|%2F)[^\s\\/:*?""<>|])" + All + @"?(?: (?:(?!%5C|%2F)[^\s\\/:*?""<>|])" + All + @"?){0,2}(?=[.""']{0,2}[ \t]{0,4}(?:[\r\n]|\z))"
            + @"|(?:(?!%5C|%2F)(?:[^\s\\/:*?""'<>|]|'(?=\p{L})))" + All + MoreWords + ")";

        // Up to the slash or quote that closes the folder's name, or a few words at the end of the line. Else the words with a capital, or
        // one word: what's after them can be the rest of a sentence.
        private const string OrganisationLetter = @"(?:(?!%5C|%2F|%22|'(?!\p{L}))[^\s\\/:*?""<>|])";
        private const string Organisation = "(?:" + OrganisationLetter + All + "(?: " + OrganisationLetter + All + @"){0,15}(?=[\\/""]|%5C|%2F|%22|'(?!\p{L}))"
            + "|" + OrganisationLetter + All + "(?: " + OrganisationLetter + All + @"){0,3}(?=[ \t]{0,4}(?:[\r\n]|\z))"
            + @"|(?-i:\p{Lu}" + OrganisationLetter + "{0,4000}(?: (?:(?:of|the|and|for|de|du|des|la|le|van|der|&) ){0,2}[\\p{Lu}\\p{N}]" + OrganisationLetter + "{0,4000}){0,6})"
            + "|" + OrganisationLetter + All + ")";

        // More than any character's or account's name has, and the same percent-encoded.
        private const int LongestName = 100;
        private const int LongestEncodedName = 300;

        // The name of a computer on the network, or its address.
        private const string Server = @"(?:\[[0-9A-F:.%]{2,64}\]|(?!%5C|%2F|\.(?:[\\/]|%5C|%2F))(?:(?!%5C|%2F)[^\\/\s:*?""'<>|]){1,255})";

        private static readonly Regex EscapedLetter = new Regex(@"\\u([0-9a-f]{4})", Options);

        private readonly Dictionary<string, string> exact = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> plain = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> joined = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Regex pattern;

        // A known name right where it's looked for. Null when none is known.
        private readonly Regex nameHere;

        // characters: numbered in this order. homes: the player's home folders. Nulls and blanks are skipped.
        public DiagnosticsRedactor(IEnumerable<string> characters, IEnumerable<string> accounts = null, IEnumerable<string> windowsUsers = null, IEnumerable<string> homes = null, string computer = null)
        {
            var words = new List<string>();

            void Add(string name, string label)
            {
                var clean = Tidy(name);

                // One letter would hit half the text.
                if (clean.Length < 2 || this.exact.ContainsKey(Exact(clean)))
                {
                    return;
                }

                this.exact[Exact(clean)] = label;
                if (!this.plain.ContainsKey(Plain(clean)))
                {
                    this.plain[Plain(clean)] = label;
                }

                if (!this.joined.ContainsKey(Joined(clean)))
                {
                    this.joined[Joined(clean)] = label;
                }

                words.Add(clean);
            }

            var number = 0;
            foreach (var name in characters ?? Enumerable.Empty<string>())
            {
                var before = words.Count;
                Add(name, $"Character {number + 1}");
                number += words.Count - before;
            }

            foreach (var account in accounts ?? Enumerable.Empty<string>())
            {
                Add(account, Account);

                // Also without its four digits.
                Add(Regex.Replace(account ?? string.Empty, @"\.\d{4}$", string.Empty), Account);
            }

            foreach (var user in windowsUsers ?? Enumerable.Empty<string>())
            {
                Add(user, WindowsUser);
            }

            Add(computer, Computer);

            // One pass over the text, so a replacement is never looked at again. At one spot the first that fits wins.
            var parts = new List<string>
            {
                // Wisp's own id, the same for everyone. Half replaced, it would give away a name that is a part of it.
                Group("keep", @"(?<![\w.])schmevn\.wisp(?!\w)"),

                // A Guild Wars 2 key, any other id in that style, a token with its dots, and a long run of letters and digits.
                Group("key", Start + @"[0-9A-F]{8}(?:-[0-9A-F]{4,20}){2,}(?![\p{L}\p{N}])"),
                Group("key", Start + @"eyJ[\w-]{5,}(?:\.[\w-]*)*"),
                Group("key", @"(?<=\b(?:access_token|subtoken|token|api[ _-]?key|secret|password|authorization)[""']?\s{0,4}[=:]\s{0,4}[""']?)(?:Bearer\s{1,4})?[^\s""'&,;]{4,}"),
                Group("key", @"(?<=\bBearer\s{1,4})[^\s""'&,;]{4,}"),
                Group("key", Start + @"(?=[A-Z]*\d)(?=\d*[A-Z])[A-Z0-9]{32,}(?![\p{L}\p{N}])"),
                Group("email", @"[\w.+-]{1,64}@[\w-]{1,63}(?:\.[\w-]{1,63}){1,8}"),
            };

            parts.AddRange((homes ?? Enumerable.Empty<string>())
                .Select(h => (h ?? string.Empty).Normalize(NormalizationForm.FormC).Trim().TrimEnd('\\', '/'))
                .Where(h => h.Length > 3)
                .OrderByDescending(h => h.Length)
                .Select(h => Group("home", string.Join(Slash, h.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(s => WordPattern(s))) + End)));

            // Anyone's home folder: a stack trace has the one a module was built in.
            parts.Add(Group("home", "(?:" + Drive + Folders + "|" + Host + Folders + "|" + Root + @"(?:(?:[\\/]|%2F|%5C)(?:(?!%5C|%2F)[^\s\\/:""'<>|]){1,64}){0,4}?)"
                + Slash + "(?:Users|home|Documents(?: |%20)and(?: |%20)Settings)" + Slash + UserFolder));

            // The folders of a network's users, right on the server.
            parts.Add(Group("home", Host + Slash + @"(?:homes?|profiles?|user(?:s|data|profiles)?)\$?" + Slash + UserFolder));

            // Users deep in some path, or in one of a kind that isn't known here. In a web address it's an ordinary word.
            parts.Add(Group("home", @"(?<=[\\/]|%5C|%2F)(?:Users|Documents(?: |%20)and(?: |%20)Settings)(?<!\bhttps?(?::|%3A)[^\s""'<>]{0,1000})" + Slash + UserFolder));

            // The name of a company or a school, only right after a slash: in a sentence, or in quotes, a dash can come after OneDrive too.
            parts.Add(Group("org", @"(?<=(?:[\\/]|%5C|%2F)OneDrive)(?: |%20|\+)-(?: |%20|\+)" + Organisation));

            // \\server\share, with either slash, escaped, encoded, in a URL or as \\?\UNC\server\share. At the end it needs no share.
            parts.Add(Group("computer", @"(?:(?<=(?<![\w:\\/])(?:[\\/]|%5C|%2F){2,8})(?<!(?<![\\/])\\/)|(?<=\b(?:" + Schemes + @"):(?:[\\/]{2}|[\\/]{4,5}))|(?<=(?:[\\/]|%5C|%2F){2}(?:\?|\.|%3F)" + Slash + "UNC" + Slash + "))"
                + Server + @"(?=(?::\d{1,5})?(?:[\\/]|%5C|%2F)|[""']|\.?[ \t]{0,4}(?:[\r\n]|\z))"));

            // A name in an address. A list of them (ids=) can have spaces, so it goes on to where the address certainly ends.
            parts.Add(Group("url", @"(?<=(?:/|%2F)characters(?:\\?/|%2F|\?(?:[^\s""'&]{0,100}&){0,4}ids?=))(?!\{name\})"
                + @"(?:(?<=ids?=)(?:(?!%2F)[^\\/?""'&\r\n])" + All + @"(?=\\?[/?""'&]|%2F|[\r\n]|\z)"
                + @"|(?:(?!%2F)[^\\/?""'&\r\n]){1,200}(?=\\?[/?""'&]|%2F)|(?:(?!%2F)[^\s\\/?""'&])" + All + MoreWords + ")"));

            var ordered = words.OrderByDescending(w => w.Length).ToList();
            var known = ordered.Where(w => LooksLikeAccount(w)).ToList();

            if (known.Count > 0)
            {
                parts.Add(Group("name", NamesPattern(known)));
            }

            parts.Add(Group("account", @"(?<=[""'])[\p{L}\p{N}][^""'\r\n:\\/]{0,40}\.\d{4}(?=[""'])"));
            parts.Add(Group("someone", Start + @"(?=[\p{N}_-]{0,40}\p{L})[\p{L}\p{M}\p{N}_-]{1,64}\.\d{4}" + End));

            if (ordered.Count > known.Count)
            {
                parts.Add(Group("name", NamesPattern(ordered.Except(known).ToList())));
            }

            this.pattern = new Regex(string.Join("|", parts), Options);
            this.nameHere = ordered.Count == 0 ? null : new Regex(@"\G(?:" + NamesPattern(ordered) + ")", Options);
        }

        public string Redact(string text) => this.Redact(text, out _);

        // unsure: an account Wisp doesn't know is in it without quotes around it, and the name can have words before the one that was
        // replaced.
        public string Redact(string text, out bool unsure)
        {
            var found = false;

            if (string.IsNullOrEmpty(text))
            {
                unsure = false;
                return text ?? string.Empty;
            }

            // An accent can be a character of its own, or written as \u00eb.
            var input = EscapedLetter.Replace(Clean(text), m =>
            {
                var c = (char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return c > 127 && char.IsLetter(c) ? c.ToString() : m.Value;
            });

            var result = new StringBuilder(input.Length);
            var at = 0;

            for (var m = this.pattern.Match(input); m.Success; m = this.pattern.Match(input, at))
            {
                _ = result.Append(input, at, m.Index - at).Append(this.Replacement(m));
                found |= m.Groups["someone"].Success;
                var from = m.Index;
                at = m.Index + m.Length;

                // "Mara Zara Moonfall" with a Mara Zara and a Zara Moonfall: the second starts inside the first.
                while (!m.Groups["keep"].Success && this.NameAcross(input, from, at) is Match next)
                {
                    _ = result.Append(' ').Append(this.Label(next.Value) ?? UnknownCharacter);
                    from = next.Index;
                    at = next.Index + next.Length;
                }
            }

            unsure = found;
            return result.Append(input, at, input.Length - at).ToString();
        }

        private string Replacement(Match m)
            => m.Groups["keep"].Success ? m.Value
                : m.Groups["name"].Success || m.Groups["url"].Success ? this.Label(m.Value) ?? UnknownCharacter
                : m.Groups["home"].Success ? Home
                : m.Groups["key"].Success ? Key
                : m.Groups["email"].Success ? Email
                : m.Groups["account"].Success || m.Groups["someone"].Success ? Account
                : m.Groups["computer"].Success ? Computer
                : string.Empty;

        // A name that starts after from and before end, and goes on past end.
        private Match NameAcross(string text, int from, int end)
        {
            for (var i = from + 1; this.nameHere != null && i < end; i++)
            {
                var name = this.nameHere.Match(text, i);
                if (name.Success && name.Index + name.Length > end)
                {
                    return name;
                }
            }

            return null;
        }

        // For a text that was cut off at its end, maybe in a name.
        public string RedactCut(string text)
        {
            text = Clean(text);

            if (text.Length - StartOfLastWord(text) <= LongestName)
            {
                return this.Redact(this.WithoutCutName(text));
            }

            // A web address, or a language without spaces. Only the end of the word goes, after the whole names in it are replaced, so no
            // other name is cut in two.
            text = this.Redact(text);
            return SupportText.Clip(text, Math.Max(StartOfLastWord(text), text.Length - LongestEncodedName)).TrimEnd();
        }

        // Without its last word, and without the start of a known name before that.
        private string WithoutCutName(string text)
        {
            text = WithoutLastWord(text);

            while (true)
            {
                var cut = this.StartOfCutName(text);
                if (cut < 0)
                {
                    return text;
                }

                text = text.Substring(0, cut).TrimEnd();
            }
        }

        // One very long word stays.
        public static string WithoutLastWord(string text)
        {
            var end = StartOfLastWord(text);
            return end == 0 || text.Length - end > LongestName ? text : text.Substring(0, end).TrimEnd();
        }

        private static int StartOfLastWord(string text)
        {
            var end = text.Length;
            while (end > 0 && !char.IsWhiteSpace(text[end - 1]))
            {
                end--;
            }

            return end;
        }

        private int StartOfCutName(string text)
        {
            for (var i = Math.Max(text.Length - LongestName, 0); i < text.Length; i++)
            {
                if (!char.IsLetterOrDigit(text[i]) || (i > 0 && char.IsLetterOrDigit(text[i - 1])))
                {
                    continue;
                }

                var end = Joined(text.Substring(i));
                if (this.joined.Keys.Any(n => n.Length > end.Length && n.StartsWith(end, StringComparison.Ordinal)))
                {
                    return i;
                }

                if (this.joined.ContainsKey(end))
                {
                    // A whole one.
                    return -1;
                }
            }

            return -1;
        }

        private static string Group(string name, string part) => $"(?<{name}>{part})";

        private static bool LooksLikeAccount(string name) => Regex.IsMatch(name, @"\.\d{4}$");

        private string Label(string match)
        {
            string decoded;
            try
            {
                decoded = Uri.UnescapeDataString(match);
            }
            catch (UriFormatException)
            {
                decoded = match;
            }

            var name = Tidy(decoded.Replace('+', ' '));

            // As it stands first: a Windows user name can have an underscore.
            foreach (var candidate in new[] { name, Tidy(name.Replace('_', ' ')) })
            {
                if (this.exact.TryGetValue(Exact(candidate), out var label) || this.plain.TryGetValue(Plain(candidate), out label))
                {
                    return label;
                }
            }

            return this.joined.TryGetValue(Joined(name), out var written) ? written : null;
        }

        // Composed accents, single spaces.
        private static string Tidy(string name) => Regex.Replace(Clean(name ?? string.Empty), @"\s+", " ").Trim();

        // Half a surrogate pair can't be normalized.
        private static string Clean(string text)
        {
            try
            {
                return text.Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException)
            {
                return new string(text.Select(c => char.IsSurrogate(c) ? '?' : c).ToArray()).Normalize(NormalizationForm.FormC);
            }
        }

        private static string Exact(string name) => name.ToUpperInvariant();

        private static string Plain(string name)
            => new string(name.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToUpperInvariant();

        private static string Joined(string name) => new string(Plain(name).Where(char.IsLetterOrDigit).ToArray());

        // As words of their own. Names of two words or more, looked for first, can also be right against another name, where a capital comes
        // after a small letter. One word can't: "MapService" isn't about a character called Map.
        private static string NamesPattern(IEnumerable<string> names)
        {
            var several = names.Where(n => n.Contains(" ")).Select(WordPattern).ToList();
            var one = names.Where(n => !n.Contains(" ")).Select(WordPattern).ToList();
            var parts = new List<string>();

            if (several.Count > 0)
            {
                parts.Add("(?:" + Start + "|" + NextName + ")(?:" + string.Join("|", several) + ")(?:" + End + "|" + NextName + ")");
            }

            if (one.Count > 0)
            {
                parts.Add(Start + "(?:" + string.Join("|", one) + ")" + End);
            }

            return string.Join("|", parts);
        }

        // The name as written, in a URL, in a file name, in one word, and without its accents. Also with one dot, comma or slash and no space:
        // with a space after it, it's the end of a sentence ("in the dark. Night fell").
        private static string WordPattern(string name)
            => string.Join(@"(?:(?:\s|%20|[+_-])*|[.,/])", name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(word => string.Concat(word.Select(LetterPattern))));

        private static string LetterPattern(char c)
        {
            if (c < 128 || char.IsSurrogate(c))
            {
                return Regex.Escape(c.ToString());
            }

            var forms = new[] { c.ToString(), Plain(c.ToString()), Uri.EscapeDataString(char.ToLowerInvariant(c).ToString()), Uri.EscapeDataString(char.ToUpperInvariant(c).ToString()) };
            return "(?:" + string.Join("|", forms.Where(f => f.Length > 0).Distinct().Select(Regex.Escape)) + ")";
        }
    }
}
