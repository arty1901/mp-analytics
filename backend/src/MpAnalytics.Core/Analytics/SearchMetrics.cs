using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Analytics;

public sealed record SearchQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku);

public sealed record SearchQueryFact(
    DateOnly Date,
    Marketplace Marketplace,
    string QueryText,
    Guid? ProductId,
    string? ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    int? Position,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue);

public sealed record SearchFacts(IReadOnlyList<SearchQueryFact> Rows);

public interface ISearchRepository
{
    Task<SearchFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}

public sealed record SearchTotals(
    int UniqueQueries,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue,
    decimal? CtrPercent,
    decimal? ClickToOrderPercent,
    decimal? OrderSharePercent,
    decimal? AveragePosition);

public sealed record SearchQueryRow(
    string QueryText,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue,
    decimal? CtrPercent,
    decimal? ClickToOrderPercent,
    decimal? AveragePosition);

public sealed record SearchDailyPoint(
    DateOnly Date,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue);

public sealed record SearchSkuRow(
    Guid? ProductId,
    Marketplace Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    SearchTotals Metrics);

public sealed record SearchMetricsResult(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    SearchTotals Current,
    SearchTotals Previous,
    IReadOnlyList<string> Categories,
    IReadOnlyList<SearchDailyPoint> Series,
    IReadOnlyList<SearchQueryRow> TopQueries,
    IReadOnlyList<SearchSkuRow> BySku);

