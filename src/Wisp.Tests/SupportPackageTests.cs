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
            Assert.Equal(SupportText.MaxAnswer, json.GetProperty("what").GetString().Length);
            Assert.DoesNotContain("Zo", json.GetProperty("what").GetString());
            Assert.Equal(SupportText.MaxAnswer, json.GetProperty("doing").GetString().Length);
            Assert.Equal(new string('c', 99), json.GetProperty("contact").GetString());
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
