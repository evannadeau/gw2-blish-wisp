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

        private static SavedAchievement Done(int id) => new SavedAchievement { Id = id, Bits = new List<int> { 0, 2 }, Current = 5, Max = 5, Done = true, Unlocked = true };

        private static Dictionary<int, string> Resets(params (int Id, string Name)[] resets) => resets.ToDictionary(r => r.Id, r => r.Name);

        // records: what the API's records in the cache say.
        private static bool Save(SavedProgressStore store, string time, SavedAchievement[] achievements, params (int Id, string Name)[] records)
            => store.Save(Utc(time), achievements, id => Resets(records).TryGetValue(id, out var name) ? name : null);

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
            var saved = new SavedProgress(Utc("2026-12-29 20:00"), new[] { Done(1), Done(2), Done(3) }, Resets((2, GameReset.Daily), (3, GameReset.Weekly)));
            var reset = saved.ResetBy(Utc("2026-12-30 01:00"), _ => null);
            Assert.Equal(new[] { 2 }, reset);
            var now = saved.Without(reset).ToDictionary(a => a.Id);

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

        // The record came in only after the start, and says it's a daily.
        [Fact]
        public void WhatIsLearnedLaterCountsToo()
        {
            var saved = new SavedProgress(Utc("2026-12-29 20:00"), new[] { Done(1), Done(2) }, Resets());
            Assert.Empty(saved.ResetBy(Utc("2026-12-30 01:00"), _ => null));
            Assert.Equal(new[] { 2 }, saved.ResetBy(Utc("2026-12-30 01:00"), id => id == 2 ? GameReset.Daily : null));
            Assert.Empty(saved.ResetBy(Utc("2026-12-29 21:00"), id => id == 2 ? GameReset.Daily : null));
        }

        [Fact]
        public void SavedProgressNeverStopsTheRealFetch()
        {
            Assert.True(ProgressRule.MustFetch(ProgressSource.None, false, true));
            Assert.True(ProgressRule.MustFetch(ProgressSource.Saved, false, true));
            Assert.False(ProgressRule.MustFetch(ProgressSource.Account, false, true));
            Assert.All(new[] { ProgressSource.None, ProgressSource.Saved, ProgressSource.Account }, s => Assert.True(ProgressRule.MustFetch(s, true, true)));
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
            Assert.True(Save(this.Store(), "2026-12-30 20:15:30", new[] { Done(7), new SavedAchievement { Id = 3, Current = 1, Max = 4, Repeated = 2, Unlocked = false } }, (7, GameReset.Weekly)));

            var back = this.Store().Load();
            Assert.Equal(Utc("2026-12-30 20:15:30"), back.SavedUtc);
            Assert.Equal(DateTimeKind.Utc, back.SavedUtc.Kind);
            Assert.Equal(new[] { 3, 7 }, back.Achievements.Select(a => a.Id));
            Assert.Equal((1, 4, false, 2, false), (back.Achievements[0].Current, back.Achievements[0].Max, back.Achievements[0].Done, back.Achievements[0].Repeated, back.Achievements[0].Unlocked));
            Assert.Null(back.Achievements[0].Bits);
            Assert.Equal(new[] { 0, 2 }, back.Achievements[1].Bits);
            Assert.True(back.Achievements[1].Done);
            Assert.Equal(Resets((7, GameReset.Weekly)), back.Resets);
            Assert.False(File.Exists(this.FilePath + ".tmp"));
            Assert.Empty(this.warnings);
        }

        // 1.1.0.
        [Fact]
        public void WhoseItIsComesBackToo_AndAnotherAccountIsWorthASave()
        {
            var store = this.Store();
            Assert.True(store.Save(Utc("2026-12-30 20:00"), new[] { Done(1) }, _ => null, "aaaa"));
            Assert.Equal(("aaaa", false), (this.Store().Load().Account, this.Store().Load().SeveralAccounts));
            Assert.False(store.Save(Utc("2026-12-30 20:05"), new[] { Done(1) }, _ => null, "aaaa"));

            // Two new accounts can have the same progress.
            Assert.True(store.Save(Utc("2026-12-30 20:10"), new[] { Done(1) }, _ => null, "bbbb", true));
            Assert.Equal(("bbbb", true), (this.Store().Load().Account, this.Store().Load().SeveralAccounts));
        }

        [Fact]
        public void AFileFrom101HasNoAccount_AndOneFromNowIsStillFormat1()
        {
            _ = Directory.CreateDirectory(this.folder);
            File.WriteAllText(this.FilePath, "{\"version\":1,\"savedUtc\":\"2026-12-30T20:00:00Z\",\"achievements\":[{\"id\":1,\"done\":true}],\"resets\":{\"1\":\"daily\"}}");
            var saved = this.Store().Load();
            Assert.Equal((null, false, 1), (saved.Account, saved.SeveralAccounts, saved.Achievements.Count));

            // The same progress, now with its account.
            Assert.True(this.Store().Save(Utc("2026-12-30 20:05"), saved.Achievements, _ => null, "aaaa"));
            Assert.Contains("\"version\":1,", File.ReadAllText(this.FilePath));
            Assert.Contains("\"account\":\"aaaa\"", File.ReadAllText(this.FilePath));
            Assert.Equal(Resets((1, GameReset.Daily)), this.Store().Load().Resets);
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

            Assert.True(Save(store, "2026-12-30 20:00", new[] { Done(1) }));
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
            Assert.True(Save(this.Store(), "2026-12-30 20:00", new[] { Done(1) }));
            File.WriteAllText(this.FilePath + ".tmp", "{\"version\":1,\"sav");
            Assert.Single(this.Store().Load().Achievements);
            Assert.True(Save(this.Store(), "2026-12-30 20:05", new[] { Done(1), Done(2) }));
            Assert.Equal(2, this.Store().Load().Achievements.Count);
        }

        [Fact]
        public void NothingNewIsNotWritten_AlsoInTheNextSession()
        {
            var store = this.Store();
            Assert.True(Save(store, "2026-12-30 20:00", new[] { Done(1), Done(2) }, (2, GameReset.Daily)));
            Assert.False(Save(store, "2026-12-30 20:05", new[] { Done(2), Done(1) }, (2, GameReset.Daily)));
            Assert.False(Save(this.Store(), "2026-12-30 23:59", new[] { Done(1), Done(2) }));
            Assert.True(Save(store, "2026-12-30 20:10", new[] { Done(1) }));
        }

        [Fact]
        public void ADailyDoneAgainAfterItsResetIsWritten()
        {
            var store = this.Store();
            Assert.True(Save(store, "2026-12-30 20:00", new[] { Done(2) }, (2, GameReset.Daily)));
            Assert.True(Save(store, "2026-12-31 20:00", new[] { Done(2) }));
            Assert.Empty(this.Store().Load().ResetBy(Utc("2026-12-31 21:00"), _ => null));
        }

        // The same answer again: only the records are new.
        [Fact]
        public void LearningThatItResetsIsWorthASave()
        {
            var store = this.Store();
            Assert.True(Save(store, "2026-12-30 20:00", new[] { Done(1), Done(2) }));
            Assert.True(Save(store, "2026-12-30 20:00", new[] { Done(1), Done(2) }, (2, GameReset.Daily)));
            Assert.False(Save(store, "2026-12-30 20:00", new[] { Done(1), Done(2) }, (2, GameReset.Daily)));
            Assert.Equal(new[] { 2 }, this.Store().Load().ResetBy(Utc("2026-12-31 01:00"), _ => null));
        }

        // Neither a session without the record nor an answer without the achievement makes Wisp forget it.
        [Fact]
        public void WhetherItResetsIsRemembered()
        {
            Assert.True(Save(this.Store(), "2026-12-30 20:00", new[] { Done(1), Done(2) }, (2, GameReset.Daily)));
            Assert.True(Save(this.Store(), "2026-12-30 21:00", new[] { Done(1) }));
            Assert.Equal(Resets((2, GameReset.Daily)), this.Store().Load().Resets);
            Assert.True(Save(this.Store(), "2026-12-30 22:00", new[] { Done(1), Done(2) }));
            Assert.Equal(new[] { 2 }, this.Store().Load().ResetBy(Utc("2026-12-31 01:00"), _ => null));
        }

        [Fact]
        public void AFolderThatCantBeWrittenIsSaidOnce()
        {
            File.WriteAllText(this.folder, "a file where the folder should be");
            try
            {
                var store = this.Store();
                Assert.False(Save(store, "2026-12-30 20:00", new[] { Done(1) }));
                Assert.False(Save(store, "2026-12-30 20:05", new[] { Done(1) }));
                Assert.Single(this.warnings);
            }
            finally
            {
                File.Delete(this.folder);
            }
        }
    }
}
