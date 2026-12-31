// 0.30.0 (docs/DIAGNOSTICS-DESIGN.md): sends a report and reads the server's answer, which isn't trusted. No Blish in it, so the tests
// compile it, with a server of their own.
using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public enum ReportOutcome
    {
        Sent,
        NotAccepted,
        TooLarge,
        TooManyToday,
        TooFast,
        TooOld,
        Unavailable,
        NoAnswer,
        NoConnection,
        BadAnswer,
        Stopped,
        NotSaved,
        NotMade,
    }

    public sealed class ReportResult
    {
        public ReportResult(ReportOutcome outcome, long number = 0, string detail = null)
        {
            this.Outcome = outcome;
            this.Number = number;
            this.Detail = detail;
        }

        public ReportOutcome Outcome { get; }

        // Only when it was sent.
        public long Number { get; }

        // For the log: the status, or what went wrong.
        public string Detail { get; }
    }

    public sealed class SupportSender : IDisposable
    {
        public const string Path = "/v1/diagnostics";
        public const string Address = WispServer.Address + Path;
        public const int MaxAnswerBytes = WispServer.MaxAnswerBytes;

        private readonly WispServer server;

        // handler and patience: for the tests.
        public SupportSender(HttpMessageHandler handler = null, TimeSpan? patience = null) => this.server = new WispServer(handler, patience);

        // Not for the main thread (WispServer.PostAsync). Doesn't throw.
        public async Task<ReportResult> SendAsync(byte[] body, CancellationToken stop)
        {
            var answer = await this.server.PostAsync(Path, body, status => status == 200 || status == 429, stop).ConfigureAwait(false);

            switch (answer.Failure)
            {
                case ServerFailure.Stopped: return new ReportResult(ReportOutcome.Stopped, detail: answer.Detail);
                case ServerFailure.NoAnswer: return new ReportResult(ReportOutcome.NoAnswer, detail: answer.Detail);
                case ServerFailure.NoConnection: return new ReportResult(ReportOutcome.NoConnection, detail: answer.Detail);
            }

            switch (answer.Status)
            {
                case 200:
                    // {"number":123}: a whole number over 0.
                    var number = answer.Read("number", value => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) && n > 0 ? n : (long?)null);
                    return number is null ? new ReportResult(ReportOutcome.BadAnswer, detail: answer.Detail + " without a number") : new ReportResult(ReportOutcome.Sent, number.Value, answer.Detail);
                case 400:
                case 415: return new ReportResult(ReportOutcome.NotAccepted, detail: answer.Detail);
                case 413: return new ReportResult(ReportOutcome.TooLarge, detail: answer.Detail);

                // The server's own limit for a day says so. Any other 429 is the network in front of it, slowing down a burst.
                case 429:
                    return answer.Says("error", "dailyLimit")
                        ? new ReportResult(ReportOutcome.TooManyToday, detail: answer.Detail + " for today")
                        : new ReportResult(ReportOutcome.TooFast, detail: answer.Detail);
                case 410: return new ReportResult(ReportOutcome.TooOld, detail: answer.Detail);
                default: return new ReportResult(answer.Status >= 500 ? ReportOutcome.Unavailable : ReportOutcome.BadAnswer, detail: answer.Detail);
            }
        }

        public void Dispose() => this.server.Dispose();
    }
}
