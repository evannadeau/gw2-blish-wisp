using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class WikiLinkTests
    {
        [Theory]
        [InlineData("/wiki/Dive_Master", "https://wiki.guildwars2.com/wiki/Dive_Master")]
        [InlineData("/index.php?title=A&action=edit", "https://wiki.guildwars2.com/index.php?title=A&action=edit")]
        [InlineData("//en.wikipedia.org/wiki/sic", "https://en.wikipedia.org/wiki/sic")]
        [InlineData("https://wiki.guildwars2.com/wiki/Lake", "https://wiki.guildwars2.com/wiki/Lake")]
        [InlineData("http://example.com/a", "http://example.com/a")]
        public void AWebLinkOpens(string link, string expected) => Assert.Equal(expected, WikiLink.Url(link));

        // The links come from downloaded data, and Windows starts whatever it's given: a file, a program, another app's address.
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("calc.exe")]
        [InlineData("file:///C:/Windows/System32/calc.exe")]
        [InlineData("C:\\Windows\\System32\\calc.exe")]
        [InlineData("\\\\server\\share\\a.exe")]
        [InlineData("/\\server/share")]
        [InlineData("steam://run/1")]
        [InlineData("javascript:alert(1)")]
        // More than an address: these could reach the browser as extra arguments, or look like another site.
        [InlineData("/wiki/a\" --flag \"")]
        [InlineData(" https://example.com")]
        [InlineData("/wiki/a b")]
        [InlineData("/wiki/a\tb")]
        [InlineData("https://wiki.guildwars2.com@example.com/")]
        // Stuck on behind the wiki's name, these would open another site.
        [InlineData("@example.com/a")]
        [InlineData(".example.com/a")]
        public void AnythingElseDoesNot(string link) => Assert.Null(WikiLink.Url(link));
    }
}
