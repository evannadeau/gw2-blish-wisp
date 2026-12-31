using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // Every name here is made up.
    public class SupportPackageTests
    {
        private static readonly DiagnosticsRedactor Redactor = new DiagnosticsRedactor(new[] { "Tarn Ashfall", "Zoë Vale" }, new[] { "Sample Player.1234" });

        private static DiagnosticsInfo Info(int current = 0, int previous = 0, string entry = "x")
            => new DiagnosticsInfo
            {
                NowUtc = new DateTime(2026, 1, 2),
                CurrentLog = new LogText(Enumerable.Range(0, current).Select(i => $"current {i}: {entry}\n")),
                PreviousLog = new LogText(Enumerable.Range(0, previous).Select(i => $"previous {i}: {entry}\n")),
            };

        private static SupportPackage Make(SupportAnswers answers, DiagnosticsInfo info = null, int max = SupportPackage.MaxBytes)
            => SupportPackage.Make(info ?? Info(), Redactor, "1.2.3", answers, max);

        private static JsonElement Json(SupportPackage package) => JsonDocument.Parse(package.Body).RootElement;

        [Fact]
        public void TheRequestHasWhatTheServerExpects()
        {
            var package = Make(new SupportAnswers("it \"broke\"\r\ntwice", "nothing", "me@example.com"));
            var json = Json(package);
            Assert.Equal(new[] { "format", "wisp", "what", "doing", "contact", "file" }, json.EnumerateObject().Select(p => p.Name));
            Assert.Equal(1, json.GetProperty("format").GetInt32());
            Assert.Equal("1.2.3", json.GetProperty("wisp").GetString());
            Assert.Equal("it \"broke\"\ntwice", json.GetProperty("what").GetString());
            Assert.Equal("nothing", json.GetProperty("doing").GetString());
            Assert.Equal("me@example.com", json.GetProperty("contact").GetString());
        }

        [Fact]
        public void TheSavedFileIsTheSentOneWithTheAnswersInIt()
        {
            var package = Make(new SupportAnswers("one\n== Log ==", string.Empty, "me@example.com"));
            Assert.Equal(package.File, Json(package).GetProperty("file").GetString());
            Assert.Contains("== Report ==\r\nWhat happened?\r\n    one\r\n    == Log ==\r\nWhat were you doing?\r\n    (nothing)\r\nHow can I reach you?\r\n    me@example.com\r\n", package.File);
        }

        [Fact]
        public void ThePlayersNamesAreReplacedInWhatTheyWroteButNotInHowToReachThem()
        {
            var package = Make(new SupportAnswers("On tarn ashfall, not Zoe Vale", "Sample Player.1234 was in C:\\Users\\builder\\x", "Sample Player.1234"));
            var json = Json(package);
            Assert.Equal("On Character 1, not Character 2", json.GetProperty("what").GetString());
            Assert.Equal("(account) was in (home folder)\\x", json.GetProperty("doing").GetString());
            Assert.Equal("Sample Player.1234", json.GetProperty("contact").GetString());
            Assert.DoesNotContain("ashfall", package.File, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void TheAnswersStayInsideTheLimitsAfterReplacing()
        {
            var package = Make(new SupportAnswers(string.Concat(Enumerable.Repeat("Zoë Vale ", 230)), new string('d', 3000), new string('c', 99) + "\U0001F525"));
            var json = Json(package);
            Assert.InRange(json.GetProperty("what").GetString().Length, SupportText.MaxAnswer - 20, SupportText.MaxAnswer);
            Assert.Matches("^(?:Character 2 )+Character(?: 2)?$", json.GetProperty("what").GetString());
            Assert.DoesNotContain("Zo", json.GetProperty("what").GetString());
            Assert.Equal(SupportText.MaxAnswer, json.GetProperty("doing").GetString().Length);
            Assert.Equal(new string('c', 99), json.GetProperty("contact").GetString());
        }

        // The boxes stop at 2,000 characters, also in the middle of a name.
        [Theory]
        [InlineData("Zoë Va")]
        [InlineData("Zoë Vale")]
        [InlineData("Zoë ")]
        [InlineData("zoe")]
        [InlineData("tarn ash")]
        [InlineData("Tarn.A")]
        [InlineData("Sample Pla")]
        [InlineData("Sample Player.12")]
        public void ANameCutAtTheLimitLeavesNoFragment(string end)
        {
            var text = string.Concat(Enumerable.Repeat("word ", 400));
            text = text.Substring(0, SupportText.MaxAnswer - end.Length - 1) + " " + end;
            var json = Json(Make(new SupportAnswers(text, text)));
            foreach (var answer in new[] { "what", "doing" })
            {
                var sent = json.GetProperty(answer).GetString();
                Assert.Matches("^(?:word )+w?o?r?d?(?: Character [12]| \\(account\\))?$", sent);
                Assert.True(sent.Length > 1900);
            }
        }

        // A web address has no spaces.
        [Theory]
        [InlineData("Zo%C3%AB%20Va")]
        [InlineData("Zo%C3%AB%20Vale")]
        [InlineData("Zo%C3%AB%20Vale/Zo%C3%AB%20V")]
        [InlineData("Tarn%20A")]
        public void ANameCutInALongWordLeavesNoFragment(string end)
        {
            foreach (var start in new[] { "see https://example.com/", "https://example.com/" })
            {
                var text = start + string.Concat(Enumerable.Repeat("page/", 400));
                text = text.Substring(0, SupportText.MaxAnswer - end.Length - 1) + "/" + end;
                Assert.Matches("^(?:see )?https://example.com/(?:page/)+(?:p?a?g?e?|p?a?g?e?/Character)$", Json(Make(new SupportAnswers(text))).GetProperty("what").GetString());
            }
        }

        [Theory]
        [InlineData(101)]
        [InlineData(250)]
        public void ALastWordOver100CharactersGoesToo(int length)
        {
            var text = string.Concat(Enumerable.Repeat("word ", 400)).Substring(0, SupportText.MaxAnswer - length - 1) + " ";
            text += new string('x', length - 8) + "/Tarn%20";
            Assert.Matches("^(?:word )+w?o?r?d?$", Json(Make(new SupportAnswers(text))).GetProperty("what").GetString());
        }

        // Without spaces (one very long word, or Chinese) only its end goes.
        [Fact]
        public void OneLongWordAtTheLimitIsStillSent()
            => Assert.Equal(new string('x', 1700), Json(Make(new SupportAnswers(new string('x', 2000)))).GetProperty("what").GetString());

        [Fact]
        public void TheEndOfAShorterTextStays()
            => Assert.Equal("I met Zoë", Json(Make(new SupportAnswers("I met Zoë"))).GetProperty("what").GetString());

        // Only the log has it, with its digits.
        [Fact]
        public void AnAccountNameFromBlishsLogIsReplacedWithoutItsDigitsToo()
        {
            var characters = new System.Collections.Generic.List<string>();
            var accounts = new System.Collections.Generic.List<string>();
            DiagnosticsLog.FindNames(DiagnosticsLog.Parse("21:01:42.1220 | INFO  | Blish_HUD.Gw2WebApiService | Associated API key \"Some One.4321\" with characters: \"Bram\"\n"), characters, accounts);
            var package = SupportPackage.Make(Info(), new DiagnosticsRedactor(characters, accounts), "1.2.3", new SupportAnswers("some one, SomeOne and Some One.4321 broke"));
            Assert.Equal("(account), (account) and (account) broke", Json(package).GetProperty("what").GetString());
        }

        [Fact]
        public void HalfAnEmojiIsNoProblem() => Assert.Equal("a?b", Json(Make(new SupportAnswers("x", "y", "a\ud800b"))).GetProperty("contact").GetString());

        [Fact]
        public void NothingIsCutBelowTheLimit()
        {
            var package = Make(new SupportAnswers("x"), Info(50, 50));
            Assert.DoesNotContain("left out", package.File);
            Assert.Contains("previous 0:", package.File);
        }

        // Quotes, line ends and letters with an accent take more bytes than characters.
        [Theory]
        [InlineData("plain text of some length")]
        [InlineData("\"quotes\" and \\slashes\\ \n   and lines\n")]
        [InlineData("ëëëëëëëëëëëëëëëëë あああああ \U0001F525")]
        public void OverTheLimitTheOldestEntriesGo(string entry)
        {
            var info = Info(2000, 1000, entry);
            var whole = Make(new SupportAnswers("x"), Info(2000, 1000, entry), int.MaxValue).Body.Length;
            var package = Make(new SupportAnswers("x"), info, whole - 2000);

            // No more than needed goes: an entry and the line about it are far less than this.
            Assert.InRange(package.Body.Length, whole - 2600, whole - 2000);
            Assert.DoesNotContain("previous 0:", package.File);
            Assert.Contains("previous 999:", package.File);
            Assert.Contains("current 0:", package.File);
            Assert.Matches(@"the session before ==\r\n\(\d+ older entries left out\)\r\n", package.File);
            Assert.Equal(package.File, Json(package).GetProperty("file").GetString());
        }

        [Fact]
        public void TheSessionBeforeGoesBeforeAnyOfThisOne()
        {
            var package = Make(new SupportAnswers("x"), Info(2000, 1000), 20000);
            Assert.InRange(package.Body.Length, 19000, 20000);
            Assert.Contains("(1000 older entries left out)", package.File);
            Assert.DoesNotContain("previous", package.File);
            Assert.DoesNotContain("current 0:", package.File);
            Assert.Contains("current 1999:", package.File);
        }

        [Fact]
        public void TheLargestReportFits()
        {
            var info = Info(4000, 1500, new string('\\', 40));
            var package = Make(new SupportAnswers(new string('あ', 2000), new string('"', 2000), new string('ë', 100)), info);
            Assert.Equal(307200, SupportPackage.MaxBytes);
            Assert.InRange(package.Body.Length, 307200 - 1000, 307200);
        }

        [Fact]
        public void ALogThatWasntFoundIsNoProblem()
        {
            var info = new DiagnosticsInfo();
            Assert.Contains("(not found)", Make(new SupportAnswers("x"), info, 10).File);
        }
    }
}
