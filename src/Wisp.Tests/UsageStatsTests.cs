using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // Nothing here goes to the real address: the handler answers itself.
    [Collection("usage")]
    public sealed class UsageStatsTests : IDisposable
    {
        private const string Stored = "{\"result\":\"stored\"}";
        private const string Deleted = "{\"result\":\"deleted\"}";

        private readonly string folder = Path.Combine(Path.GetTempPath(), "wisp-usage-" + Guid.NewGuid().ToString("N"));
        private readonly FakeServer handler = new FakeServer();
        private readonly WispServer server;
        private readonly List<string> log = new List<string>();
        private readonly List<string> ids = new List<string>();
        private readonly List<UsageStats> all = new List<UsageStats>();
        private UsageSample sample = new UsageSample { InGame = true, Character = "Zara Moonfall", PackItems = PackItemsMode.Tracked };
        private DateTime now = new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc);
        private int looks;

        public UsageStatsTests()
        {
            _ = Directory.CreateDirectory(this.folder);
            this.server = new WispServer(this.handler);
        }

        public void Dispose()
        {
            this.all.ForEach(s => s.Stop());
            this.server.Dispose();
            foreach (var file in Directory.GetFiles(this.folder))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(this.folder, true);
        }

        private string ChoiceFile => Path.Combine(this.folder, UsageFiles.ChoiceName);

        private string CountsFile => Path.Combine(this.folder, UsageFiles.CountsName);

        // The lock is there while Wisp runs, and empty.
        private IEnumerable<string> Files => Directory.GetFiles(this.folder).Where(f => !f.EndsWith(UsageFiles.LockName));

        private void Log(string line)
        {
            lock (this.log)
            {
                this.log.Add(line);
            }
        }

        private UsageStats Start(string version = "0.31.0")
        {
            var stats = new UsageStats(new UsageFiles(() => this.folder, this.Log), this.server, version, () => { this.looks++; return this.sample; }, this.Log, () => this.now, () =>
            {
                this.ids.Add(Guid.NewGuid().ToString());
                return this.ids.Last();
            }, () => 0, work => work()); // no spreading, and in step with the test; UsageSharedFolderTests has it as it runs
            this.all.Add(stats);
            return stats;
        }

        private UsageStats Shared()
        {
            var stats = this.Start();
            stats.Answer(true);
            return stats;
        }

        private static void Play(UsageStats stats, int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                stats.Update(1);
            }
        }

        private static async Task Until(Func<bool> done)
        {
            for (var i = 0; i < 1000 && !done(); i++)
            {
                await Task.Delay(5);
            }

            Assert.True(done(), "it didn't happen");
        }

        // Looks, which start a sending when it's due, until there were this many, and its end.
        private async Task Send(UsageStats stats, int requests)
        {
            stats.Update(1);
            await Until(() =>
            {
                if (this.handler.Count < requests)
                {
                    stats.Update(1);
                }

                return this.handler.Count >= requests;
            });
            await Task.Delay(20);
            Assert.Equal(requests, this.handler.Count);
        }

        private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

        private int[] Numbers => this.handler.Bodies.Where(b => b.Path == "/v1/stats").Select(b => Json(b.Body).GetProperty("report").GetInt32()).ToArray();

        // Everything that counts, for more than an hour, then every way to save and stop.
        private void UseEverything(UsageStats stats)
        {
            Play(stats, 4000);
            foreach (UsageAction action in Enum.GetValues(typeof(UsageAction)))
            {
                stats.Count(action);
            }

            stats.ProgressCame(new[] { (1, 1, true) });
            stats.ProgressCame(new[] { (2, 1, true) });
            stats.Save();
        }

        [Fact]
        public async Task WithoutAnAnswerNothingIsCountedStoredOrSent()
        {
            var stats = this.Start();
            this.UseEverything(stats);
            await stats.DeleteAsync();
            await Task.Delay(50);
            stats.Stop();

            Assert.True(this.Start().Now.Asking); // and it's asked again
            Assert.Equal(0, this.looks);
            Assert.Empty(this.ids);
            Assert.Empty(this.Files);
            Assert.Equal(0, this.handler.Count);
        }

        [Fact]
        public async Task ANoIsKept_AndNothingIsCountedOrSent()
        {
            var stats = this.Start();
            stats.Answer(false);
            this.UseEverything(stats);
            await Task.Delay(50);
            stats.Stop();
            stats = this.Start("0.32.0");
            this.UseEverything(stats);

            Assert.False(stats.Now.Asking);
            Assert.False(stats.Now.Sharing);
            Assert.False(stats.Now.CanDelete);
            Assert.Equal(0, this.looks);
            Assert.Empty(this.ids);
            Assert.Equal(new[] { this.ChoiceFile }, this.Files);
            Assert.Equal(0, this.handler.Count);
        }

        // Also with a report made up for it.
        [Theory]
        [InlineData(null)]
        [InlineData("no")]
        public async Task TheSenderItselfRefusesWithoutAYes(string answer)
        {
            var choice = new UsageChoice { Answer = answer, Id = UsageReportTests.Id };
            var sender = new UsageSender(this.server, id => choice.Answer == UsageChoice.Yes && id == choice.Id, id => false);
            var report = new UsageHour { Seconds = 9 }.ToReport(choice.Id, 1);

            Assert.Equal(UsageOutcome.NotAllowed, (await sender.SendAsync(report, CancellationToken.None)).Outcome);
            Assert.Equal(UsageOutcome.NotAllowed, (await sender.DeleteAsync(choice.Id, CancellationToken.None)).Outcome);
            Assert.Equal(UsageOutcome.NotAllowed, (await sender.SendAsync(null, CancellationToken.None)).Outcome);
            Assert.Equal(0, this.handler.Count);

            choice.Answer = UsageChoice.Yes;
            Assert.Equal(UsageOutcome.Stored, (await sender.SendAsync(report, CancellationToken.None)).Outcome);
            Assert.Equal(1, this.handler.Count);
            Assert.Equal(UsageOutcome.NotAllowed, (await sender.SendAsync(new UsageHour().ToReport(Guid.NewGuid().ToString(), 1), CancellationToken.None)).Outcome);
            Assert.Equal(1, this.handler.Count);
        }

        [Fact]
        public async Task AnHourIsSentOnce_WithTheIdOfTheYes()
        {
            var stats = this.Shared();
            Play(stats, 3599);
            Assert.Equal(0, this.handler.Count);
            await this.Send(stats, 1);

            var (path, body) = this.handler.Bodies.Single();
            Assert.Equal("/v1/stats", path);
            var report = UsageReportTests.AssertTheServerTakes(body);
            Assert.Equal(Assert.Single(this.ids), report.GetProperty("id").GetString());
            Assert.Equal((1, 60), (report.GetProperty("report").GetInt32(), report.GetProperty("minutes").GetInt32()));

            this.now = this.now.AddDays(1);
            await this.Send(stats, 1);
            Assert.Contains(body.Replace("\r\n", "\n"), stats.WhatsSent()); // exactly as sent
        }

        [Fact]
        public async Task TheLastPartOfAnHourIsSentAtTheNextStart()
        {
            var stats = this.Shared();
            Play(stats, 90);
            stats.Count(UsageAction.HideAll);
            stats.Stop();
            Assert.Equal(0, this.handler.Count);
            Assert.DoesNotContain("Zara", File.ReadAllText(this.CountsFile));

            // By a newer Wisp: it still says which one it was counted with.
            await this.Send(this.Start("0.32.0"), 1);
            var report = UsageReportTests.AssertTheServerTakes(this.handler.Bodies.Single().Body);
            Assert.Equal((2, 1, 1), (report.GetProperty("minutes").GetInt32(), report.GetProperty("hideAll").GetInt32(), report.GetProperty("characters").GetInt32()));
            Assert.Equal("0.31.0", report.GetProperty("wisp").GetString());
        }

        [Fact]
        public void NoReportWithoutPlay()
        {
            this.sample = new UsageSample { InGame = false };
            var stats = this.Shared();
            this.UseEverything(stats);
            stats.Stop();
            Play(this.Start(), 5);
            Assert.Equal(0, this.handler.Count);
        }

        [Fact]
        public async Task TheNumberGoesOnAfterARestartAndUnticking_AndStartsAgainOnlyWithANewId()
        {
            var stats = this.Shared();
            Play(stats, 3599);
            await this.Send(stats, 1);
            Play(stats, 30);
            stats.Stop();

            this.now = this.now.AddMinutes(1);
            stats = this.Start("0.32.0");
            await this.Send(stats, 2);
            stats.Answer(false);
            stats.Answer(true);
            Play(stats, 3599);
            await this.Send(stats, 3);
            Assert.Equal(new[] { 1, 2, 3 }, this.Numbers);
            _ = Assert.Single(this.ids);

            this.handler.Answer = (200, Deleted);
            await stats.DeleteAsync();
            this.handler.Answer = (200, Stored);
            stats.Answer(true);
            Play(stats, 3599);
            await this.Send(stats, 5);
            Assert.Equal(new[] { 1, 2, 3, 1 }, this.Numbers);
            Assert.Equal(2, this.ids.Count);
            Assert.Equal(this.ids[1], Json(this.handler.Bodies.Last().Body).GetProperty("id").GetString());
        }

        // Used twice, the second report would be lost without an error.
        [Fact]
        public void TheNumberIsOnDiskBeforeTheReportGoes()
        {
            var onDisk = 0;
            this.handler.Before = () => onDisk = Json(File.ReadAllText(this.ChoiceFile)).GetProperty("LastReport").GetInt32();
            var stats = this.Shared();
            Play(stats, 3600);
            Assert.True(SpinWait.SpinUntil(() => this.handler.Count == 1, 5000));
            Assert.Equal(1, onDisk);
        }

        [Fact]
        public async Task ANumberThatCantBeSavedIsntUsed()
        {
            var stats = this.Shared();

            // A folder in the way of the file that's written first.
            var way = Directory.CreateDirectory(this.ChoiceFile + ".tmp");
            Play(stats, 4000);
            await Task.Delay(50);
            Assert.Equal(0, this.handler.Count);

            way.Delete();
            Play(stats, 61);
            await this.Send(stats, 1);
            Assert.Equal(new[] { 1 }, this.Numbers);
            Assert.Equal(60, Json(this.handler.Bodies.Single().Body).GetProperty("minutes").GetInt32());
        }

        [Theory]
        [InlineData(200, "{\"result\":\"stored\"}", 5)]
        [InlineData(200, "{\"result\":\"duplicate\"}", 5)]
        [InlineData(400, "{\"error\":\"invalid\",\"field\":\"hideAll\"}", 5)]
        [InlineData(400, "{\"error\":\"notJson\"}", 5)]
        [InlineData(413, "{\"error\":\"tooLarge\"}", 5)]
        [InlineData(415, "{\"error\":\"notJson\"}", 5)]
        public async Task ADoneOrRefusedReportGoesAway_AndTheNextFollowsAFewSecondsLater(int status, string body, int seconds)
        {
            var stats = await this.WithTwoWaiting((status, body));
            await this.Later(stats, seconds, 2);
            Assert.Equal(new[] { 1, 2 }, this.Numbers);

            this.now = this.now.AddDays(3);
            await this.Send(stats, 2);
        }

        [Theory]
        [InlineData(429, "{\"error\":\"idLimit\"}", 12 * 3600)]
        [InlineData(429, "{\"error\":\"dailyLimit\"}", 12 * 3600)]
        [InlineData(429, "{\"error\":\"other\"}", 60)]
        [InlineData(429, "error code: 1015", 60)]
        [InlineData(503, "{\"error\":\"tryLater\"}", 3600)]
        [InlineData(500, "", 3600)]
        [InlineData(404, "", 3600)]
        [InlineData(405, "", 3600)]
        [InlineData(302, "", 3600)]
        [InlineData(200, "<html>Log in to this network</html>", 3600)]
        [InlineData(200, "{\"result\":\"deleted\"}", 3600)]
        [InlineData(0, "", 3600)]
        public async Task AReportThatDidntGetThereIsKept_AndTriedAgainWhenItsTime(int status, string body, int seconds)
        {
            var stats = await this.WithTwoWaiting((status, body));
            this.handler.Answer = (200, Stored);

            // A restart doesn't make it sooner.
            stats.Stop();
            stats = this.Start();
            await this.Later(stats, seconds, 2);
            Assert.Equal(new[] { 1, 1 }, this.Numbers);
            Assert.Equal(this.handler.Bodies[0].Body, this.handler.Bodies[1].Body);
        }

        private async Task<UsageStats> WithTwoWaiting((int, string) answer)
        {
            this.handler.Answer = (503, "");
            var stats = this.Shared();
            Play(stats, 3599);
            await this.Send(stats, 1);
            Play(stats, 3600);
            await Task.Delay(20);
            this.handler.Bodies.Clear();
            this.now = this.now.Date.AddDays(1).AddHours(12);
            this.sample = new UsageSample { InGame = false };
            this.handler.Answer = answer;
            await this.Send(stats, 1);
            return stats;
        }

        // Nothing just before, and one right after.
        private async Task Later(UsageStats stats, int seconds, int requests)
        {
            var at = this.now.AddSeconds(seconds);
            this.now = at.AddSeconds(-1);
            await this.Send(stats, requests - 1);
            this.now = seconds == 12 * 3600 ? at.AddMinutes(1) : at;
            await this.Send(stats, requests);
        }

        [Fact]
        public async Task GoneStopsItUntilTheNextVersion_AndDeletingStillWorks()
        {
            var stats = await this.WithTwoWaiting((410, "{\"error\":\"gone\"}"));
            this.sample = new UsageSample { InGame = true };
            this.now = this.now.AddDays(9);
            var before = this.looks;
            this.UseEverything(stats);
            stats.Stop();
            stats = this.Start();
            this.UseEverything(stats);
            await Task.Delay(50);
            Assert.Equal(1, this.handler.Count);
            Assert.Equal(before, this.looks);
            Assert.True(stats.Now.Sharing);
            Assert.Equal(UsageText.Gone, stats.Now.Message);

            this.handler.Answer = (200, Stored);
            stats.Stop();
            stats = this.Start("0.32.0");
            await this.Send(stats, 2);
            Assert.Equal(new[] { 1, 1 }, this.Numbers);
            stats.Stop();

            stats = this.Start();
            this.handler.Answer = (200, Deleted);
            await stats.DeleteAsync();
            Assert.False(stats.Now.CanDelete);
        }

        [Fact]
        public async Task AtMostFortyEightWait_AndTheOldestGoes()
        {
            this.handler.Answer = (0, "");
            var stats = this.Shared();
            Play(stats, 3600);
            await Until(() => this.handler.Count == 1);
            await Task.Delay(100); // no connection; after it there's no other thread that Update could skip a second for
            for (var i = 1; i < 50; i++)
            {
                Play(stats, 3600);
            }

            stats.Stop();
            this.handler.Bodies.Clear();
            this.handler.Answer = (200, Stored);
            this.now = this.now.AddDays(1);
            this.sample = new UsageSample { InGame = false };
            stats = this.Start();
            for (var i = 1; i <= 48; i++)
            {
                await this.Send(stats, i);
                this.now = this.now.AddSeconds(5);
            }

            await this.Send(stats, 48);
            Assert.Equal(Enumerable.Range(3, 48), this.Numbers);
        }

        [Fact]
        public async Task UntickingStopsItAndDeletesTheCounts_ButTheIdStays()
        {
            this.handler.Answer = (503, "");
            var stats = this.Shared();
            Play(stats, 3599);
            await this.Send(stats, 1);
            stats.Save();
            Assert.True(File.Exists(this.CountsFile));

            stats.Answer(false);
            Assert.False(File.Exists(this.CountsFile));
            this.now = this.now.AddDays(1);
            this.UseEverything(stats);
            await Task.Delay(50);
            Assert.Equal(1, this.handler.Count);
            Assert.False(File.Exists(this.CountsFile));
            Assert.True(stats.Now.CanDelete);
            Assert.Equal(UsageText.StillStored, stats.Now.Message);
            Assert.Contains(this.ids[0], File.ReadAllText(this.ChoiceFile));
        }

        [Fact]
        public async Task DeletingClearsTheServer_ThenForgetsTheId()
        {
            this.handler.Answer = (503, "");
            var stats = this.Shared();
            Play(stats, 3599);
            await this.Send(stats, 1);
            this.handler.Answer = (200, Deleted);
            await stats.DeleteAsync();

            Assert.Equal(("/v1/delete", "{\"id\":\"" + this.ids[0] + "\"}"), this.handler.Bodies.Last());
            Assert.False(File.Exists(this.CountsFile));
            Assert.DoesNotContain(this.ids[0], File.ReadAllText(this.ChoiceFile));
            Assert.False(stats.Now.Sharing);
            Assert.False(stats.Now.CanDelete);
            Assert.False(stats.Now.Asking);

            // The report that waited doesn't go after it.
            this.now = this.now.AddDays(1);
            this.UseEverything(stats);
            await Task.Delay(50);
            Assert.Equal(2, this.handler.Count);
        }

        [Theory]
        [InlineData(0, "")]
        [InlineData(400, "{\"error\":\"notJson\"}")]
        [InlineData(429, "{\"error\":\"dailyLimit\"}")]
        [InlineData(429, "")]
        [InlineData(503, "{\"error\":\"tryLater\"}")]
        [InlineData(200, "<html>")]
        [InlineData(200, "{\"result\":\"stored\"}")]
        public async Task WhenDeletingFailsItSaysSo_KeepsTheId_AndSendsNothing(int status, string body)
        {
            var stats = this.Shared();
            Play(stats, 3599);
            await this.Send(stats, 1);
            this.handler.Answer = (status, body);
            await stats.DeleteAsync();
            Assert.Contains("still there", stats.Now.Message);
            Assert.False(stats.Now.Sharing);

            // Also after a restart.
            this.UseEverything(stats);
            stats.Stop();
            stats = this.Start();
            this.UseEverything(stats);
            Assert.True(stats.Now.CanDelete);
            Assert.Equal(2, this.handler.Count);

            this.handler.Answer = (200, Deleted);
            await stats.DeleteAsync();
            Assert.Equal(this.handler.Bodies[1], this.handler.Bodies[2]);
            Assert.False(stats.Now.CanDelete);
        }

        [Fact]
        public async Task ADeleteWaitsForTheReportThatsOnItsWay()
        {
            var stats = this.Shared();
            var hold = new TaskCompletionSource<bool>();
            this.handler.Hold = hold.Task;
            Play(stats, 3600);
            await Until(() => this.handler.Count == 1);

            var deleting = stats.DeleteAsync();
            await Task.Delay(50);
            Assert.Equal(1, this.handler.Count);
            Assert.False(stats.Now.CanAnswer);
            Assert.False(stats.Now.CanDelete);

            this.handler.Answer = (200, Deleted);
            hold.SetResult(true);
            await deleting;
            Assert.Equal(new[] { "/v1/stats", "/v1/delete" }, this.handler.Bodies.Select(b => b.Path));
            Assert.False(stats.Now.CanDelete);
            Assert.False(File.Exists(this.CountsFile));
        }

        [Fact]
        public async Task StoppingMidSendKeepsTheReport()
        {
            var stats = this.Shared();
            this.handler.Hold = new TaskCompletionSource<bool>().Task;
            Play(stats, 3600);
            await Until(() => this.handler.Count == 1);
            stats.Stop();
            this.handler.Hold = Task.CompletedTask;
            await Task.Delay(20);
            this.sample = new UsageSample { InGame = false };
            await this.Send(this.Start(), 2);
            Assert.Equal(new[] { 1, 1 }, this.Numbers);
        }

        [Theory]
        [InlineData("")]
        [InlineData("\0\0\0\0")]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("\"yes\"")]
        [InlineData("{\"Answer\":\"yes\"")]
        [InlineData("{\"Answer\":\"yes\",\"Format\":1}")]
        [InlineData("{\"Answer\":true,\"Format\":1,\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"}")]
        [InlineData("{\"Answer\":\"Yes\",\"Format\":1,\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"}")]
        [InlineData("{\"Answer\":\"yes\",\"Format\":1,\"Id\":\"Zara Moonfall\"}")]
        [InlineData("{\"Answer\":\"yes\",\"Format\":1,\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\",\"LastReport\":-1}")]
        [InlineData("{\"Answer\":\"yes\",\"Format\":0,\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"}")]
        [InlineData("{\"Format\":1,\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\",\"LastReport\":4}")]
        public async Task ADamagedAnswerIsNoYes(string text)
        {
            File.WriteAllText(this.ChoiceFile, text);
            var stats = this.Start();
            this.UseEverything(stats);
            await Task.Delay(20);
            Assert.True(stats.Now.Asking);
            Assert.False(stats.Now.Sharing);
            Assert.Equal(0, this.looks);
            Assert.Equal(0, this.handler.Count);

            stats.Answer(true);
            Assert.True(stats.Now.Sharing);
        }

        [Theory]
        [InlineData("")]
        [InlineData("{\"Hour\":")]
        [InlineData("null")]
        [InlineData("{\"Hour\":null,\"Waiting\":null,\"LastSent\":null}")]
        [InlineData("{\"Hour\":{\"Seconds\":\"x\"}}")]
        [InlineData("{\"Waiting\":[null,{\"Id\":\"11111111-1111-4111-8111-111111111111\",\"Report\":7}],\"NextSendUtc\":\"9999-01-01T00:00:00Z\"}")]
        public async Task DamagedCountsStartAgain(string text)
        {
            this.Shared().Stop();
            File.WriteAllText(this.CountsFile, text);
            var stats = this.Start();
            Assert.True(stats.Now.Sharing);
            Play(stats, 3599);
            await this.Send(stats, 1);
            Assert.Equal(new[] { 1 }, this.Numbers);
        }

        [Fact]
        public void AnAnswerThatCantBeOpenedIsntWrittenOver()
        {
            this.Shared().Stop();
            var before = File.ReadAllText(this.ChoiceFile);
            var files = new UsageFiles(() => throw new IOException("in use"), this.Log);
            var stats = new UsageStats(files, this.server, "0.31.0", () => this.sample, this.Log);
            stats.Answer(true);
            this.UseEverything(stats);
            Assert.False(stats.Now.Asking);
            Assert.False(stats.Now.Sharing);
            Assert.False(stats.Now.CanAnswer);
            Assert.Equal(UsageText.Unreadable, stats.Now.Message);
            Assert.Equal(before, File.ReadAllText(this.ChoiceFile));
        }

        [Fact]
        public void AYesThatCantBeSavedIsNoYes()
        {
            _ = Directory.CreateDirectory(this.ChoiceFile + ".tmp");
            var stats = this.Shared();
            Assert.False(stats.Now.Sharing);
            Assert.True(stats.Now.Asking);
            Assert.Equal(UsageText.YesNotSaved, stats.Now.Message);
            Play(stats, 5);
            Assert.Equal(0, this.looks);
            Directory.Delete(this.ChoiceFile + ".tmp");
        }

        [Fact]
        public void ANoThatCantBeSavedStillHolds_AndIsSavedLater()
        {
            var stats = this.Shared();
            var off = Path.Combine(this.folder, UsageFiles.OffName);
            _ = Directory.CreateDirectory(this.ChoiceFile + ".tmp");
            _ = Directory.CreateDirectory(off);
            stats.Answer(false);
            Assert.False(stats.Now.Sharing);
            Assert.Equal(UsageText.NoNotSaved, stats.Now.Message);
            Directory.Delete(this.ChoiceFile + ".tmp");
            Directory.Delete(off);
            stats.Stop();
            Assert.False(this.Start().Now.Sharing);
        }

        // The game's API is asked every few minutes, so the first answer after a yes can have what was done before it.
        [Fact]
        public void WhatWasDoneBeforeTheYesIsntCounted()
        {
            var stats = this.Shared();
            Play(stats, 1);
            stats.ProgressCame(new[] { (1, 9, true) });
            stats.ProgressCame(new[] { (1, 2, false), (2, 0, true) });
            var hour = Json(Between(stats.WhatsSent(), "SO FAR"));
            Assert.Equal((2, 1), (hour.GetProperty("stepsUnguided").GetInt32(), hour.GetProperty("achievementsUnguided").GetInt32()));
        }

        private static string Between(string text, string after)
        {
            var start = text.IndexOf('{', text.IndexOf(after, StringComparison.Ordinal));
            return text.Substring(start, text.IndexOf('}', start) + 1 - start);
        }

        // Once a second, whatever the frame rate, and nothing at all in between.
        [Fact]
        public void AFrameCostsNextToNothing()
        {
            var stats = this.Shared();
            stats.Update(0.001);
#if NET8_0_OR_GREATER
            var before = GC.GetAllocatedBytesForCurrentThread();
#endif
            for (var i = 0; i < 99; i++)
            {
                stats.Update(0.01);
            }

#if NET8_0_OR_GREATER
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
#endif
            Assert.Equal(0, this.looks);
            for (var i = 0; i < 1000; i++)
            {
                stats.Update(0.01);
            }

            Assert.InRange(this.looks, 9, 11);
        }

        [Fact]
        public void ALookThatFailsDoesntReachTheGame()
        {
            var stats = new UsageStats(new UsageFiles(() => this.folder, this.Log), this.server, "0.31.0", () => throw new InvalidOperationException("Zara Moonfall"), this.Log);
            stats.Answer(true);
            Play(stats, 10);
            Assert.DoesNotContain("Zara", Assert.Single(this.log));
        }

        [Fact]
        public async Task TheIdIsNeverInTheLogTheDiagnosticsFileOrAProblemReport()
        {
            var stats = this.Shared();
            foreach (var answer in new[] { (200, Stored), (400, "{\"error\":\"invalid\",\"field\":\"" + this.ids[0] + "\"}"), (503, ""), (0, ""), (410, "") })
            {
                this.handler.Answer = answer;
                var before = this.handler.Count;
                Play(stats, 3600);
                await Until(() => this.handler.Count > before);
                await Task.Delay(20);
                this.now = this.now.AddDays(1);
            }

            await stats.DeleteAsync();
            stats.Save();
            File.WriteAllText(this.CountsFile, "{");
            stats.Stop();
            _ = this.Start();
            Assert.NotEmpty(this.log);
            Assert.All(this.log, line => Assert.DoesNotContain(this.ids[0], line, StringComparison.OrdinalIgnoreCase));

            // Its files are listed by name and size. If the id got in the log some other way, or the player wrote it, it's replaced.
            var redactor = new DiagnosticsRedactor(new string[0], new string[0]);
            var info = new DiagnosticsInfo { CurrentLog = new LogText(this.log.Append($"some line with {this.ids[0]}\n").Select(redactor.Redact)) };
            info.Files.AddRange(DiagnosticsFiles.List(this.folder));
            Assert.Contains(info.Files, f => f.Name == UsageFiles.ChoiceName);
            var package = SupportPackage.Make(info, redactor, "0.31.0", new SupportAnswers("my id is " + this.ids[0]));
            Assert.DoesNotContain(this.ids[0], package.File, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(this.ids[0], Encoding.UTF8.GetString(package.Body), StringComparison.OrdinalIgnoreCase);
        }

        private sealed class FakeServer : HttpMessageHandler
        {
            public List<(string Path, string Body)> Bodies { get; } = new List<(string, string)>();

            public int Count
            {
                get
                {
                    lock (this.Bodies)
                    {
                        return this.Bodies.Count;
                    }
                }
            }

            // Status 0: no connection.
            public (int Status, string Body) Answer { get; set; } = (200, Stored);

            public Task Hold { get; set; } = Task.CompletedTask;

            public Action Before { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.Equal("https://wisp.evannadeau.ca", request.RequestUri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("application/json", request.Content.Headers.ContentType.ToString());
                var body = await request.Content.ReadAsStringAsync();
                this.Before?.Invoke();
                lock (this.Bodies)
                {
                    this.Bodies.Add((request.RequestUri.AbsolutePath, body));
                }

                _ = await Task.WhenAny(this.Hold, Task.Delay(Timeout.Infinite, token));
                token.ThrowIfCancellationRequested();
                var (status, text) = this.Answer;
                return status == 0 ? throw new HttpRequestException("no such host") : new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(text) };
            }
        }
    }
}
