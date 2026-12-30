namespace MpAnalytics.Core.Sync;

public interface ISyncRunRepository
{
    Task<SyncRun?> TryStartAsync(
        Guid accountId,
        SyncRunType type,
        SyncTrigger trigger,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<SyncRun?> TryStartSelectedAsync(
        Guid accountId,
        IReadOnlyList<string> blocks,
        SyncTrigger trigger,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<SyncRun?> GetAsync(Guid runId, CancellationToken cancellationToken);

    Task<SyncRun?> GetActiveAsync(Guid accountId, CancellationToken cancellationToken);

    Task<SyncRun?> GetLatestSuccessfulAsync(
        Guid accountId,
        SyncRunType? type,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SyncRun>> GetRecentAsync(
        Guid accountId,
        int limit,
        CancellationToken cancellationToken);

    Task<DateTimeOffset?> GetLastSuccessfulFinishedAtAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<DateTimeOffset?> GetLastSuccessfulFinishedAtAsync(
        Guid accountId,
        IReadOnlyCollection<string> blockKeys,
        CancellationToken cancellationToken);

    Task<int> FailAbandonedAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> CountFailedSinceAsync(
        MpAnalytics.Core.Accounts.Marketplace? marketplace,
        DateTimeOffset since,
        CancellationToken cancellationToken);

    Task SaveAsync(SyncRun run, CancellationToken cancellationToken);
}
