using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence;

internal static class StockSnapshotQueries
{
    private const string LatestSql = """
        SELECT DISTINCT ON (s.product_id, s.warehouse_name) s.*
        FROM stocks_snapshot s
        JOIN products p ON p.id = s.product_id
        WHERE s.captured_at < {1}
          AND ({0}::text IS NULL OR p.marketplace = {0})
        ORDER BY s.product_id, s.warehouse_name, s.captured_at DESC
        """;

    private const string DailyLatestSql = """
        SELECT DISTINCT ON (
            s.product_id,
            s.warehouse_name,
            (s.captured_at AT TIME ZONE 'Europe/Moscow')::date)
            s.*
        FROM stocks_snapshot s
        JOIN products p ON p.id = s.product_id
        WHERE s.captured_at >= {1}
          AND s.captured_at < {2}
          AND ({0}::text IS NULL OR p.marketplace = {0})
        ORDER BY
            s.product_id,
            s.warehouse_name,
            (s.captured_at AT TIME ZONE 'Europe/Moscow')::date,
            s.captured_at DESC
        """;

    public static async Task<List<StockSnapshot>> GetLatestAsync(
        AppDbContext dbContext,
        DateTimeOffset beforeUtc,
        string? marketplaceDb,
        CancellationToken cancellationToken)
        => await dbContext.StockSnapshots
            .FromSqlRaw(LatestSql, marketplaceDb, beforeUtc)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

    public static async Task<List<StockSnapshot>> GetDailyLatestAsync(
        AppDbContext dbContext,
        DateTimeOffset startUtc,
        DateTimeOffset endUtcExclusive,
        string? marketplaceDb,
        CancellationToken cancellationToken)
        => await dbContext.StockSnapshots
            .FromSqlRaw(DailyLatestSql, marketplaceDb, startUtc, endUtcExclusive)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
}
