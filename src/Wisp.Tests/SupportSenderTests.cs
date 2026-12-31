using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // Nothing here goes to the real address: the handlers answer themselves, or send it to this computer.
    public class SupportSenderTests
    {
        private static readonly byte[] Body = Encoding.UTF8.GetBytes("{\"what\":\"Zoë\"}");

        private static async Task<ReportResult> Send(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer, TimeSpan? patience = null, CancellationToken stop = default)
        {
            using (var sender = new SupportSender(new Handler(answer), patience))
            {
                return await sender.SendAsync(Body, stop);
            }
        }

        private static Task<ReportResult> Answered(int status, string body = "")
            => Send((r, t) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) }));

        [Fact]
        public async Task PostsTheReportAsJson()
        {
            var result = await Send(async (request, token) =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("https://wisp.evannadeau.ca/v1/diagnostics", request.RequestUri.AbsoluteUri);
                Assert.Equal("application/json", request.Content.Headers.ContentType.ToString());
                Assert.Equal(Body, await request.Content.ReadAsByteArrayAsync());
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"number\":123}") };
            });
            Assert.Equal(ReportOutcome.Sent, result.Outcome);
            Assert.Equal(123, result.Number);
        }

        [Theory]
        [InlineData(400, ReportOutcome.NotAccepted)]
        [InlineData(413, ReportOutcome.TooLarge)]
        [InlineData(415, ReportOutcome.NotAccepted)]
        [InlineData(429, ReportOutcome.TooFast)]
        [InlineData(410, ReportOutcome.TooOld)]
        [InlineData(503, ReportOutcome.Unavailable)]
        [InlineData(500, ReportOutcome.Unavailable)]
        [InlineData(522, ReportOutcome.Unavailable)]
        [InlineData(404, ReportOutcome.BadAnswer)]
        [InlineData(302, ReportOutcome.BadAnswer)]
        [InlineData(204, ReportOutcome.BadAnswer)]
        public async Task EveryOtherAnswerIsNotSent(int status, ReportOutcome expected)
        {
            var result = await Answered(status, "{\"number\":123}");
            Assert.Equal(expected, result.Outcome);
            Assert.Equal(0, result.Number);
        }

        [Theory]
        [InlineData("{\"error\":\"dailyLimit\"}", ReportOutcome.TooManyToday)]
        [InlineData("{\"error\":\"other\"}", ReportOutcome.TooFast)]
        [InlineData("{\"error\":1}", ReportOutcome.TooFast)]
        [InlineData("\"dailyLimit\"", ReportOutcome.TooFast)]
        [InlineData("error code: 1015", ReportOutcome.TooFast)]
        [InlineData("", ReportOutcome.TooFast)]
        public async Task TheLimitForTheDayIsToldApartFromABurst(string answer, ReportOutcome expected) => Assert.Equal(expected, (await Answered(429, answer)).Outcome);

        [Theory]
        [InlineData("")]
        [InlineData("<html>Log in to this network</html>")]
        [InlineData("123")]
        [InlineData("[123]")]
        [InlineData("{}")]
        [InlineData("{\"number\":\"123\"}")]
        [InlineData("{\"number\":1.5}")]
        [InlineData("{\"number\":0}")]
        [InlineData("{\"number\":-1}")]
        [InlineData("{\"number\":99999999999999999999999}")]
        [InlineData("{\"number\":{\"number\":1}}")]
        [InlineData("{\"number\":null}")]
        public async Task OnlyAWholeNumberIsTaken(string answer) => Assert.Equal(ReportOutcome.BadAnswer, (await Answered(200, answer)).Outcome);

        [Fact]
        public async Task ALongAnswerIsntReadToItsEnd()
        {
            var endless = new Endless();
            var result = await Send((r, t) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(endless) }));
            Assert.Equal(ReportOutcome.BadAnswer, result.Outcome);
            Assert.InRange(endless.Given, 1, 10 * SupportSender.MaxAnswerBytes);
        }

        [Fact]
        public async Task NoConnectionAndNoAnswerAreToldApart()
        {
            var result = await Send((r, t) => throw new HttpRequestException("An error occurred.", new IOException("no such host")));
            Assert.Equal(ReportOutcome.NoConnection, result.Outcome);
            Assert.Equal("HttpRequestException: no such host", result.Detail);

            result = await Send(Never, TimeSpan.FromMilliseconds(50));
            Assert.Equal(ReportOutcome.NoAnswer, result.Outcome);
        }

        [Fact]
        public async Task StoppingEndsIt()
        {
            using (var stop = new CancellationTokenSource())
            {
                var sending = Send(Never, TimeSpan.FromMinutes(1), stop.Token);
                Assert.False(sending.IsCompleted);
                stop.Cancel();
                Assert.Equal(ReportOutcome.Stopped, (await sending).Outcome);
            }
        }

        [Fact]
        public async Task DisposingMidSendDoesntThrow()
        {
            var sender = new SupportSender(new Handler(Never), TimeSpan.FromMinutes(1));
            var sending = sender.SendAsync(Body, CancellationToken.None);
            sender.Dispose();
            Assert.NotEqual(ReportOutcome.Sent, (await sending).Outcome);
            Assert.NotEqual(ReportOutcome.Sent, (await sender.SendAsync(Body, CancellationToken.None)).Outcome);
        }

        // Over a real connection: the server says 200 and then nothing more.
        [Fact]
        public async Task AnAnswerThatStopsHalfwayTimesOut()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var serving = Task.Run(async () =>
                {
                    var client = await listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    _ = await stream.ReadAsync(new byte[4096], 0, 4096);
                    var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 14\r\n\r\n{\"numb");
                    await stream.WriteAsync(head, 0, head.Length);
                    return client;
                });

                using (var sender = new SupportSender(new ToThisComputer(port), TimeSpan.FromMilliseconds(500)))
                {
                    var sending = sender.SendAsync(Body, CancellationToken.None);
                    Assert.Same(sending, await Task.WhenAny(sending, Task.Delay(TimeSpan.FromSeconds(20))));
                    Assert.Equal(ReportOutcome.NoAnswer, (await sending).Outcome);
                }

                (await serving).Dispose();
            }
            finally
            {
                listener.Stop();
            }
        }

        private static async Task<HttpResponseMessage> Never(HttpRequestMessage request, CancellationToken token)
        {
            await Task.Delay(Timeout.Infinite, token);
            return null;
        }

        private sealed class Handler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer;

            public Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) => this.answer = answer;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => this.answer(request, cancellationToken);
        }

        private sealed class ToThisComputer : DelegatingHandler
        {
            private readonly int port;

            public ToThisComputer(int port)
                : base(new HttpClientHandler { UseProxy = false }) => this.port = port;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                request.RequestUri = new Uri($"http://127.0.0.1:{this.port}/");
                return base.SendAsync(request, cancellationToken);
            }
        }

        private sealed class Endless : Stream
        {
            public int Given { get; private set; }

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position { get => 0; set => throw new NotSupportedException(); }

            public override int Read(byte[] buffer, int offset, int count)
            {
                this.Given += count;
                return count;
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
