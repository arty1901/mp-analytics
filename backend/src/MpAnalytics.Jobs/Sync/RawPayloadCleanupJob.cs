using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Sync;
using Quartz;

namespace MpAnalytics.Jobs.Sync;

[DisallowConcurrentExecution]
public sealed partial class RawPayloadCleanupJob(
    IServiceScopeFactory scopeFactory,
    IOptions<SyncOptions> syncOptions,
    TimeProvider timeProvider,
    ILogger<RawPayloadCleanupJob> logger) : IJob
{
    private const int SnapshotBatchSize = 5000;

    public async Task Execute(IJobExecutionContext context)
    {
        var now = timeProvider.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRawPayloadRepository>();
        var deleted = await repository.DeleteExpiredAsync(
            now,
            context.CancellationToken);
        LogCleanupCompleted(logger, deleted);

        var snapshots = scope.ServiceProvider.GetRequiredService<ISnapshotCleanupRepository>();
        var snapshotCleanup = await snapshots.DeleteOlderThanAsync(
            now.AddDays(-syncOptions.Value.SnapshotRetentionDays),
            SnapshotBatchSize,
            context.CancellationToken);
        LogSnapshotsCleanupCompleted(
            logger,
            snapshotCleanup.PriceSnapshots,
            snapshotCleanup.StockSnapshots);
    }

    [LoggerMessage(EventId = 2044, Level = LogLevel.Information,
        Message = "Deleted {Count} expired raw payloads")]
    private static partial void LogCleanupCompleted(ILogger logger, int count);

    [LoggerMessage(EventId = 2046, Level = LogLevel.Information,
        Message = "Deleted old snapshots: prices={Prices}, stocks={Stocks}")]
    private static partial void LogSnapshotsCleanupCompleted(
        ILogger logger,
        int prices,
        int stocks);
}
