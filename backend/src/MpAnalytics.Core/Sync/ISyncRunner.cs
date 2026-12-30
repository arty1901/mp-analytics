using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Sync;

public interface ISyncRunner
{
    Marketplace Marketplace { get; }

    Task<SyncStartResult> StartAsync(
        SyncRunType type,
        SyncTrigger trigger,
        CancellationToken cancellationToken);

    Task<SyncStartResult> StartAsync(
        IReadOnlyList<string> blocks,
        SyncTrigger trigger,
        CancellationToken cancellationToken);

    Task ExecuteAsync(Guid runId, CancellationToken cancellationToken);

    Task<SyncStartResult> RunNowAsync(
        SyncRunType type,
        SyncTrigger trigger,
        CancellationToken cancellationToken);

    Task<SyncStartResult> RunNowAsync(
        IReadOnlyList<string> blocks,
        SyncTrigger trigger,
        CancellationToken cancellationToken);
}
