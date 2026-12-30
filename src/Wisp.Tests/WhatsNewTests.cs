using System;
using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class WhatsNewTests
    {
        private static readonly WhatsNew.Note[] Some =
        {
            new WhatsNew.Note("0.30.0", null, "d", "e"),
            new WhatsNew.Note("0.22.0", "Profiles", "a", "b"),
            new WhatsNew.Note("0.9.0", null, "c"),
        };

        [Theory]
        [InlineData(null, 3)] // from a version without notes
        [InlineData("", 3)]
        [InlineData("0.9.0", 2)] // compared as versions, not as text
        [InlineData("0.22.0", 1)]
        [InlineData("0.30.0", 0)]
        [InlineData("1.0.0", 0)] // went back a version
        public void ShowsWhatCameAfterTheLastOneSeen(string seen, int expected)
            => Assert.Equal(expected, WhatsNew.Unseen(Some, seen).Count);

        [Fact]
        public void TheNewestLinesWinWhenTheyDontAllFit()
            => Assert.Equal(new[] { "d", "e", "a" }, WhatsNew.Lines(Some));

        // 0.21.0 to 0.23.0 were test builds: players come from 0.20.2, which stored nothing, and testers dismissed the 0.22.0 one.
        [Theory]
        [InlineData(null)]
        [InlineData("0.22.0")]
        public void TheNoteFor0240Shows(string seen)
            => Assert.Contains(WhatsNew.Unseen(seen), n => n.Version == "0.24.0" && n.SettingsGroup == SettingGroups.ProfilesGroup);

        [Fact]
        public void TheNoteFor0241LeavesRoomForTheProfilesPage()
        {
            Assert.Equal("0.25.0", Assert.Single(WhatsNew.Unseen("0.24.0")).Version);

            var lines = WhatsNew.Lines(WhatsNew.Unseen(null));
            Assert.Equal(WhatsNew.MaxLines, lines.Count);
            Assert.Contains(lines, l => l.StartsWith("Each character can have its own Target List"));
            Assert.Contains(lines, l => l.StartsWith("Pathing profiles"));
        }

        [Fact]
        public void DismissingShowsNothingMore() => Assert.Empty(WhatsNew.Unseen(WhatsNew.Latest));

        [Fact]
        public void TheNotesAreNewestFirst_Fit_AndPointToARealPage()
        {
            var versions = WhatsNew.Notes.Select(n => Version.Parse(n.Version)).ToList();
            Assert.Equal(versions.OrderByDescending(v => v), versions);
            Assert.All(WhatsNew.Notes, n =>
            {
                Assert.InRange(n.Lines.Count, 1, WhatsNew.MaxLines);
                Assert.All(n.Lines, l => Assert.InRange(l.Length, 1, WhatsNew.MaxLineLength));
                Assert.True(n.SettingsGroup is null || SettingGroups.Order.Contains(n.SettingsGroup));
            });
        }
    }
}
