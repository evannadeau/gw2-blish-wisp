// 0.30.1 (docs/DIAGNOSTICS-DESIGN.md): makes a report, saves it and sends it. If one goes wrong, the next doesn't happen: what couldn't be
// put together, with the names replaced, is never saved or sent. Pure, so the tests compile it.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public static class ReportSteps
    {
        // All on a pool thread. warn gets what went wrong, for the log.
        public static async Task<ReportResult> RunAsync(Func<SupportPackage> make, Action<string> save, Func<byte[], CancellationToken, Task<ReportResult>> send, Action<Exception, string> warn, CancellationToken stop)
        {
            var failed = ReportOutcome.NotMade;
            SupportPackage package;

            try
            {
                package = await Task.Run(
                    () =>
                    {
                        var made = make();
                        failed = ReportOutcome.NotSaved;
                        save(made.File);
                        return made;
                    },
                    stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return new ReportResult(ReportOutcome.Stopped);
            }
            catch (Exception ex)
            {
                warn(ex, failed == ReportOutcome.NotMade ? "couldn't put it together" : "couldn't save the diagnostics file");
                return new ReportResult(failed);
            }

            return await Task.Run(() => send(package.Body, stop)).ConfigureAwait(false);
        }
    }
}
