using System;
using System.Diagnostics;
using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // Every name here is made up.
    public class DiagnosticsRedactorTests
    {
        private static readonly DiagnosticsRedactor Redactor = new DiagnosticsRedactor(
            new[] { "Tarn Ashfall", "Zoë Brightwood", "Ash", "Story", null, " ", "tarn ashfall" },
            new[] { "Sample Player.1234" },
            new[] { "pat_", "Pat Doe" },
            new[] { @"D:\Profiles\Pat Doe" },
            "PAT-DESKTOP");

        [Theory]
        [InlineData("Hello Tarn Ashfall!", "Hello Character 1!")]
        [InlineData("tarn ASHFALL's list", "Character 1's list")]
        [InlineData("'Tarn Ashfall' -> 'Ash'", "'Character 1' -> 'Character 3'")]
        [InlineData("Tarn  Ashfall", "Character 1")]
        [InlineData("/v2/characters/Tarn%20Ashfall/quests", "/v2/characters/Character 1/quests")]
        [InlineData("x=Tarn+Ashfall&y=1", "x=Character 1&y=1")]
        [InlineData("backup_Tarn_Ashfall_2.json", "backup_Character 1_2.json")]
        [InlineData("by%20Tarn%20Ashfall", "by%20Character 1")]
        public void ReplacesAKnownName(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData("Zoë Brightwood")]
        [InlineData("ZOË BRIGHTWOOD")]
        [InlineData("Zoe Brightwood")]
        [InlineData("Zoe\u0308 Brightwood")]
        [InlineData("Zo%C3%AB%20Brightwood")]
        [InlineData("Zo%c3%ab Brightwood")]
        [InlineData("Zo\\u00eb Brightwood")]
        public void ReplacesANameWithAnAccentHoweverItIsWritten(string text) => Assert.Equal("[Character 2]", Redactor.Redact("[" + text + "]"));

        [Theory]
        [InlineData("Flashing the ashes; Ashford; stories; Ashë; Ash2")]
        [InlineData("StoryService.LoadAsync")]
        public void LeavesLongerWordsAlone(string text) => Assert.Equal(text, Redactor.Redact(text));

        [Fact]
        public void AnOrdinaryWordIsReplacedAsAWholeWord() => Assert.Equal("Character 4: 3 stories, Character 3 and ashes", Redactor.Redact("Story: 3 stories, ash and ashes"));

        [Fact]
        public void NamesThatDifferByAnAccentKeepTheirOwnNumber()
        {
            var redactor = new DiagnosticsRedactor(new[] { "Zoe Vale", "Zoë Vale" });
            Assert.Equal("Character 1, Character 2", redactor.Redact("Zoe Vale, Zoë Vale"));
        }

        [Fact]
        public void AReplacementIsNotReplacedAgain()
        {
            var redactor = new DiagnosticsRedactor(new[] { "Tarn", "Character", "Key", "Home" });
            Assert.Equal(@"Character 1 (home folder)\x Character 2", redactor.Redact(@"Tarn C:\Users\someone\x character"));
        }

        [Fact]
        public void WispsOwnIdStays()
        {
            var redactor = new DiagnosticsRedactor(new[] { "Wisp" });
            Assert.Equal("Character 1 (schmevn.wisp)", redactor.Redact("Wisp (schmevn.wisp)"));
        }

        [Fact]
        public void TheLongestNameWins()
        {
            var redactor = new DiagnosticsRedactor(new[] { "Tarn", "Tarn Ashfall" });
            Assert.Equal("Character 2 and Character 1", redactor.Redact("Tarn Ashfall and Tarn"));
        }

        [Theory]
        [InlineData("API key \"Sample Player.1234\" is", "API key \"(account)\" is")]
        [InlineData("sample player.1234", "(account)")]
        [InlineData("for Sample Player: no", "for (account): no")]
        [InlineData("key 'Some One.4321' is", "key '(account)' is")]
        [InlineData("Other.4321 joined", "(account) joined")]
        [InlineData("Ash.4321 joined", "(account) joined")]
        public void ReplacesAccounts(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData("21:01:42.1220 -06:00")]
        [InlineData("10.0.26200.1234")]
        [InlineData("v1.3.2+Sha.720321dcc")]
        [InlineData("blishhud.20261230-210142.log")]
        [InlineData("at Foo.Bar`1.<Run>d__4.MoveNext()")]
        [InlineData("GET /v2/characters/{name}/quests -> 69 quest ids")]
        [InlineData("GET /v2/characters failed")]
        [InlineData("https://wiki.example.com/home/page")]
        [InlineData("tw_guides.some_long_category_name_with_many_words_in_it.part2")]
        public void LeavesWhatOnlyLooksLikeIt(string text) => Assert.Equal(text, Redactor.Redact(text));

        [Fact]
        public void SaysWhenAnAccountCanHaveMoreWords()
        {
            _ = Redactor.Redact("invited Some One.4321", out var unsure);
            Assert.True(unsure);
            _ = Redactor.Redact("invited \"Some One.4321\" and Sample Player.1234", out unsure);
            Assert.False(unsure);
        }

        [Theory]
        [InlineData(@"C:\Users\pat_\Documents\x.log", @"(home folder)\Documents\x.log")]
        [InlineData(@"c:/users/Pat Doe/Documents", "(home folder)/Documents")]
        [InlineData(@"C:\\Users\\pat_\\Documents", @"(home folder)\\Documents")]
        [InlineData("file:///C:/Users/Pat%20Doe/x", "file:///(home folder)/x")]
        [InlineData(@"in C:\Users\builder\source\Mod.cs:line 5", @"in (home folder)\source\Mod.cs:line 5")]
        [InlineData(@"""C:\Users\builder"" was", @"""(home folder)"" was")]
        [InlineData(@"D:\Profiles\Pat Doe\Documents", @"(home folder)\Documents")]
        [InlineData("in /home/builder/mod/Mod.cs", "in (home folder)/mod/Mod.cs")]
        [InlineData(@"\\nas\Users\pat_\x", @"(home folder)\x")]
        [InlineData(@"open \\nas\share\x", @"open \\(computer)\share\x")]
        [InlineData(@"C:\Users\pat_\OneDrive - Some School\Documents", @"(home folder)\OneDrive\Documents")]
        [InlineData(@"E:\games\pat_\blish", @"E:\games\(Windows user)\blish")]
        [InlineData("on PAT-DESKTOP", "on (computer)")]
        public void ReplacesHomeFoldersAndTheUser(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData("key 01234567-89AB-CDEF-0123-456789ABCDEF01234567-89AB-CDEF-0123-456789ABCDEF.", "key (key).")]
        [InlineData("id 01234567-89ab-cdef-0123-456789abcdef", "id (key)")]
        [InlineData("got eyJhbGciOiJI.eyJzdWIiOiIx.abc_-def ok", "got (key) ok")]
        [InlineData("https://x.com/a?access_token=abcd1234&b=1", "https://x.com/a?access_token=(key)&b=1")]
        [InlineData("Authorization: Bearer abcd1234", "Authorization: (key)")]
        [InlineData("{\"token\":\"abcd1234\"}", "{\"token\":\"(key)\"}")]
        [InlineData("sent 0123456789abcdef0123456789abcdef", "sent (key)")]
        [InlineData("mail pat.doe@example.com now", "mail (email) now")]
        public void ReplacesKeysAndAddresses(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData("GET /v2/characters/Someone%20Else/core", "GET /v2/characters/(character)/core")]
        [InlineData("GET /v2/characters/Someone Else/core", "GET /v2/characters/(character)/core")]
        [InlineData("GET /v2/characters/Ash%20Else/core", "GET /v2/characters/(character)/core")]
        [InlineData("GET /v2/characters?ids=Someone%20Else,Ash&v=1", "GET /v2/characters?ids=(character)&v=1")]
        public void ReplacesAnUnknownNameInAnAddress(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData(@"'C:\Users\pat_\OneDrive - Some School'.", @"'(home folder)\OneDrive'.")]
        [InlineData(@"D:\OneDrive - Some School", @"D:\OneDrive")]
        [InlineData(@"""D:\OneDrive - Children's School"" is gone", @"""D:\OneDrive"" is gone")]
        [InlineData(@"{""p"":""D:\\OneDrive - Some School\""}", @"{""p"":""D:\\OneDrive\""}")]
        [InlineData("file:///D:/OneDrive%20-%20Some%20School/x", "file:///D:/OneDrive/x")]
        [InlineData("D%3A%5COneDrive%20-%20Some%20School%5Cx", "D%3A%5COneDrive%5Cx")]
        public void ReplacesAnOrganisationWhateverComesAfterIt(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData(@"C:\Users\Other Person", "(home folder)")]
        [InlineData(@"C:\Users\other person", "(home folder)")]
        [InlineData(@"no access to C:\Users\Other Person.", "no access to (home folder).")]
        [InlineData(@"no access to 'C:\Users\other person' now", "no access to '(home folder)' now")]
        [InlineData(@"C:\Users\Other Person was not found today", "(home folder) was not found today")]
        [InlineData(@"C:\Users\O'Person\x", @"(home folder)\x")]
        [InlineData(@"D:\Old Disk\Users\builder\x", @"(home folder)\x")]
        [InlineData(@"\\srv\share\Users\builder\x", @"(home folder)\x")]
        [InlineData(@"\\\\srv\\share\\Users\\builder\\x", @"(home folder)\\x")]
        [InlineData("//srv/share/Users/Other Person", "(home folder)")]
        [InlineData("file://srv/Users/builder/x", "file:(home folder)/x")]
        [InlineData("file:///home/builder/x", "file://(home folder)/x")]
        [InlineData("/mnt/c/Users/builder/x", "(home folder)/x")]
        [InlineData("in /mnt/c/Users/Other Person", "in (home folder)")]
        [InlineData("C%3A%5CUsers%5Cbuilder%5Cx", "(home folder)%5Cx")]
        [InlineData("p=C%3a%2fUsers%2fOther%20Person%2fx", "p=(home folder)%2fx")]
        [InlineData("p=%2Fhome%2Fbuilder%2Fx", "p=(home folder)%2Fx")]
        [InlineData("%5C%5Csrv%5Cshare%5CUsers%5Cbuilder%5Cx", "(home folder)%5Cx")]
        [InlineData(@"one\nC:\\Users\\builder\\x", @"one\n(home folder)\\x")]
        public void ReplacesSomeoneElsesHomeFolderInEveryForm(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData(@"x\nTarn Ashfall", @"x\nCharacter 1")]
        [InlineData(@"x\r\n\tTarn Ashfall\n", @"x\r\n\tCharacter 1\n")]
        [InlineData(@"{\""name\"":\""Tarn Ashfall\""}", @"{\""name\"":\""Character 1\""}")]
        [InlineData(@"\u0022Zoë Brightwood\u0022", @"\u0022Character 2\u0022")]
        [InlineData(@"x\\nAsh", @"x\\nCharacter 3")]
        [InlineData(@"x\nSample Player.1234", @"x\n(account)")]
        [InlineData(@"x\npat_", @"x\n(Windows user)")]
        [InlineData(@"x\neyJhbGciOiJI.eyJzdWIiOiIx.abc", @"x\n(key)")]
        [InlineData(@"x\n01234567-89ab-cdef-0123-456789abcdef", @"x\n(key)")]
        [InlineData(@"\/v2\/characters\/Someone\/core", @"\/v2\/characters\/(character)\/core")]
        public void ReplacesWhatComesRightAfterAnEscapeInJson(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData("GET /v2/characters/Some One", "GET /v2/characters/(character)")]
        [InlineData("GET /v2/characters/Some One failed", "GET /v2/characters/(character) failed")]
        public void ReplacesAnUnknownNameAtTheEndOfAnAddress(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData("a")]
        [InlineData("a-")]
        [InlineData("a.")]
        [InlineData("a/")]
        [InlineData("a\\")]
        [InlineData("/")]
        [InlineData("\\")]
        [InlineData(" ")]
        [InlineData("%5C")]
        [InlineData("1a")]
        [InlineData("a@")]
        [InlineData("C:\\a ")]
        [InlineData("\\n")]
        public void VeryLongUnbrokenTextIsNoProblem(string piece)
        {
            var text = string.Concat(Enumerable.Repeat(piece, 200000 / piece.Length));
            var watch = Stopwatch.StartNew();
            _ = Redactor.Redact(text);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
        }

        [Fact]
        public void WorksWithNothingKnownAndWithBrokenText()
        {
            var redactor = new DiagnosticsRedactor(null);
            Assert.Equal("Tarn (account)", redactor.Redact("Tarn Other.4321"));
            Assert.Equal(string.Empty, redactor.Redact(null));
            Assert.Equal("a?b", redactor.Redact("a\ud800b"));
        }

        [Fact]
        public void NamesWithPatternCharactersAreTakenAsTheyAre()
        {
            var redactor = new DiagnosticsRedactor(new[] { "A.b (c)*" });
            Assert.Equal("Axb, Character 1", redactor.Redact("Axb, A.b (c)*"));
        }

        [Fact]
        public void ALongLogTakesSecondsAtMost()
        {
            var redactor = new DiagnosticsRedactor(Enumerable.Range(0, 70).Select(i => "Name" + (char)('a' + (i % 26)) + (char)('a' + (i / 26)) + " Vale"));
            var text = string.Concat(Enumerable.Repeat(@"21:01:42.1220 | WARN  | Some.Logger | something in C:\Games\x failed for nameab vale; aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" + "\n", 2000));
            var watch = Stopwatch.StartNew();
            Assert.DoesNotContain("vale", redactor.Redact(text));
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
        }
    }
}
