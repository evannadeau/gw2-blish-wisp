// 0.30.0 (docs/DIAGNOSTICS-DESIGN.md): the state of the problem report form. It lives as long as the module, since the window, another
// tab or a resize takes the controls away while a report is being sent. Pure, so the tests compile it.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public sealed class SupportForm
    {
        // Submit runs on the main thread, what comes after the sending on any thread.
        private readonly object sync = new object();
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private readonly Func<SupportAnswers, CancellationToken, Task<ReportResult>> send;
        private SupportAnswers answers = new SupportAnswers();
        private bool sending;

        // The server said this version can't send any more. Blish has to start again for a new one.
        private bool closed;
        private int cleared;
        private string message = string.Empty;

        // send: saves the report and sends it. Called on the thread that submits.
        public SupportForm(Func<SupportAnswers, CancellationToken, Task<ReportResult>> send) => this.send = send;

        // All of it at one moment.
        public State Now
        {
            get
            {
                lock (this.sync)
                {
                    return new State(this.answers, this.sending, this.CanSubmit, this.cleared, this.message);
                }
            }
        }

        private bool CanSubmit => !this.sending && !this.closed && !this.stop.IsCancellationRequested && !string.IsNullOrWhiteSpace(this.answers.What);

        // What's in the boxes now. seenCleared: State.Cleared of when the boxes were last filled, so text that was just sent doesn't come
        // back from a box that still has it. False when it isn't taken; the boxes then have to be filled from Now.
        public bool Write(SupportAnswers written, int seenCleared)
        {
            lock (this.sync)
            {
                if (this.sending || seenCleared != this.cleared)
                {
                    return false;
                }

                this.answers = new SupportAnswers(
                    SupportText.Clip(written.What, SupportText.MaxAnswer),
                    SupportText.Clip(written.Doing, SupportText.MaxAnswer),
                    SupportText.Clip(written.Contact, SupportText.MaxContact));

                return this.answers.What == written.What && this.answers.Doing == written.Doing && this.answers.Contact == written.Contact;
            }
        }

        // Does nothing while a report is being sent or there's nothing to send. Doesn't throw.
        public async Task SubmitAsync()
        {
            SupportAnswers toSend;
            lock (this.sync)
            {
                if (!this.CanSubmit)
                {
                    return;
                }

                this.sending = true;
                this.message = SupportText.Sending;
                toSend = this.answers;
            }

            ReportResult result;
            try
            {
                result = await this.send(toSend, this.stop.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                result = new ReportResult(this.stop.IsCancellationRequested ? ReportOutcome.Stopped : ReportOutcome.NotSaved);
            }

            lock (this.sync)
            {
                this.sending = false;
                this.message = SupportText.Result(result);
                this.closed = result.Outcome == ReportOutcome.TooOld;

                if (result.Outcome == ReportOutcome.Sent)
                {
                    this.answers = new SupportAnswers();
                    this.cleared++;
                }
            }
        }

        // The module unloads: a report on its way is given up, and there's no next one.
        public void Stop() => this.stop.Cancel();

        public sealed class State
        {
            public State(SupportAnswers answers, bool sending, bool canSubmit, int cleared, string message)
            {
                this.Answers = answers;
                this.Sending = sending;
                this.CanSubmit = canSubmit;
                this.Cleared = cleared;
                this.Message = message;
            }

            public SupportAnswers Answers { get; }

            public bool Sending { get; }

            public bool CanSubmit { get; }

            // Goes up each time the form empties itself.
            public int Cleared { get; }

            public string Message { get; }
        }
    }
}
