using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public sealed class SavedProgressTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "wisp-progress-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> info = new List<string>();
        private readonly List<string> warnings = new List<string>();

        public void Dispose()
        {
            if (Directory.Exists(this.folder))
            {
                Directory.Delete(this.folder, true);
            }
        }

        private string FilePath => Path.Combine(this.folder, SavedProgressStore.FileName);

        private SavedProgressStore Store() => new SavedProgressStore(() => this.folder, this.info.Add, this.warnings.Add);

        private static DateTime Utc(string time) => DateTime.Parse(time, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);

        private static SavedAchievement Done(int id, string resets = null)
            => new SavedAchievement { Id = id, Bits = new List<int> { 0, 2 }, Current = 5, Max = 5, Done = true, Unlocked = true, Resets = resets };

        // 2026-12-28 is a Monday.
        [Theory]
        [InlineData("2026-12-30 23:59:59", "2026-12-31 00:00:00", true)]
        [InlineData("2026-12-31 00:00:00", "2026-12-31 23:59:59", false)]
        [InlineData("2026-12-30 00:00:00", "2026-12-30 23:59:59", false)]
        [InlineData("2026-12-20 12:00:00", "2026-12-30 12:00:00", true)]
        public void ADailyResetsAtMidnightUtc(string saved, string now, bool passed)
            => Assert.Equal(passed, GameReset.Passed(GameReset.Daily, Utc(saved), Utc(now)));

        [Theory]
        [InlineData("2026-12-28 07:29:59", "2026-12-28 07:30:00", true)]
        [InlineData("2026-12-28 07:30:00", "2027-01-04 07:29:59", false)]
        [InlineData("2026-12-28 07:30:00", "2027-01-04 07:30:00", true)]
        [InlineData("2026-12-27 23:00:00", "2026-12-28 07:29:59", false)] // Monday already, but not reset yet
        [InlineData("2026-12-21 07:29:59", "2026-12-28 07:29:59", true)]
        [InlineData("2026-12-27 12:00:00", "2026-12-29 12:00:00", true)]
        public void AWeeklyResetsOnMondayAtHalfPastSevenUtc(string saved, string now, bool passed)
            => Assert.Equal(passed, GameReset.Passed(GameReset.Weekly, Utc(saved), Utc(now)));

        [Fact]
        public void NothingElseResets_AndASaveFromTheFutureCountsAsReset()
        {
            Assert.False(GameReset.Passed(null, Utc("2020-01-01"), Utc("2026-12-30")));
            Assert.False(GameReset.Passed(null, Utc("2027-01-01"), Utc("2026-12-30")));
            Assert.True(GameReset.Passed(GameReset.Daily, Utc("2027-01-01"), Utc("2026-12-30")));
            Assert.True(GameReset.Passed(GameReset.Weekly, Utc("2027-01-01"), Utc("2026-12-30")));
        }

        [Fact]
        public void WhatHasResetIsNotDone_AndStaysUnlocked()
        {
            var saved = new SavedProgress(Utc("2026-12-29 20:00"), new[] { Done(1), Done(2, GameReset.Daily), Done(3, GameReset.Weekly) });
            var now = saved.At(Utc("2026-12-30 01:00")).ToDictionary(a => a.Id);

            Assert.True(now[1].Done);
            Assert.True(now[3].Done);
            Assert.False(now[2].Done);
            Assert.Equal(0, now[2].Current);
            Assert.Equal(5, now[2].Max);
            Assert.Null(now[2].Bits);
            Assert.True(now[2].Unlocked);

            // The saved one itself isn't changed: the next save is compared with it.
            Assert.True(saved.Achievements[1].Done);
        }

        [Fact]
        public void SavedProgressNeverStopsTheRealFetch()
        {
            Assert.True(ProgressRule.MustFetch(ProgressSource.None, false));
            Assert.True(ProgressRule.MustFetch(ProgressSource.Saved, false));
            Assert.False(ProgressRule.MustFetch(ProgressSource.Account, false));
            Assert.All(new[] { ProgressSource.None, ProgressSource.Saved, ProgressSource.Account }, s => Assert.True(ProgressRule.MustFetch(s, true)));
        }

        [Theory]
        [InlineData(false, false, false, AchievementApiStatus.Loading)]
        [InlineData(true, false, false, AchievementApiStatus.NoPermission)]
        [InlineData(true, true, true, AchievementApiStatus.ApiUnreachable)]
        [InlineData(true, true, false, AchievementApiStatus.Loading)]
        public void ProblemsAreStillToldBehindSavedProgress(bool subtoken, bool permitted, bool failed, AchievementApiStatus expected)
        {
            Assert.Equal(expected, ProgressRule.Status(ProgressSource.None, subtoken, () => permitted, failed));
            Assert.Equal(expected, ProgressRule.Status(ProgressSource.Saved, subtoken, () => permitted, failed));
            Assert.Equal(AchievementApiStatus.Ok, ProgressRule.Status(ProgressSource.Account, subtoken, () => permitted, failed));
            Assert.StartsWith("Progress from your last session", AchievementApiStatusText.For(expected, hasProgress: true));
        }

        [Fact]
        public void TheTextNamesTheProblem()
        {
            Assert.Equal("Progress from your last session", AchievementApiStatusText.For(AchievementApiStatus.Loading, true));
            Assert.Contains("API key", AchievementApiStatusText.For(AchievementApiStatus.NoPermission, true));
            Assert.Contains("reach the API", AchievementApiStatusText.For(AchievementApiStatus.ApiUnreachable, true));
            Assert.Null(AchievementApiStatusText.For(AchievementApiStatus.Ok, true));
        }

        [Fact]
        public void ItComesBackAsSaved()
        {
            var time = Utc("2026-12-30 20:15:30");
            Assert.True(this.Store().Save(time, new[] { Done(7, GameReset.Weekly), new SavedAchievement { Id = 3, Current = 1, Max = 4, Repeated = 2, Unlocked = false } }));

            var back = this.Store().Load();
            Assert.Equal(time, back.SavedUtc);
            Assert.Equal(DateTimeKind.Utc, back.SavedUtc.Kind);
            Assert.Equal(new[] { 3, 7 }, back.Achievements.Select(a => a.Id));
            Assert.Equal((1, 4, false, 2, false), (back.Achievements[0].Current, back.Achievements[0].Max, back.Achievements[0].Done, back.Achievements[0].Repeated, back.Achievements[0].Unlocked));
            Assert.Null(back.Achievements[0].Bits);
            Assert.Equal(new[] { 0, 2 }, back.Achievements[1].Bits);
            Assert.True(back.Achievements[1].Done);
            Assert.Equal(GameReset.Weekly, back.Achievements[1].Resets);
            Assert.False(File.Exists(this.FilePath + ".tmp"));
            Assert.Empty(this.warnings);
        }

        [Fact]
        public void NoFileIsOneLineAndNoFolder()
        {
            var store = this.Store();
            Assert.Null(store.Load());
            Assert.Null(store.Load());
            Assert.Single(this.info);
            Assert.Empty(this.warnings);
            Assert.False(Directory.Exists(this.folder));
        }

        [Theory]
        [InlineData("")]
        [InlineData("{\"version\":1,\"savedUtc\":\"2026-12-30T20:00:00Z\",\"achievements\":[{\"id\":1,\"do")] // cut off
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData("{\"version\":1,\"achievements\":[{\"id\":1}]}")]
        [InlineData("{\"version\":1,\"savedUtc\":\"2026-12-30T20:00:00Z\"}")]
        [InlineData("{\"version\":2,\"savedUtc\":17,\"achievements\":\"another shape\"}")]
        public void AFileThatCantBeUsedIsIgnoredWithOneLine_AndReplaced(string content)
        {
            _ = Directory.CreateDirectory(this.folder);
            File.WriteAllText(this.FilePath, content);

            var store = this.Store();
            Assert.Null(store.Load());
            Assert.Single(this.warnings);
            Assert.Empty(this.info);

            Assert.True(store.Save(Utc("2026-12-30 20:00"), new[] { Done(1) }));
            Assert.Single(this.warnings);
            Assert.Single(this.Store().Load().Achievements);
        }

        [Fact]
        public void AnIdThatIsInItTwiceCountsOnce()
        {
            _ = Directory.CreateDirectory(this.folder);
            File.WriteAllText(this.FilePath, "{\"version\":1,\"savedUtc\":\"2026-12-30T20:00:00Z\",\"achievements\":[{\"id\":1},null,{\"id\":1,\"done\":true}]}");
            Assert.True(Assert.Single(this.Store().Load().Achievements).Done);
        }

        [Fact]
        public void AWriteThatStoppedHalfwayLeavesTheOldFile()
        {
            Assert.True(this.Store().Save(Utc("2026-12-30 20:00"), new[] { Done(1) }));
            File.WriteAllText(this.FilePath + ".tmp", "{\"version\":1,\"sav");
            Assert.Single(this.Store().Load().Achievements);
            Assert.True(this.Store().Save(Utc("2026-12-30 20:05"), new[] { Done(1), Done(2) }));
            Assert.Equal(2, this.Store().Load().Achievements.Count);
        }

        [Fact]
        public void NothingNewIsNotWritten_AlsoInTheNextSession()
        {
            var store = this.Store();
            Assert.True(store.Save(Utc("2026-12-30 20:00"), new[] { Done(1), Done(2, GameReset.Daily) }));
            Assert.False(store.Save(Utc("2026-12-30 20:05"), new[] { Done(2, GameReset.Daily), Done(1) }));
            Assert.False(this.Store().Save(Utc("2026-12-30 23:59"), new[] { Done(1), Done(2, GameReset.Daily) }));
            Assert.True(store.Save(Utc("2026-12-30 20:10"), new[] { Done(1) }));
        }

        [Fact]
        public void ADailyDoneAgainAfterItsResetIsWritten()
        {
            var store = this.Store();
            Assert.True(store.Save(Utc("2026-12-30 20:00"), new[] { Done(2, GameReset.Daily) }));
            Assert.True(store.Save(Utc("2026-12-31 20:00"), new[] { Done(2, GameReset.Daily) }));
            Assert.True(Assert.Single(this.Store().Load().At(Utc("2026-12-31 21:00"))).Done);
        }

        [Fact]
        public void WhetherItResetsIsRememberedWhenItsRecordIsntIn()
        {
            Assert.True(this.Store().Save(Utc("2026-12-30 20:00"), new[] { Done(1), Done(2, GameReset.Daily) }));
            Assert.False(this.Store().Save(Utc("2026-12-30 21:00"), new[] { Done(1), Done(2) }));
            Assert.True(this.Store().Save(Utc("2026-12-30 22:00"), new[] { Done(1), Done(2), Done(3) }));
            Assert.Equal(GameReset.Daily, this.Store().Load().Achievements[1].Resets);

            // Learned later in a session: that alone is worth a save.
            Assert.True(this.Store().Save(Utc("2026-12-30 23:00"), new[] { Done(1), Done(2), Done(3, GameReset.Weekly) }));
        }

        [Fact]
        public void AFolderThatCantBeWrittenIsSaidOnce()
        {
            File.WriteAllText(this.folder, "a file where the folder should be");
            try
            {
                var store = this.Store();
                Assert.False(store.Save(Utc("2026-12-30 20:00"), new[] { Done(1) }));
                Assert.False(store.Save(Utc("2026-12-30 20:05"), new[] { Done(1) }));
                Assert.Single(this.warnings);
            }
            finally
            {
                File.Delete(this.folder);
            }
        }
    }
}
