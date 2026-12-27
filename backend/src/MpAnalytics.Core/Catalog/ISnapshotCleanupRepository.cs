namespace MpAnalytics.Core.Catalog;

public sealed record SnapshotCleanupResult(int PriceSnapshots, int StockSnapshots);

public interface ISnapshotCleanupRepository
{
    Task<SnapshotCleanupResult> DeleteOlderThanAsync(
        DateTimeOffset cutoff,
        int batchSize,
        CancellationToken cancellationToken);
}
