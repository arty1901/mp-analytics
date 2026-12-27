using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Analytics;

public sealed record FunnelQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku);

public sealed record FunnelFact(
    DateOnly Date,
    Marketplace Marketplace,
    Guid? ProductId,
    string ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    int Views,
    int AddToCart,
    int Orders,
    int Buyouts);

public sealed record FunnelFacts(IReadOnlyList<FunnelFact> Rows);

public interface IFunnelRepository
{
    Task<FunnelFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}

public sealed record FunnelTotals(
    int Views,
    int AddToCart,
    int Orders,
    int Buyouts,
    decimal? ViewToCartPercent,
    decimal? CartToOrderPercent,
    decimal? OrderToBuyoutPercent,
    decimal? OverallConversionPercent);

public sealed record FunnelDailyPoint(
    DateOnly Date,
    int Views,
    int AddToCart,
    int Orders,
    int Buyouts);

public sealed record FunnelSkuRow(
    Guid? ProductId,
    Marketplace Marketplace,
    string ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    FunnelTotals Metrics);

public sealed record FunnelMetricsResult(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    FunnelTotals Current,
    FunnelTotals Previous,
    IReadOnlyList<string> Categories,
    IReadOnlyList<FunnelDailyPoint> Series,
    IReadOnlyList<FunnelSkuRow> BySku);

public sealed class FunnelMetricsService(IFunnelRepository repository)
{
    public async Task<FunnelMetricsResult> GetAsync(
        FunnelQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);
        var (previousFrom, previousTo) = AnalyticsPeriod.Previous(query.From, query.To);
        var facts = await repository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        return Calculate(
            facts,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            query.Category,
            query.Sku);
    }

    internal static FunnelMetricsResult Calculate(
        FunnelFacts facts,
        DateOnly from,
        DateOnly to,
        DateOnly previousFrom,
        DateOnly previousTo,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var filtered = facts.Rows
            .Where(row => marketplace is null || row.Marketplace == marketplace)
            .Where(row => AnalyticsFilters.MatchesCategory(row.Category, category))
            .Where(row => AnalyticsFilters.MatchesSku(row.VendorCode, row.ProductExternalId, sku))
            .ToList();
        var currentRows = filtered
            .Where(row => row.Date >= from && row.Date <= to)
            .ToList();
        var previousRows = filtered
            .Where(row => row.Date >= previousFrom && row.Date <= previousTo)
            .ToList();
        var categories = AnalyticsFilters.Categories(
            facts.Rows
                .Where(row => marketplace is null || row.Marketplace == marketplace)
                .Where(row => row.Date >= from && row.Date <= to)
                .Select(row => row.Category));

        var series = AnalyticsPeriod.EnumerateDays(from, to)
            .Select(day =>
            {
                var dayRows = currentRows.Where(row => row.Date == day).ToList();
                return new FunnelDailyPoint(
                    day,
                    dayRows.Sum(row => row.Views),
                    dayRows.Sum(row => row.AddToCart),
                    dayRows.Sum(row => row.Orders),
                    dayRows.Sum(row => row.Buyouts));
            })
            .ToList();

        var bySku = currentRows
            .GroupBy(SkuKey)
            .Select(group => BuildRow(group.ToList()))
            .OrderByDescending(row => row.Metrics.Views)
            .ThenByDescending(row => row.Metrics.Buyouts)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductExternalId, StringComparer.Ordinal)
            .ToList();

        return new FunnelMetricsResult(
            from,
            to,
            previousFrom,
            previousTo,
            marketplace,
            category,
            sku,
            BuildTotals(currentRows),
            BuildTotals(previousRows),
            categories,
            series,
            bySku);
    }

    private static string SkuKey(FunnelFact row)
        => row.ProductId is { } productId
            ? $"id:{productId}"
            : $"ext:{row.Marketplace}:{row.ProductExternalId}";

    private static FunnelSkuRow BuildRow(List<FunnelFact> rows)
    {
        var first = rows[0];
        return new FunnelSkuRow(
            first.ProductId,
            first.Marketplace,
            first.ProductExternalId,
            first.VendorCode,
            first.Title,
            first.Category,
            BuildTotals(rows));
    }

    private static FunnelTotals BuildTotals(List<FunnelFact> rows)
    {
        var views = rows.Sum(row => row.Views);
        var addToCart = rows.Sum(row => row.AddToCart);
        var orders = rows.Sum(row => row.Orders);
        var buyouts = rows.Sum(row => row.Buyouts);
        return new FunnelTotals(
            views,
            addToCart,
            orders,
            buyouts,
            MetricMath.Percent(addToCart, views),
            MetricMath.Percent(orders, addToCart),
            MetricMath.Percent(buyouts, orders),
            MetricMath.Percent(buyouts, views));
    }
}
