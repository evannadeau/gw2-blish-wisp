using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // What the review of 0.31.0 found: two copies of Wisp on one data folder, files that can't be written, and everybody sending at once.
    // As it runs in the game: the real threads and the real chance. Nothing goes to the real address: the handler answers itself.
    [Collection("usage")]
    public sealed class UsageSharedFolderTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "wisp-usage2-" + Guid.NewGuid().ToString("N"));
        private readonly Handler handler = new Handler();
        private readonly WispServer server;
        private readonly List<UsageStats> all = new List<UsageStats>();
        private readonly ConcurrentQueue<(string Line, int Thread)> log = new ConcurrentQueue<(string, int)>();
        private DateTime now = new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc);

        public UsageSharedFolderTests()
        {
            _ = Directory.CreateDirectory(this.folder);
            this.server = new WispServer(this.handler);
        }

        public void Dispose()
        {
            this.all.ForEach(s => s.Stop());
            this.server.Dispose();
            Directory.Delete(this.folder, true);
        }

        private string ChoiceFile => Path.Combine(this.folder, "usage_stats.json");

        private string CountsFile => Path.Combine(this.folder, "usage_counts.json");

        private UsageStats Start(string at = null)
        {
            void Log(string line) => this.log.Enqueue((line, Environment.CurrentManagedThreadId));
            var stats = new UsageStats(new UsageFiles(() => at ?? this.folder, Log), this.server, "0.31.0", () => new UsageSample { InGame = true }, Log, () => this.now);
            this.all.Add(stats);
            return stats;
        }

        // With pauses for the other threads: Update doesn't wait for one that writes, and seconds go by a lot faster here than in the game.
        private static void Play(UsageStats stats, int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                stats.Update(1);

                if (i % 50 == 0)
                {
                    Thread.Sleep(1);
                }
            }
        }

        // Whatever is due goes, however it was spread.
        private void PlayAndWait(params UsageStats[] copies)
        {
            for (var round = 0; round < 8; round++)
            {
                foreach (var stats in copies)
                {
                    Play(stats, 1000);
                }

                Thread.Sleep(15);
                this.now = this.now.AddHours(3);
            }
        }

        // Saving and sending have threads of their own, which a busy machine can be late with.
        private void PlayUntilSent(params UsageStats[] copies)
        {
            for (var round = 0; round < 20 && this.Numbers.Length == 0; round++)
            {
                this.PlayAndWait(copies);
            }
        }

        private JsonElement Choice => JsonDocument.Parse(File.ReadAllText(this.ChoiceFile)).RootElement;

        private int[] Numbers => this.handler.Bodies.Where(b => b.Path == "/v1/stats").Select(b => JsonDocument.Parse(b.Body).RootElement.GetProperty("report").GetInt32()).ToArray();

        // Neither the file nor what's written next to it can be made.
        private void Block()
        {
            _ = Directory.CreateDirectory(this.ChoiceFile + ".tmp");
            _ = Directory.CreateDirectory(Path.Combine(this.folder, "usage_stats.off"));
        }

        private void Unblock()
        {
            Directory.Delete(this.ChoiceFile + ".tmp");
            Directory.Delete(Path.Combine(this.folder, "usage_stats.off"));
        }

        [Fact]
        public async Task AfterOneCopyDeletes_TheOtherSendsNothingAndWritesNoYes()
        {
            var a = this.Start();
            a.Answer(true);
            var b = this.Start();
            await a.DeleteAsync();
            this.handler.Bodies.Clear();

            this.PlayAndWait(b);
            b.Stop();
            Assert.Empty(this.Numbers);
            Assert.Equal("no", this.Choice.GetProperty("Answer").GetString());
            Assert.Equal(JsonValueKind.Null, this.Choice.GetProperty("Id").ValueKind);
        }

        [Fact]
        public void AfterOneCopyUnticks_TheOtherSendsNothingAndWritesNoYes()
        {
            var a = this.Start();
            a.Answer(true);
            var b = this.Start();
            a.Answer(false);
            this.PlayAndWait(b);
            b.Stop();
            Assert.Empty(this.Numbers);
            Assert.Equal("no", this.Choice.GetProperty("Answer").GetString());
        }

        [Fact]
        public void TwoCopiesNeverUseANumberTwice()
        {
            var a = this.Start();
            a.Answer(true);
            var b = this.Start();
            this.PlayUntilSent(a, b);
            Assert.NotEmpty(this.Numbers);
            Assert.Equal(this.Numbers.Distinct(), this.Numbers);
        }

        [Fact]
        public void TheSecondCopyDoesntAsk_CantAnswer_AndSaysWhy()
        {
            var a = this.Start();
            var b = this.Start();
            Assert.True(a.IsAsking);
            Assert.False(b.IsAsking);
            Assert.False(b.Now.CanAnswer);
            Assert.False(b.Now.CanDelete);
            Assert.Contains("nother", b.Now.Message);

            a.Answer(true);
            var id = this.Choice.GetProperty("Id").GetString();
            b.Answer(false);
            b.Answer(true);
            Assert.Equal(id, this.Choice.GetProperty("Id").GetString());
            Assert.Equal("yes", this.Choice.GetProperty("Answer").GetString());
        }

        [Fact]
        public void WhenTheFirstCopyCloses_TheOtherTakesOver()
        {
            var a = this.Start();
            a.Answer(true);
            var b = this.Start();
            Assert.False(b.Now.Sharing);
            a.Stop();
            Assert.True(SpinWait.SpinUntil(() => { Play(b, 61); Thread.Sleep(5); return b.Now.Sharing; }, 5000));
            Assert.True(b.Now.CanAnswer);
        }

        // Nobody holds it, so it's only a file.
        [Fact]
        public void ALockLeftBehindDoesntBlock()
        {
            File.WriteAllText(Path.Combine(this.folder, "usage_stats.lock"), "left by a crash");
            Assert.True(this.Start().IsAsking);
        }

        // Whoever changed it: the file has the last word.
        [Theory]
        [InlineData("{\"Answer\":\"no\",\"Format\":2,\"Id\":null}")]
        [InlineData("{\"Answer\":\"yes\",\"Format\":2,\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"}")]
        [InlineData("{\"Answer\":\"yes\",\"Format\":1,\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"}")] // another PC still has 1.0.x
        [InlineData("{")]
        [InlineData(null)]
        public void TheSavedAnswerIsReadAgainBeforeASend(string text)
        {
            var stats = this.Start();
            stats.Answer(true);
            this.handler.Status = 503;
            this.PlayUntilSent(stats);
            Assert.NotEmpty(this.Numbers);
            this.handler.Bodies.Clear();
            this.handler.Status = 200;

            if (text is null)
            {
                File.Delete(this.ChoiceFile);
            }
            else
            {
                File.WriteAllText(this.ChoiceFile, text);
            }

            this.now = this.now.AddDays(2);
            Play(stats, 5);
            Thread.Sleep(50);
            Assert.Empty(this.Numbers);
            stats.Stop();
            Assert.Equal(text, File.Exists(this.ChoiceFile) ? File.ReadAllText(this.ChoiceFile) : null);
        }

        [Fact]
        public async Task ADeleteThatCantBeSavedDeletesNothing_AndSaysSo()
        {
            var stats = this.Start();
            stats.Answer(true);
            this.Block();
            await stats.DeleteAsync();
            Assert.Empty(this.handler.Bodies);
            Assert.DoesNotContain("forgotten", stats.Now.Message);
            Assert.Contains("couldn't save", stats.Now.Message);
            Assert.False(stats.Now.Sharing);
            Assert.True(stats.Now.CanDelete);

            this.Unblock();
            stats.Stop();
            Assert.False(this.Start().Now.Sharing);
        }

        // The file itself can't be replaced (another program has it), but the folder can be written.
        [Fact]
        public async Task ADeleteStaysOffAfterACrash_WhenOnlyTheFileCantBeWritten()
        {
            var stats = this.Start();
            stats.Answer(true);
            _ = Directory.CreateDirectory(this.ChoiceFile + ".tmp");
            await stats.DeleteAsync();
            Assert.Equal("/v1/delete", Assert.Single(this.handler.Bodies).Path);
            Assert.DoesNotContain("has forgotten", stats.Now.Message);

            Assert.False(this.AfterACrash().Now.Sharing);
        }

        [Fact]
        public void AnUntickStaysOffAfterACrash_WhenOnlyTheFileCantBeWritten()
        {
            var stats = this.Start();
            stats.Answer(true);
            _ = Directory.CreateDirectory(this.ChoiceFile + ".tmp");
            stats.Answer(false);
            Assert.False(this.AfterACrash().Now.Sharing);
        }

        // The same files in another folder: what a new start finds, without the old one's Stop.
        private UsageStats AfterACrash()
        {
            var copy = Directory.CreateDirectory(Path.Combine(this.folder, "copy")).FullName;
            foreach (var file in Directory.GetFiles(this.folder).Where(f => !f.EndsWith(".lock")))
            {
                File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
            }

            return this.Start(copy);
        }

        [Fact]
        public void AnUnsavedUntickIsSavedAsSoonAsItCanBe()
        {
            var stats = this.Start();
            stats.Answer(true);
            this.Block();
            stats.Answer(false);
            Assert.Contains("couldn't save", stats.Now.Message);
            this.Unblock();
            Assert.True(SpinWait.SpinUntil(() => { Play(stats, 61); Thread.Sleep(5); return this.Choice.GetProperty("Answer").GetString() == "no"; }, 5000));
            Assert.True(SpinWait.SpinUntil(() => !stats.Now.Message.Contains("couldn't save"), 5000));
        }

        [Fact]
        public async Task ADeleteWhoseOffIsntSavedKeepsTrying()
        {
            var stats = this.Start();
            stats.Answer(true);
            this.Block();
            await stats.DeleteAsync();
            this.Unblock();
            this.IsSavedWhilePlaying(stats);
            Assert.DoesNotContain("couldn't save", stats.Now.Message);
        }

        // Off is only in the file next to it, whatever the server said to the delete.
        [Theory]
        [InlineData(200)]
        [InlineData(503)]
        public async Task ANoThatIsOnlyMarkedIsSavedLater(int status)
        {
            var stats = this.Start();
            stats.Answer(true);
            this.handler.Status = status;
            _ = Directory.CreateDirectory(this.ChoiceFile + ".tmp");
            await stats.DeleteAsync();
            Directory.Delete(this.ChoiceFile + ".tmp");
            this.IsSavedWhilePlaying(stats);
            Assert.True(SpinWait.SpinUntil(() => !File.Exists(Path.Combine(this.folder, "usage_stats.off")), 5000));
        }

        private void IsSavedWhilePlaying(UsageStats stats)
            => Assert.True(SpinWait.SpinUntil(() => { Play(stats, 61); Thread.Sleep(5); return this.Choice.GetProperty("Answer").GetString() == "no"; }, 3000));

        // The data folder can be synced between two PCs: the other one has sent reports 2 to 8 meanwhile.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ANumberUsedOnAnotherPcIsntUsedAgain(bool untick)
        {
            var stats = this.Start();
            stats.Answer(true);
            File.WriteAllText(this.ChoiceFile, File.ReadAllText(this.ChoiceFile).Replace("\"LastReport\":0", "\"LastReport\":8"));

            if (untick)
            {
                stats.Answer(false);
                stats.Answer(true);
            }

            this.PlayUntilSent(stats);
            Assert.Equal(9, this.Numbers.First());
        }

        [Fact]
        public void AFolderThatCantBeWrittenIsLoggedOnce()
        {
            var file = Path.Combine(this.folder, "file");
            File.WriteAllText(file, string.Empty);
            var stats = this.Start(Path.Combine(file, "wisp"));
            for (var i = 0; i < 5; i++)
            {
                Play(stats, 61);
                Thread.Sleep(20);
            }

            Assert.Contains(".lock", Assert.Single(this.log).Line);
        }

        // Twenty players with the same clock and the same answer.
        [Theory]
        [InlineData(429, "{\"error\":\"dailyLimit\"}", 24 * 60, 60)]
        [InlineData(429, "{\"error\":\"idLimit\"}", 24 * 60, 60)]
        [InlineData(429, "", 1, 1)]
        [InlineData(503, "", 60, 30)]
        [InlineData(0, "", 60, 30)]
        public void PlayersDontComeBackTogether(int status, string body, int minutes, int spread)
        {
            this.handler.Status = status;
            this.handler.Text = body;
            var times = this.NextSends(answered: true);
            var from = status == 429 && body.Length > 0 ? this.now.Date.AddDays(1) : this.now.AddMinutes(minutes);
            Assert.All(times, t => Assert.InRange(t, from, from.AddHours(3)));
            Assert.InRange((times.Max() - times.Min()).TotalMinutes, spread / 2.0, 180);
            Assert.True(times.Distinct().Count() > 15);
        }

        // After a game update everybody starts to play at once, and an hour later everybody's hour is full.
        [Fact]
        public void FullHoursDontGoTogether()
        {
            var times = this.NextSends(answered: false);
            Assert.All(times, t => Assert.InRange(t, this.now, this.now.AddMinutes(15)));
            Assert.True(times.Max() - times.Min() > TimeSpan.FromMinutes(3));
        }

        private List<DateTime> NextSends(bool answered)
        {
            var times = new List<DateTime>();
            var start = this.now;
            for (var i = 0; i < 20; i++)
            {
                this.now = start;
                var at = Path.Combine(this.folder, "player" + i);
                var stats = this.Start(at);
                stats.Answer(true);

                // Seconds are lost here while the other thread writes, as this goes a lot faster than playing.
                var file = Path.Combine(at, "usage_counts.json");
                Assert.True(SpinWait.SpinUntil(() => { Play(stats, 100); return stats.WhatsSent().Contains("WAITING"); }, 5000));

                if (answered)
                {
                    this.now = start.AddMinutes(30);
                    int NotTaken() => this.log.Count(l => l.Line.Contains("a report wasn't taken"));
                    var before = NotTaken();
                    Assert.True(SpinWait.SpinUntil(() => { stats.Update(1); return NotTaken() > before; }, 20000));
                }

                stats.Stop();
                times.Add(JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("NextSendUtc").GetDateTime());
            }

            this.now = answered ? start.AddMinutes(30) : start;
            return times;
        }

        [Fact]
        public void ACrashLosesAFewMinutesAtMost()
        {
            var stats = this.Start();
            stats.Answer(true);
            Play(stats, 700);
            Assert.True(SpinWait.SpinUntil(() => File.Exists(this.CountsFile), 2000), "nothing saved");
            Thread.Sleep(50);
            Assert.InRange(JsonDocument.Parse(File.ReadAllText(this.CountsFile)).RootElement.GetProperty("Hour").GetProperty("Seconds").GetDouble(), 295, 700);
        }

        [Fact]
        public void NothingIsWrittenOnTheDrawingThread()
        {
            var stats = this.Start();
            stats.Answer(true);
            this.Block();

            // Until it does: on a slow machine the save from Answer can still be under way, and nothing else is saved meanwhile.
            Assert.True(SpinWait.SpinUntil(() => { Play(stats, 400); return this.log.Any(l => l.Line.Contains("couldn't write")); }, 20000));
            Assert.DoesNotContain(this.log, l => l.Line.Contains("couldn't write") && l.Thread == Environment.CurrentManagedThreadId);
            this.Unblock();
        }

        [Fact]
        public void WhileItsOffTheTextDoesntReadAsIfItSends()
        {
            Assert.DoesNotContain("Wisp sends", UsageText.About);
            var stats = this.Start();
            stats.Answer(false);
            Assert.Contains("Nothing is counted or sent", stats.Now.Message, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class Handler : HttpMessageHandler
        {
            public ConcurrentQueue<(string Path, string Body)> Bodies { get; } = new ConcurrentQueue<(string, string)>();

            // 0: no connection.
            public int Status { get; set; } = 200;

            public string Text { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var path = request.RequestUri.AbsolutePath;
                this.Bodies.Enqueue((path, await request.Content.ReadAsStringAsync()));
                return this.Status == 0
                    ? throw new HttpRequestException("no such host")
                    : new HttpResponseMessage((HttpStatusCode)this.Status) { Content = new StringContent(this.Text ?? (path == "/v1/delete" ? "{\"result\":\"deleted\"}" : "{\"result\":\"stored\"}")) };
            }
        }
    }
}
