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
        private const string Slash = @"(?:[\\/]|%5C|%2F)+";

        // A word starts here: nothing that belongs to a word before it, or a percent-encoded character.
        private const string Start = @"(?:(?<=%[0-9A-F]{2})|(?<![\p{L}\p{M}\p{N}]))";
        private const string End = @"(?![\p{L}\p{M}\p{N}])";

        private static readonly Regex EscapedLetter = new Regex(@"\\u([0-9a-f]{4})", Options);

        private readonly Dictionary<string, string> exact = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> plain = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Regex pattern;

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
                Group("key", @"(?<![\p{L}\p{N}])[0-9A-F]{8}(?:-[0-9A-F]{4,20}){2,}(?![\p{L}\p{N}])"),
                Group("key", @"(?<![\p{L}\p{N}])eyJ[\w-]{5,}(?:\.[\w-]*)*"),
                Group("key", @"(?<=\b(?:access_token|subtoken|token|api[ _-]?key|secret|password|authorization)[""']?\s*[=:]\s*[""']?)(?:Bearer\s+)?[^\s""'&,;]{4,}"),
                Group("key", @"(?<=\bBearer\s+)[^\s""'&,;]{4,}"),
                Group("key", @"(?<![\p{L}\p{N}])(?=[A-Z]*\d)(?=\d*[A-Z])[A-Z0-9]{32,}(?![\p{L}\p{N}])"),
                Group("email", @"[\w.+-]+@[\w-]+(?:\.[\w-]+)+"),
            };

            parts.AddRange((homes ?? Enumerable.Empty<string>())
                .Select(h => (h ?? string.Empty).Normalize(NormalizationForm.FormC).Trim().TrimEnd('\\', '/'))
                .Where(h => h.Length > 3)
                .OrderByDescending(h => h.Length)
                .Select(h => Group("home", string.Join(Slash, h.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(s => WordPattern(s))) + End)));

            // Anyone's home folder: a stack trace has the one a module was built in. A name with spaces only when a slash ends it.
            parts.Add(Group("home", @"(?:[A-Z]:|(?<![\w:\\])\\\\[^\\/\s]+|(?<![\w.:/\\%-]))" + Slash + "(?:Users|home|Documents and Settings)" + Slash + @"(?:[^\\/:*?""<>|%\r\n]{1,64}(?=[\\/])|[^\s\\/:*?""<>|]+)"));

            // The name of a company or a school.
            parts.Add(Group("org", @"(?<=OneDrive)(?: |%20)-(?: |%20)[^\\/""\r\n]+(?=[\\/])"));
            parts.Add(Group("computer", @"(?<![\w:\\])\\\\[\w.-]+(?=\\)"));
            parts.Add(Group("url", @"(?<=/characters(?:/|\?(?:[^\s""'&]*&)*ids?=))(?!\{name\})(?:[^/?""'&\r\n]{1,80}(?=[/?""'&])|[^\s/?""'&]+)"));

            var ordered = words.OrderByDescending(w => w.Length).ToList();
            var known = ordered.Where(w => LooksLikeAccount(w)).ToList();

            if (known.Count > 0)
            {
                parts.Add(Group("name", Start + "(?:" + string.Join("|", known.Select(WordPattern)) + ")" + End));
            }

            parts.Add(Group("account", @"(?<=[""'])[\p{L}\p{N}][^""'\r\n:\\/]{0,40}\.\d{4}(?=[""'])"));
            parts.Add(Group("someone", @"(?<![\p{L}\p{M}\p{N}])(?=[\p{N}_-]*\p{L})[\p{L}\p{M}\p{N}_-]+\.\d{4}" + End));

            if (ordered.Count > known.Count)
            {
                parts.Add(Group("name", Start + "(?:" + string.Join("|", ordered.Except(known).Select(WordPattern)) + ")" + End));
            }

            this.pattern = new Regex(string.Join("|", parts), Options);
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

            var result = this.pattern.Replace(input, m =>
            {
                if (m.Groups["someone"].Success)
                {
                    found = true;
                    return Account;
                }

                return m.Groups["keep"].Success ? m.Value
                    : m.Groups["name"].Success ? this.Label(m.Value) ?? UnknownCharacter
                    : m.Groups["url"].Success ? this.Label(m.Value) ?? UnknownCharacter
                    : m.Groups["home"].Success ? Home
                    : m.Groups["key"].Success ? Key
                    : m.Groups["email"].Success ? Email
                    : m.Groups["account"].Success ? Account
                    : m.Groups["computer"].Success ? @"\\" + Computer
                    : string.Empty;
            });

            unsure = found;
            return result;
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

            return null;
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

        // The name as written, in a URL, in a file name, and without its accents.
        private static string WordPattern(string name)
            => string.Join(@"(?:\s|%20|\+|_)+", name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(word => string.Concat(word.Select(LetterPattern))));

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