public sealed class SearchMetricsService(
    ISearchRepository repository,
    IMetricsRepository metricsRepository)
{
    public const int MaxTopQueries = 20;

    public async Task<SearchMetricsResult> GetAsync(
        SearchQuery query,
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
        var metricsFacts = await metricsRepository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        return Calculate(
            facts,
            metricsFacts,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            query.Category,
            query.Sku);
    }

    internal static SearchMetricsResult Calculate(
        SearchFacts facts,
        MetricsFacts metricsFacts,
        DateOnly from,
        DateOnly to,
        DateOnly previousFrom,
        DateOnly previousTo,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(metricsFacts);
        var filtered = facts.Rows
            .Where(row => marketplace is null || row.Marketplace == marketplace)
            .Where(row => AnalyticsFilters.MatchesCategory(row.Category, category))
            .Where(row => AnalyticsFilters.MatchesSku(row.VendorCode, row.ProductExternalId, sku))
            .ToList();
        var currentRows = filtered.Where(row => InPeriod(row.Date, from, to)).ToList();
        var previousRows = filtered.Where(row => InPeriod(row.Date, previousFrom, previousTo)).ToList();
        var categories = AnalyticsFilters.Categories(
            facts.Rows
                .Where(row => marketplace is null || row.Marketplace == marketplace)
                .Where(row => InPeriod(row.Date, from, to))
                .Select(row => row.Category));
        var currentTotalOrders = CountOrders(
            metricsFacts,
            from,
            to,
            marketplace,
            category,
            sku);
        var previousTotalOrders = CountOrders(
            metricsFacts,
            previousFrom,
            previousTo,
            marketplace,
            category,
            sku);

        var series = AnalyticsPeriod.EnumerateDays(from, to)
            .Select(day =>
            {
                var dayRows = currentRows.Where(row => row.Date == day).ToList();
                return new SearchDailyPoint(
                    day,
                    dayRows.Sum(row => row.Impressions),
                    dayRows.Sum(row => row.Clicks),
                    dayRows.Sum(row => row.Orders),
                    MetricMath.Round(dayRows.Sum(row => row.Revenue)));
            })
            .ToList();

        var topQueries = currentRows
            .GroupBy(row => row.QueryText.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var rows = group.ToList();
                var totals = BuildAggregate(rows, currentTotalOrders);
                return new SearchQueryRow(
                    rows[0].QueryText.Trim(),
                    totals.Impressions,
                    totals.Clicks,
                    totals.Orders,
                    totals.Revenue,
                    totals.CtrPercent,
                    totals.ClickToOrderPercent,
                    totals.AveragePosition);
            })
            .OrderByDescending(row => row.Orders)
            .ThenByDescending(row => row.Revenue)
            .ThenByDescending(row => row.Clicks)
            .ThenBy(row => row.QueryText, StringComparer.OrdinalIgnoreCase)
            .Take(MaxTopQueries)
            .ToList();

        var bySku = currentRows
            .GroupBy(SkuKey)
            .Select(group =>
            {
                var rows = group.ToList();
                var first = rows[0];
                return new SearchSkuRow(
                    first.ProductId,
                    first.Marketplace,
                    first.VendorCode,
                    first.Title,
                    first.Category,
                    BuildAggregate(rows, currentTotalOrders));
            })
            .OrderByDescending(row => row.Metrics.Orders)
            .ThenByDescending(row => row.Metrics.Revenue)
            .ThenByDescending(row => row.Metrics.Impressions)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ToList();

        return new SearchMetricsResult(
            from,
            to,
            previousFrom,
            previousTo,
            marketplace,
            category,
            sku,
            BuildAggregate(currentRows, currentTotalOrders),
            BuildAggregate(previousRows, previousTotalOrders),
            categories,
            series,
            topQueries,
            bySku);
    }

    private static SearchTotals BuildAggregate(
        IReadOnlyList<SearchQueryFact> rows,
        int totalOrders)
    {
        var impressions = rows.Sum(row => row.Impressions);
        var clicks = rows.Sum(row => row.Clicks);
        var orders = rows.Sum(row => row.Orders);
        var revenue = MetricMath.Round(rows.Sum(row => row.Revenue));
        return new SearchTotals(
            rows.Select(row => row.QueryText.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(),
            impressions,
            clicks,
            orders,
            revenue,
            MetricMath.Percent(clicks, impressions),
            MetricMath.Percent(orders, clicks),
            MetricMath.Percent(orders, totalOrders),
            AveragePosition(rows));
    }

    private static decimal? AveragePosition(IReadOnlyList<SearchQueryFact> rows)
    {
        var positioned = rows.Where(row => row.Position is > 0).ToList();
        if (positioned.Count == 0)
        {
            return null;
        }

        var weighted = positioned.Sum(row => row.Position!.Value * (decimal)Math.Max(1, row.Impressions));
        var weight = positioned.Sum(row => (decimal)Math.Max(1, row.Impressions));
        return MetricMath.Round(weighted / weight);
    }

    private static int CountOrders(
        MetricsFacts facts,
        DateOnly from,
        DateOnly to,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        var products = facts.Products.ToDictionary(product => product.Id);
        var orderKeys = new HashSet<(Marketplace, string)>();
        foreach (var line in facts.OrderLines)
        {
            if (marketplace is not null && line.Marketplace != marketplace)
            {
                continue;
            }

            var day = MoscowTime.ToDate(line.OrderedAt);
            if (!InPeriod(day, from, to))
            {
                continue;
            }

            var product = products.GetValueOrDefault(line.ProductId);
            if (!AnalyticsFilters.MatchesCategory(product?.Category, category))
            {
                continue;
            }

            var vendorCode = line.VendorCode ?? product?.VendorCode;
            var externalId = product?.ExternalId ?? line.ProductId.ToString();
            if (!AnalyticsFilters.MatchesSku(vendorCode, externalId, sku))
            {
                continue;
            }

            orderKeys.Add((line.Marketplace, line.OrderNumber));
        }

        return orderKeys.Count;
    }

    private static string SkuKey(SearchQueryFact row)
        => row.ProductId is { } productId
            ? $"id:{productId}"
            : $"ext:{row.Marketplace}:{row.ProductExternalId ?? row.QueryText}";

    private static bool InPeriod(DateOnly day, DateOnly from, DateOnly to)
        => day >= from && day <= to;
}
