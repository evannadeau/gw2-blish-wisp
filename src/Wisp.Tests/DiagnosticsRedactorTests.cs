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
        [InlineData("Zara.Moonfall", "Character 2")]
        [InlineData("zara,moonfall", "Character 2")]
        [InlineData("Zara/Moonfall", "Character 2")]
        [InlineData("Mara Zara Moonfall", "Character 1 Character 2")]
        [InlineData("On mara.zara.moonfall now", "On Character 1 Character 2 now")]
        [InlineData("MaraZaraMoonfall", "Character 1 Character 2")]
        [InlineData("Mara Zara Mara Zara", "Character 1 Character 1")]
        [InlineData("Mara ZaraZara Moonfall", "Character 1Character 2")]
        [InlineData("Mara Zara Moonfall Peak", "Character 1 Character 2 Character 3")]
        [InlineData(@"C:\Users\Mara Zara Moonfall\x", @"(home folder)\x")]
        public void ReplacesNamesWrittenTogether(string text, string expected)
        {
            var redactor = new DiagnosticsRedactor(new[] { "Mara Zara", "Zara Moonfall", "Moonfall Peak" });
            Assert.Equal(expected, redactor.Redact(text));
        }

        // Two words or more, also short ones: where one name ends and the next starts there's a capital after a small letter.
        [Theory]
        [InlineData("Al BoCy Du", "Character 1Character 2")]
        [InlineData("AlBoCyDu", "Character 1Character 2")]
        [InlineData("Zara MoonfallZara Moonfall", "Character 3Character 3")]
        public void ReplacesNamesWrittenTogetherWithoutASpace(string text, string expected)
            => Assert.Equal(expected, new DiagnosticsRedactor(new[] { "Al Bo", "Cy Du", "Zara Moonfall", "Zarathea" }).Redact(text));

        // What gets through, as docs/DIAGNOSTICS-DESIGN.md says: a name of one word, or without that capital, or with letters after it.
        [Theory]
        [InlineData("ZaratheaZarathea", "ZaratheaZarathea")]
        [InlineData("Zara MoonfallZarathea", "Character 1Zarathea")]
        [InlineData("zara moonfallzara moonfall", "zara moonfallzara moonfall")]
        [InlineData("Zara Moonfalls", "Zara Moonfalls")]
        [InlineData("Zara: Moonfall", "Zara: Moonfall")]
        public void NamesThatGetThrough(string text, string expected)
            => Assert.Equal(expected, new DiagnosticsRedactor(new[] { "Zara Moonfall", "Zarathea" }).Redact(text));

        [Theory]
        [InlineData("Dark Night", "I was in the dark. Night fell.")]
        [InlineData("Dark Night", "It was dark, night fell")]
        [InlineData("Ring Leader", "the gathering leader")]
        [InlineData("In The Dark", "within the darkness")]
        [InlineData("In The Dark", "Within The Darkness")]
        public void OrdinaryTextWithTheLettersOfANameStays(string name, string text)
            => Assert.Equal(text, new DiagnosticsRedactor(new[] { name }).Redact(text));

        // An ordinary sentence, not a folder's name.
        [Theory]
        [InlineData("Since I moved to OneDrive - the list is empty after a restart")]
        [InlineData("OneDrive - Windows moved my Documents there")]
        [InlineData("I use OneDrive - it's on")]
        [InlineData("I use \"OneDrive - The List Is Empty")]
        [InlineData("It says \"OneDrive - The List Is Empty\" now")]
        [InlineData("It says 'OneDrive - the list is empty'")]
        public void OrdinaryTextAfterOneDriveStays(string text) => Assert.Equal(text, Redactor.Redact(text));

        [Theory]
        [InlineData(@"In D:\OneDrive - Some School the list is empty after a restart", @"In D:\OneDrive the list is empty after a restart")]
        [InlineData(@"In D:\OneDrive - University of Somewhere the list is empty", @"In D:\OneDrive the list is empty")]
        [InlineData(@"In D:\OneDrive - contoso the list is empty", @"In D:\OneDrive the list is empty")]
        [InlineData(@"In D:\OneDrive - contoso the list is empty after a restart and/or an update", @"In D:\OneDrive the list is empty after a restart and/or an update")]
        [InlineData(@"D:\OneDrive - Society for the Prevention of Cruelty to Animals", @"D:\OneDrive to Animals")]
        [InlineData("D:/OneDrive - the calgary board of education", "D:/OneDrive calgary board of education")]
        public void OnlyTheOrganisationGoes(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        // What's left of a name that's cut off at a limit still gives it away.
        [Theory]
        [InlineData(@"C:\Users\{0}\x", @"(home folder)\x")]
        [InlineData(@"C:\Users\{0}", "(home folder)")]
        [InlineData(@"no access to C:\Users\{0} right here, or there", "no access to (home folder) right here, or there")]
        [InlineData(@"C:\Users\Other {0} was not found today", "(home folder) was not found today")]
        [InlineData(@"C:\Users\Other Smith-Jones was not found today", "(home folder) was not found today")]
        [InlineData(@"C:\Users\O'Person was not found today", "(home folder) was not found today")]
        [InlineData(@"""C:\Users\{0}"" was", @"""(home folder)"" was")]
        [InlineData("in /home/{0}/x", "in (home folder)/x")]
        [InlineData(@"\\srv\share\Users\{0}\x", @"(home folder)\x")]
        [InlineData(@"D:\{0}\Users\builder\x", @"(home folder)\x")]
        [InlineData("GET /v2/characters/{0} failed", "GET /v2/characters/(character) failed")]
        [InlineData(@"D:\OneDrive - {0}\x", @"D:\OneDrive\x")]
        public void ALongNameLeavesNothingBehind(string text, string expected)
        {
            foreach (var length in new[] { 40, 64, 65, 120, 255 })
            {
                Assert.Equal(expected, Redactor.Redact(text.Replace("{0}", "X" + new string('y', length - 1))));
            }

            // Percent-encoded, a letter takes nine.
            Assert.Equal("(home folder)/x", Redactor.Redact("C:/Users/" + string.Concat(Enumerable.Repeat("%E3%81%82", 255)) + "/x"));
        }

        [Fact]
        public void AListOfNamesInAnAddressGoesAsAWhole()
        {
            var names = string.Join(",", Enumerable.Range(0, 60).Select(i => "Some One" + (char)('a' + (i % 26))));
            Assert.Equal("GET /v2/characters?ids=(character)", Redactor.Redact("GET /v2/characters?ids=" + names));
            Assert.Equal("GET /v2/characters?ids=(character)&v=1 failed", Redactor.Redact("GET /v2/characters?ids=" + names + "&v=1 failed"));
        }

        [Theory]
        [InlineData(@"open \\?\UNC\some-pc\share\x", @"open \\?\UNC\(computer)\share\x")]
        [InlineData(@"open \\?\UNC\some-pc\share\Users\builder\x", @"open (home folder)\x")]
        [InlineData(@"open \\?\C:\Users\builder\x", @"open \\?\(home folder)\x")]
        [InlineData(@"open \??\C:\Users\builder\x", @"open \??\(home folder)\x")]
        [InlineData(@"open \\some-pc\C$\Users\builder\x", @"open (home folder)\x")]
        [InlineData(@"open \\some-pc\C$\games\x", @"open \\(computer)\C$\games\x")]
        [InlineData(@"open \\some-pc", @"open \\(computer)")]
        [InlineData(@"open '\\some-pc'", @"open '\\(computer)'")]
        [InlineData(@"open \\some-pc@SSL\DavWWWRoot\x", @"open \\(computer)\DavWWWRoot\x")]
        [InlineData(@"open \\some-pc@SSL@8443\DavWWWRoot\Users\builder\x", @"open (home folder)\x")]
        [InlineData(@"open \\[fe80::1%4]\share\x", @"open \\(computer)\share\x")]
        [InlineData(@"{""p"":""\\\\some-pc\\share\\x""}", @"{""p"":""\\\\(computer)\\share\\x""}")]
        [InlineData("open //some-pc/share/x", "open //(computer)/share/x")]
        [InlineData("open file://some-pc/share/x", "open file://(computer)/share/x")]
        [InlineData("open file:////some-pc/share/x", "open file:////(computer)/share/x")]
        [InlineData("open smb://some-pc/share/x", "open smb://(computer)/share/x")]
        [InlineData("open smb://some-pc/share/Users/builder/x", "open smb:(home folder)/x")]
        [InlineData("p=%5C%5Csome-pc%5Cshare%5Cx", "p=%5C%5C(computer)%5Cshare%5Cx")]
        [InlineData(@"open \\wsl$\Ubuntu\home\builder\x", @"open (home folder)\x")]
        [InlineData(@"open \\srv\profiles$\Other Person\x", @"open (home folder)\x")]
        [InlineData(@"open \\srv\homes\builder\x", @"open (home folder)\x")]
        [InlineData(@"open \\srv\UserData\builder", "open (home folder)")]
        [InlineData(@"open E:\a\b\c\d\e\f\Users\builder\x", @"open (home folder)\x")]
        [InlineData("open E:/a/b/c/d/e/f/Users/builder/x", "open (home folder)/x")]
        [InlineData(@"open %DISK%\Users\builder\x", @"open %DISK%\(home folder)\x")]
        [InlineData(@"open \Device\HarddiskVolume3\Users\builder\x", @"open (home folder)\x")]
        public void ReplacesUnusualNetworkPaths(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

        [Theory]
        [InlineData("https://www.example.com/a/Users/list")]
        [InlineData("https://api.guildwars2.com/v2/account")]
        [InlineData(@"https:\/\/www.example.com\/a")]
        [InlineData(@"E:\games\wisp\profiles\index.json")]
        [InlineData("a // b")]
        [InlineData("file:///D:/games/x")]
        public void LeavesOtherAddressesAlone(string text) => Assert.Equal(text, Redactor.Redact(text));

        [Theory]
        [InlineData("TarnAshfall.json", "Character 1.json")]
        [InlineData("tarn-ashfall", "Character 1")]
        [InlineData("ZoeBrightwood", "Character 2")]
        [InlineData("Tarn\nAshfall", "Character 1")]
        public void ReplacesANameWrittenInOneWord(string text, string expected) => Assert.Equal(expected, Redactor.Redact(text));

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
        [InlineData("/Users/a")]
        [InlineData("/Users/a ")]
        [InlineData("//a ")]
        [InlineData("\\\\a")]
        [InlineData("C:\\Users\\a ")]
        [InlineData("'C:\\Users\\a ")]
        [InlineData("C:\\Users\\Aa Aa Aa ")]
        [InlineData("http:/Users/")]
        [InlineData("/characters/a ")]
        [InlineData("/characters?ids=a ")]
        [InlineData("OneDrive - a")]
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
