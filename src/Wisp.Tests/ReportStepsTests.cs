using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // A report is made, saved and sent, and one that goes wrong stops there.
    public class ReportStepsTests
    {
        private readonly List<string> done = new List<string>();

        private static SupportPackage Package(DiagnosticsRedactor redactor)
            => SupportPackage.Make(new DiagnosticsInfo { NowUtc = new DateTime(2026, 1, 2) }, redactor, "1.2.3", new SupportAnswers("Zara Moonfall fell"));

        private Task<ReportResult> Run(Func<SupportPackage> make, Action<string> save = null, CancellationToken stop = default)
            => ReportSteps.RunAsync(
                make,
                save ?? (file => this.done.Add("saved")),
                (body, token) =>
                {
                    this.done.Add("sent");
                    return Task.FromResult(new ReportResult(ReportOutcome.Sent, 5));
                },
                (ex, step) => this.done.Add("warned"),
                stop);

        [Fact]
        public async Task SavedThenSent()
        {
            Assert.Equal(5, (await this.Run(() => Package(new DiagnosticsRedactor(new[] { "Zara Moonfall" })))).Number);
            Assert.Equal(new[] { "saved", "sent" }, this.done);
        }

        // Replacing the names throws (here there's nothing to replace them with): nothing leaves with the names in it.
        [Fact]
        public async Task WhenReplacingFailsNothingIsSavedOrSentAndThePlayerReadsIt()
        {
            var form = new SupportForm((answers, stop) => this.Run(() => Package(null), null, stop));
            form.Write(new SupportAnswers("Zara Moonfall fell"), 0);
            await form.SubmitAsync();

            Assert.Equal(new[] { "warned" }, this.done);
            Assert.Equal("Your report wasn't sent: Wisp couldn't put it together. You can change the text and try again.", form.Now.Message);
            Assert.Equal("Zara Moonfall fell", form.Now.Answers.What);
            Assert.True(form.Now.CanSubmit);
        }

        [Fact]
        public async Task WhatCantBeSavedIsntSent()
        {
            var result = await this.Run(() => Package(new DiagnosticsRedactor(null)), file => throw new System.IO.IOException("full"));
            Assert.Equal(ReportOutcome.NotSaved, result.Outcome);
            Assert.Equal(new[] { "warned" }, this.done);
        }

        [Fact]
        public async Task StoppedBeforeItStarts()
        {
            var result = await this.Run(() => throw new InvalidOperationException(), null, new CancellationToken(true));
            Assert.Equal(ReportOutcome.Stopped, result.Outcome);
            Assert.Empty(this.done);
        }
    }
}
