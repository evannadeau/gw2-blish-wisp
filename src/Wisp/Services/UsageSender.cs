// 0.31.0 (docs/USAGE-STATS.md): sends a usage report, or asks the server to delete them all, and reads the answer. The last check that the
// player said yes is here, right before the request. No Blish in it, so the tests compile it, with a server of their own.
using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public enum UsageOutcome
    {
        // The server has it, now or since an earlier try.
        Stored,
        Deleted,

        // It will never be accepted.
        Refused,

        // Not any more from this version.
        Gone,
        TooManyToday,
        TooFast,
        TryLater,
        NoConnection,
        Stopped,

        // Nothing left this PC: there's no yes for it.
        NotAllowed,
    }

    public sealed class UsageSender
    {
        public const string ReportPath = "/v1/stats";
        public const string DeletePath = "/v1/delete";

        private static readonly string[] Fields = typeof(UsageReport).GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToArray();

        private readonly WispServer server;
        private readonly Func<string, bool> maySend;
        private readonly Func<string, bool> mayDelete;

        // maySend, mayDelete: asked with the id, right before every request.
        public UsageSender(WispServer server, Func<string, bool> maySend, Func<string, bool> mayDelete)
        {
            this.server = server;
            this.maySend = maySend;
            this.mayDelete = mayDelete;
        }

        // Not for the main thread. Neither of these throws. Detail is for the log; it never has the id in it.
        public async Task<(UsageOutcome Outcome, string Detail)> SendAsync(UsageReport report, CancellationToken stop)
        {
            if (!UsageReport.IsId(report?.Id) || !this.maySend(report.Id))
            {
                return (UsageOutcome.NotAllowed, "no yes for it");
            }

            var answer = await this.server.PostAsync(ReportPath, Encoding.UTF8.GetBytes(report.ToJson()), WantsBody, stop).ConfigureAwait(false);

            return answer.Status == 200 && (answer.Says("result", "stored") || answer.Says("result", "duplicate")) ? (UsageOutcome.Stored, answer.Detail)
                : answer.Status == 410 ? (UsageOutcome.Gone, answer.Detail)
                : Other(answer);
        }

        public async Task<(UsageOutcome Outcome, string Detail)> DeleteAsync(string id, CancellationToken stop)
        {
            if (!UsageReport.IsId(id) || !this.mayDelete(id))
            {
                return (UsageOutcome.NotAllowed, "no id");
            }

            var answer = await this.server.PostAsync(DeletePath, Encoding.UTF8.GetBytes("{\"id\":\"" + id + "\"}"), WantsBody, stop).ConfigureAwait(false);
            return answer.Status == 200 && answer.Says("result", "deleted") ? (UsageOutcome.Deleted, answer.Detail) : Other(answer);
        }

        private static bool WantsBody(int status) => status == 200 || status == 400 || status == 429;

        private static (UsageOutcome, string) Other(ServerAnswer answer)
        {
            switch (answer.Failure)
            {
                case ServerFailure.Stopped: return (UsageOutcome.Stopped, answer.Detail);
                case ServerFailure.NoAnswer:
                case ServerFailure.NoConnection: return (UsageOutcome.NoConnection, answer.Detail);
            }

            switch (answer.Status)
            {
                case 400:
                    // Only a name Wisp knows is repeated.
                    var field = answer.Read("field", v => v.ValueKind == JsonValueKind.String ? Fields.FirstOrDefault(f => v.ValueEquals(f)) : null);
                    return (UsageOutcome.Refused, field is null ? answer.Detail : $"{answer.Detail}, {field}");
                case 413:
                case 415: return (UsageOutcome.Refused, answer.Detail);

                // The server's own limits say so. Any other 429 is the network in front of it, slowing down a burst.
                case 429:
                    return answer.Says("error", "idLimit") || answer.Says("error", "dailyLimit") ? (UsageOutcome.TooManyToday, answer.Detail + " for today") : (UsageOutcome.TooFast, answer.Detail);
                default: return (UsageOutcome.TryLater, answer.Detail);
            }
        }
    }
}
