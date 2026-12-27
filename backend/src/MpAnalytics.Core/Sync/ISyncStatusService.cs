using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Sync;

public interface ISyncStatusService
{
    Task<SyncStatus> GetAsync(Marketplace marketplace, CancellationToken cancellationToken);
}
