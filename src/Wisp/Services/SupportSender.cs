// 0.30.0 (docs/DIAGNOSTICS-DESIGN.md): sends a report and reads the server's answer, which isn't trusted. No Blish in it, so the tests
// compile it, with a server of their own.
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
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
        TooMany,
        TooOld,
        Unavailable,
        NoAnswer,
        NoConnection,
        BadAnswer,
        Stopped,
        NotSaved,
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
        public const string Address = "https://wisp.evannadeau.ca/v1/diagnostics";

        // The answer is one short line.
        public const int MaxAnswerBytes = 1024;

        // For all of it: connecting, sending up to 300 KB and the answer.
        public static readonly TimeSpan Patience = TimeSpan.FromSeconds(45);

        private readonly HttpClient client;
        private readonly TimeSpan patience;

        // handler and patience: for the tests.
        public SupportSender(HttpMessageHandler handler = null, TimeSpan? patience = null)
        {
            // A report goes to this address and nowhere else, so no redirects.
            this.client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan };
            this.client.DefaultRequestHeaders.ExpectContinue = false;
            _ = this.client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Wisp");
            this.patience = patience ?? Patience;
        }

        // Not for the main thread: .NET Framework looks up the address before this gives the thread back. Doesn't throw.
        public async Task<ReportResult> SendAsync(byte[] body, CancellationToken stop)
        {
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                limit.CancelAfter(this.patience);

                try
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Post, Address) { Content = new ByteArrayContent(body) })
                    {
                        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };

                        using (var response = await this.client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false))

                        // .NET Framework doesn't stop reading an answer for a token; it does when the response goes.
                        using (limit.Token.Register(response.Dispose))
                        {
                            return await Read(response, limit.Token).ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception ex)
                {
                    var outcome = stop.IsCancellationRequested ? ReportOutcome.Stopped : limit.IsCancellationRequested ? ReportOutcome.NoAnswer : ReportOutcome.NoConnection;
                    return new ReportResult(outcome, detail: $"{ex.GetType().Name}: {(ex.InnerException ?? ex).Message}");
                }
            }
        }

        public void Dispose() => this.client.Dispose();

        private static async Task<ReportResult> Read(HttpResponseMessage response, CancellationToken token)
        {
            var status = (int)response.StatusCode;
            var detail = $"HTTP {status}";

            switch (status)
            {
                case 200:
                    var number = Number(await ReadBounded(response, token).ConfigureAwait(false));
                    return number is null ? new ReportResult(ReportOutcome.BadAnswer, detail: detail + " without a number") : new ReportResult(ReportOutcome.Sent, number.Value, detail);
                case 400: return new ReportResult(ReportOutcome.NotAccepted, detail: detail);
                case 413: return new ReportResult(ReportOutcome.TooLarge, detail: detail);
                case 429: return new ReportResult(ReportOutcome.TooMany, detail: detail);
                case 410: return new ReportResult(ReportOutcome.TooOld, detail: detail);
                default: return new ReportResult(status >= 500 ? ReportOutcome.Unavailable : ReportOutcome.BadAnswer, detail: detail);
            }
        }

        // Null when it's longer than an answer can be.
        private static async Task<byte[]> ReadBounded(HttpResponseMessage response, CancellationToken token)
        {
            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var read = new MemoryStream())
            {
                var buffer = new byte[MaxAnswerBytes + 1];

                while (true)
                {
                    var count = await stream.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                    if (count == 0)
                    {
                        return read.ToArray();
                    }

                    read.Write(buffer, 0, count);
                    if (read.Length > MaxAnswerBytes)
                    {
                        return null;
                    }
                }
            }
        }

        // {"number":123}: a whole number over 0, or null.
        public static long? Number(byte[] answer)
        {
            if (answer is null)
            {
                return null;
            }

            try
            {
                using (var document = JsonDocument.Parse(answer))
                {
                    return document.RootElement.ValueKind == JsonValueKind.Object
                        && document.RootElement.TryGetProperty("number", out var value)
                        && value.ValueKind == JsonValueKind.Number
                        && value.TryGetInt64(out var number)
                        && number > 0 ? number : (long?)null;
                }
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
