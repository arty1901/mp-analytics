using MpAnalytics.Core.Storage;

namespace MpAnalytics.Core.Reports;

public sealed class ReportCleanupService(
    IReportJobRepository repository,
    IFileStorage storage,
    TimeProvider timeProvider)
{
    public async Task<ReportCleanupResult> CleanupAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var expiredJobs = await repository.FindExpiredAsync(now, cancellationToken);
        var expired = 0;
        var failed = 0;
        foreach (var job in expiredJobs)
        {
            try
            {
                if (job.ObjectKey is not null)
                {
                    await storage.DeleteAsync(job.ObjectKey, cancellationToken);
                }

                job.Expire();
                expired++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
            }
        }

        if (expired > 0)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return new ReportCleanupResult(expired, failed);
    }
}
