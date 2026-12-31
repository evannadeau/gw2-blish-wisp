using System.Collections.Generic;
using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class PathingProfilePageTests
    {
        private static readonly Dictionary<string, string> Characters = new Dictionary<string, string> { ["Cy"] = null, ["Ann"] = "Main", ["bo"] = "Story run" };

        [Fact]
        public void YouAreFirst_ThenTheOthersByName()
        {
            var rows = PathingProfilePage.Rows("Cy", "Cy", Characters);
            Assert.Equal(new[] { "Cy (you)", "Ann", "bo" }, rows.Select(r => r.Label));
            Assert.Equal(new[] { null, "Main", "Story run" }, rows.Select(r => r.Profile));
        }

        // At character select it's still the one that was played last. On Leave alone Wisp doesn't switch, and you can be anyone.
        [Theory]
        [InlineData(null, "Ann (you)")]
        [InlineData(" ", "Ann (you)")]
        [InlineData("bo", "bo (you)")]
        [InlineData("New", "New (you)")]
        public void YouAreWhoYouPlay(string playing, string first)
        {
            var rows = PathingProfilePage.Rows(playing, "Ann", Characters);
            Assert.Equal(first, rows[0].Label);
            Assert.Single(rows, r => r.IsYou);
            Assert.Equal(first == "New (you)" ? 4 : 3, rows.Count);
        }

        [Theory]
        [InlineData(false, false, 1, false, false, false, false)] // the first visit
        [InlineData(false, false, 2, false, false, false, true)] // profiles from before, and the checkbox off
        [InlineData(true, false, 1, true, false, false, false)] // turned on at character select
        [InlineData(true, true, 1, false, true, false, false)]
        [InlineData(true, true, 2, false, true, true, true)]
        [InlineData(true, false, 2, true, false, true, true)]
        public void WhatShowsWhen(bool on, bool live, int profiles, bool waiting, bool characters, bool newCharacters, bool picker)
        {
            var show = PathingProfilePage.Show(on, live, profiles);
            Assert.Equal((waiting, characters, newCharacters, picker), (show.Waiting, show.Characters, show.NewCharacters, show.Picker));
        }

        [Fact]
        public void TheCounts()
        {
            Assert.Equal(new[] { "", ", no changes", ", 1 change", ", 12 changes" }, new int?[] { null, 0, 1, 12 }.Select(PathingProfilePage.Changes));
            Assert.Equal(("Your 12 changes become part of ", ", for everyone:"), PathingProfilePage.TurnOffQuestion(12));
            Assert.Equal("Your 1 change becomes part of ", PathingProfilePage.TurnOffQuestion(1).Before);
            Assert.Equal("Your changes become part of ", PathingProfilePage.TurnOffQuestion(null).Before);
        }

        // What SettingEntriesView gives a page, less its scroll bar.
        private static int PageWidth(int window)
        {
            var tab = window - WindowTopLayout.WispContentLeft - WindowTopLayout.WispContentRight;
            return tab - SettingGroups.MenuWidth(tab) - SettingGroups.MenuGap - 24;
        }

        [Theory]
        [InlineData(WindowTopLayout.WispMinWindowWidth)]
        [InlineData(WindowTopLayout.WispDefaultWindowWidth)]
        [InlineData(WindowTopLayout.WispMaxWindowWidth)]
        public void ARowFitsAtEveryWindowWidth(int window)
        {
            var width = PageWidth(window);
            var at = PathingProfilePage.Columns(width);

            Assert.True(at.ProfileWidth >= 150, $"{at.ProfileWidth} px for the profile and its changes");
            Assert.True(at.ButtonWidth >= 100);
            Assert.True(at.Profile + at.ProfileWidth < at.Add);
            Assert.True(at.Add + at.ButtonWidth < at.Back);
            Assert.True(at.Back + at.ButtonWidth <= width);
        }

        [Fact]
        public void TheBottomLineIsTheLastThingSaid()
        {
            var line = new PathingProfilePage.LastLine();
            line.See("Loaded Main", null);
            Assert.Equal("Loaded Main", line.Text);
            line.See("Loaded Main", "Hid 5 items");
            Assert.Equal("Hid 5 items", line.Text);
            line.Say("Loaded Main");
            line.See("Loaded Main", "Hid 5 items");
            Assert.Equal("Loaded Main", line.Text);

            // The other character's profile was put on, which forgets the hide.
            line.See("Loaded Main for this character", null);
            Assert.Equal("Loaded Main for this character", line.Text);
            line.Say(null);
            Assert.Equal("Loaded Main for this character", line.Text);
        }
    }
}
