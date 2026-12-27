namespace MpAnalytics.Core.Sync;

public interface ISyncStatusService
{
    Task<SyncStatus> GetAsync(CancellationToken cancellationToken);
}
