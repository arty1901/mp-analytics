using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class SnapshotCleanupRepository(AppDbContext dbContext) : ISnapshotCleanupRepository
{
    public async Task<SnapshotCleanupResult> DeleteOlderThanAsync(
        DateTimeOffset cutoff,
        int batchSize,
        CancellationToken cancellationToken)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize), batchSize, "Batch size must be positive.");
        }

        var pricesDeleted = 0;
        while (true)
        {
            var deleted = await dbContext.PriceSnapshots
                .Where(snapshot => snapshot.CapturedAt < cutoff)
                .OrderBy(snapshot => snapshot.CapturedAt)
                .Take(batchSize)
                .ExecuteDeleteAsync(cancellationToken);
            pricesDeleted += deleted;
            if (deleted < batchSize)
            {
                break;
            }
        }

        var stocksDeleted = 0;
        while (true)
        {
            var deleted = await dbContext.StockSnapshots
                .Where(snapshot => snapshot.CapturedAt < cutoff)
                .OrderBy(snapshot => snapshot.CapturedAt)
                .Take(batchSize)
                .ExecuteDeleteAsync(cancellationToken);
            stocksDeleted += deleted;
            if (deleted < batchSize)
            {
                break;
            }
        }

        return new SnapshotCleanupResult(pricesDeleted, stocksDeleted);
    }
}
