// 0.31.0: one request to Wisp's server and what came back, for the problem reports (SupportSender) and the usage stats (UsageSender). It
// was part of SupportSender. No Blish in it, so the tests compile it, with a server of their own.
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public enum ServerFailure
    {
        None,
        NoAnswer,
        NoConnection,
        Stopped,
    }

    // The answer isn't trusted: at most MaxAnswerBytes are read, and only what's asked for by name is taken from it.
    public sealed class ServerAnswer
    {
        private readonly byte[] body;

        public ServerAnswer(int status, byte[] body)
        {
            this.Status = status;
            this.body = body;
            this.Detail = $"HTTP {status}";
        }

        public ServerAnswer(ServerFailure failure, string detail)
        {
            this.Failure = failure;
            this.Detail = detail;
        }

        // None when there is a status.
        public ServerFailure Failure { get; }

        public int Status { get; }

        // For the log: the status, or what went wrong.
        public string Detail { get; }

        // The default when the answer isn't an object with that in it.
        public T Read<T>(string name, Func<JsonElement, T> take)
        {
            if (this.body is null)
            {
                return default;
            }

            try
            {
                using (var document = JsonDocument.Parse(this.body))
                {
                    return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(name, out var value) ? take(value) : default;
                }
            }
            catch (JsonException)
            {
                return default;
            }
        }

        public bool Says(string name, string text)
            => this.Read(name, value => value.ValueKind == JsonValueKind.String && value.ValueEquals(text));
    }

    public sealed class WispServer : IDisposable
    {
        public const string Address = "https://wisp.evannadeau.ca";

        // The answer is one short line.
        public const int MaxAnswerBytes = 1024;

        // For all of it: connecting, sending up to 300 KB and the answer, which the server can take a while for.
        public static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

        private readonly HttpClient client;
        private readonly TimeSpan patience;

        // handler and patience: for the tests.
        public WispServer(HttpMessageHandler handler = null, TimeSpan? patience = null)
        {
            // It goes to this address and nowhere else, so no redirects.
            this.client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan };
            this.client.DefaultRequestHeaders.ExpectContinue = false;
            _ = this.client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Wisp");
            this.patience = patience ?? Patience;
        }

        // Not for the main thread: .NET Framework looks up the address before this gives the thread back. Doesn't throw.
        // wantsBody: for which statuses the answer's text matters.
        public async Task<ServerAnswer> PostAsync(string path, byte[] body, Func<int, bool> wantsBody, CancellationToken stop)
        {
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                limit.CancelAfter(this.patience);

                try
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Post, Address + path) { Content = new ByteArrayContent(body) })
                    {
                        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

                        using (var response = await this.client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false))

                        // .NET Framework doesn't stop reading an answer for a token; it does when the response goes.
                        using (limit.Token.Register(response.Dispose))
                        {
                            var status = (int)response.StatusCode;
                            return new ServerAnswer(status, wantsBody(status) ? await ReadBounded(response, limit.Token).ConfigureAwait(false) : null);
                        }
                    }
                }
                catch (Exception ex)
                {
                    var failure = stop.IsCancellationRequested ? ServerFailure.Stopped : limit.IsCancellationRequested ? ServerFailure.NoAnswer : ServerFailure.NoConnection;
                    return new ServerAnswer(failure, $"{ex.GetType().Name}: {(ex.InnerException ?? ex).Message}");
                }
            }
        }

        public void Dispose() => this.client.Dispose();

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
    }
}
