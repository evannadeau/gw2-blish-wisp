using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class SupportFormTests
    {
        private readonly List<SupportAnswers> sent = new List<SupportAnswers>();
        private TaskCompletionSource<ReportResult> answer = new TaskCompletionSource<ReportResult>();
        private CancellationToken stop;

        private SupportForm Form() => new SupportForm((answers, token) =>
        {
            this.sent.Add(answers);
            this.stop = token;
            return this.answer.Task;
        });

        private static readonly SupportAnswers Filled = new SupportAnswers("what", "doing", "contact");

        [Theory]
        [InlineData("", false)]
        [InlineData(" \n ", false)]
        [InlineData("x", true)]
        public async Task SubmitNeedsWhatHappened(string what, bool can)
        {
            var form = this.Form();
            Assert.False(form.Now.CanSubmit);
            Assert.True(form.Write(new SupportAnswers(what, "doing", "contact"), 0));
            Assert.Equal(can, form.Now.CanSubmit);

            if (!can)
            {
                await form.SubmitAsync();
                Assert.Empty(this.sent);
                Assert.Equal(string.Empty, form.Now.Message);
            }
        }

        [Fact]
        public async Task ASecondClickWhileSendingDoesNothing()
        {
            var form = this.Form();
            form.Write(Filled, 0);
            var sending = form.SubmitAsync();
            Assert.True(form.Now.Sending);
            Assert.False(form.Now.CanSubmit);
            Assert.Equal("Sending...", form.Now.Message);
            await form.SubmitAsync();
            Assert.False(form.Write(new SupportAnswers("other"), 0));
            Assert.Equal("what", form.Now.Answers.What);

            this.answer.SetResult(new ReportResult(ReportOutcome.Sent, 123));
            await sending;
            Assert.Single(this.sent);
        }

        [Fact]
        public async Task ManyClicksAtOnceSendOnce()
        {
            var form = this.Form();
            form.Write(Filled, 0);
            var clicks = Enumerable.Range(0, 20).Select(_ => Task.Run(() => form.SubmitAsync())).ToList();
            this.answer.SetResult(new ReportResult(ReportOutcome.Sent, 1));
            await Task.WhenAll(clicks);
            Assert.Single(this.sent);
        }

        [Fact]
        public async Task OnceSentTheFormIsEmptyAndTheNumberShows()
        {
            var form = this.Form();
            form.Write(Filled, 0);
            this.answer.SetResult(new ReportResult(ReportOutcome.Sent, 123));
            await form.SubmitAsync();

            var now = form.Now;
            Assert.Equal("Sent. Your report number is 123.", now.Message);
            Assert.Equal(string.Empty, now.Answers.What + now.Answers.Doing + now.Answers.Contact);
            Assert.False(now.CanSubmit);
            Assert.Equal(1, now.Cleared);

            // A box that hasn't been emptied yet doesn't bring the text back.
            Assert.False(form.Write(new SupportAnswers("what!"), 0));
            Assert.Equal(string.Empty, form.Now.Answers.What);
            Assert.True(form.Write(new SupportAnswers("next"), 1));
            Assert.True(form.Now.CanSubmit);
        }

        public static IEnumerable<object[]> Failures() => Enum.GetValues(typeof(ReportOutcome)).Cast<ReportOutcome>().Where(o => o != ReportOutcome.Sent && o != ReportOutcome.TooOld).Select(o => new object[] { o });

        [Theory]
        [MemberData(nameof(Failures))]
        public async Task WhenItFailsTheTextStaysAndASentenceSaysSo(ReportOutcome outcome)
        {
            var form = this.Form();
            form.Write(Filled, 0);
            this.answer.SetResult(new ReportResult(outcome));
            await form.SubmitAsync();

            var now = form.Now;
            Assert.Equal(("what", "doing", "contact"), (now.Answers.What, now.Answers.Doing, now.Answers.Contact));
            Assert.True(now.CanSubmit);
            Assert.StartsWith("Your report wasn't sent: ", now.Message);
            Assert.Contains("try again", now.Message);
            Assert.Equal(outcome != ReportOutcome.NotSaved && outcome != ReportOutcome.NotMade && outcome != ReportOutcome.Stopped, now.Message.Contains("saved on your PC.") || now.Message.Contains("saved on your PC,"));
            Assert.DoesNotContain('\u2014', now.Message);
            Assert.InRange(now.Message.Length, 30, 160);

            // And again, now with luck.
            this.answer = new TaskCompletionSource<ReportResult>();
            this.answer.SetResult(new ReportResult(ReportOutcome.Sent, 7));
            await form.SubmitAsync();
            Assert.Equal("Sent. Your report number is 7.", form.Now.Message);
            Assert.Equal(2, this.sent.Count);
        }

        [Fact]
        public async Task AVersionThatCantSendAnyMoreIsntOfferedToTryAgain()
        {
            var form = this.Form();
            form.Write(Filled, 0);
            this.answer.SetResult(new ReportResult(ReportOutcome.TooOld));
            await form.SubmitAsync();
            Assert.Equal("Your report wasn't sent: this version of Wisp can't send reports any more. It's saved on your PC. Update Wisp, then you can try again.", form.Now.Message);
            Assert.Equal("what", form.Now.Answers.What);
            Assert.False(form.Now.CanSubmit);
            await form.SubmitAsync();
            Assert.Single(this.sent);
        }

        [Fact]
        public void EachKindOfTooManySaysWhenToTryAgain()
        {
            Assert.Contains("after 00:00 UTC", SupportText.Result(new ReportResult(ReportOutcome.TooManyToday)));
            Assert.Contains("in a minute", SupportText.Result(new ReportResult(ReportOutcome.TooFast)));
        }

        [Fact]
        public async Task AnErrorIsAFailureToo()
        {
            var form = new SupportForm((a, t) => throw new InvalidOperationException());
            form.Write(Filled, 0);
            await form.SubmitAsync();
            Assert.False(form.Now.Sending);
            Assert.StartsWith("Your report wasn't sent", form.Now.Message);
        }

        [Fact]
        public async Task StoppingCancelsTheReportAndThereIsNoNextOne()
        {
            var form = this.Form();
            form.Write(Filled, 0);
            var sending = form.SubmitAsync();
            Assert.False(this.stop.IsCancellationRequested);
            form.Stop();
            Assert.True(this.stop.IsCancellationRequested);
            this.answer.SetCanceled();
            await sending;
            Assert.False(form.Now.Sending);
            Assert.False(form.Now.CanSubmit);
            await form.SubmitAsync();
            Assert.Single(this.sent);
        }

        [Fact]
        public void TextOverTheLimitIsCut()
        {
            var form = this.Form();
            Assert.False(form.Write(new SupportAnswers(new string('a', 2001), new string('b', 2000), new string('c', 101)), 0));
            var answers = form.Now.Answers;
            Assert.Equal((2000, 2000, 100), (answers.What.Length, answers.Doing.Length, answers.Contact.Length));
            Assert.True(form.Write(answers, 0));
            Assert.Equal("a", SupportText.Clip("a\U0001F525", 2));
        }

        // As the operator approved them.
        [Fact]
        public void TheWords()
        {
            Assert.Equal(
                new[] { "REPORT A PROBLEM", "What happened?", "What were you doing?", "How can I reach you?", "optional", "Sent with your report: Wisp's log, settings and versions.", "No character or account names are sent.", "Submit report" },
                new[] { SupportText.Heading, SupportText.WhatLabel, SupportText.DoingLabel, SupportText.ContactLabel, SupportText.ContactHint, SupportText.SentAlong, SupportText.NoNames, SupportText.Submit });
        }
    }
}
