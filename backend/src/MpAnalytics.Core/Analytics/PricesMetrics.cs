using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Analytics;

public static class PriceStatuses
{
    public const string Cheaper = "cheaper";
    public const string Equal = "equal";
    public const string MoreExpensive = "more_expensive";
    public const string NoData = "no_data";
}

public sealed record PricesQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku);

public sealed record PriceSnapshotFact(
    DateTimeOffset CapturedAt,
    Marketplace Marketplace,
    Guid ProductId,
    string? ExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    decimal Price,
    decimal DiscountPercent,
    decimal FinalPrice);

public sealed record CompetitorPriceFact(
    DateOnly ObservedDate,
    Marketplace Marketplace,
    Guid? ProductId,
    string? ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    string CompetitorName,
    decimal OwnPrice,
    decimal CompetitorPrice);

public sealed record PricesFacts(
    IReadOnlyList<PriceSnapshotFact> Snapshots,
    IReadOnlyList<CompetitorPriceFact> CompetitorPrices);

public interface IPricesRepository
{
    Task<PricesFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}

public sealed record PriceDailyPoint(
    DateOnly Date,
    decimal? AverageOwnPrice,
    decimal? AverageCompetitorPrice,
    int ProductsCount);

public sealed record ProductPriceRow(
    Guid? ProductId,
    Marketplace Marketplace,
    string? VendorCode,
    string? ProductExternalId,
    string? Title,
    string? Category,
    decimal? OwnPrice,
    decimal? PriceBeforeDiscount,
    decimal? DiscountPercent,
    decimal? CompetitorMinPrice,
    decimal? CompetitorAveragePrice,
    decimal? CompetitorMaxPrice,
    string? CheapestCompetitorName,
    decimal? PriceIndexPercent,
    string Status,
    int CompetitorCount);

public sealed record PricesTotals(
    int ProductsCount,
    int ProductsWithCompetitorData,
    int ProductsWithOwnPrice,
    decimal? AverageOwnPrice,
    decimal? AverageDiscountPercent,
    decimal? AverageCompetitorPrice,
    decimal? AveragePriceIndexPercent,
    int CheaperCount,
    int EqualCount,
    int MoreExpensiveCount);

public sealed record PricesMetricsResult(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    PricesTotals Totals,
    bool CompetitorDataAvailable,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Competitors,
    IReadOnlyList<PriceDailyPoint> Series,
    IReadOnlyList<ProductPriceRow> Products);

public sealed class PricesMetricsService(IPricesRepository repository)
{
    public async Task<PricesMetricsResult> GetAsync(
        PricesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);
        var facts = await repository.GetFactsAsync(
            query.From,
            query.To,
            query.Marketplace,
            cancellationToken);
        return Calculate(
            facts,
            query.From,
            query.To,
            query.Marketplace,
            query.Category,
            query.Sku);
    }

    internal static PricesMetricsResult Calculate(
        PricesFacts facts,
        DateOnly from,
        DateOnly to,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var periodSnapshots = facts.Snapshots
            .Where(snapshot => marketplace is null || snapshot.Marketplace == marketplace)
            .Where(snapshot => InPeriod(MoscowTime.ToDate(snapshot.CapturedAt), from, to))
            .ToList();
        var periodCompetitors = facts.CompetitorPrices
            .Where(row => marketplace is null || row.Marketplace == marketplace)
            .Where(row => InPeriod(row.ObservedDate, from, to))
            .ToList();
        var filteredSnapshots = periodSnapshots
            .Where(snapshot => AnalyticsFilters.MatchesCategory(snapshot.Category, category))
            .Where(snapshot => AnalyticsFilters.MatchesSku(snapshot.VendorCode, snapshot.ExternalId, sku))
            .ToList();
        var filteredCompetitors = periodCompetitors
            .Where(row => AnalyticsFilters.MatchesCategory(row.Category, category))
            .Where(row => AnalyticsFilters.MatchesSku(row.VendorCode, row.ProductExternalId, sku))
            .ToList();

        var latestSnapshots = filteredSnapshots
            .GroupBy(snapshot => snapshot.ProductId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderByDescending(snapshot => snapshot.CapturedAt)
                    .First());
        var byVendor = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var snapshot in periodSnapshots)
        {
            if (!string.IsNullOrWhiteSpace(snapshot.VendorCode))
            {
                byVendor.TryAdd(
                    $"{snapshot.Marketplace}:{snapshot.VendorCode.Trim().ToUpperInvariant()}",
                    snapshot.ProductId);
            }
        }

        var accumulators = new Dictionary<string, PriceAccumulator>(StringComparer.Ordinal);
        foreach (var snapshot in latestSnapshots.Values)
        {
            var accumulator = GetAccumulator(
                accumulators,
                $"id:{snapshot.ProductId}",
                snapshot.ProductId,
                snapshot.Marketplace,
                snapshot.VendorCode,
                snapshot.ExternalId,
                snapshot.Title,
                snapshot.Category);
            accumulator.ApplySnapshot(snapshot);
        }

        foreach (var competitor in filteredCompetitors)
        {
            var key = ResolveKey(competitor, byVendor);
            var accumulator = GetAccumulator(
                accumulators,
                key,
                competitor.ProductId,
                competitor.Marketplace,
                competitor.VendorCode,
                competitor.ProductExternalId,
                competitor.Title,
                competitor.Category);
            accumulator.ApplyCompetitor(competitor);
        }

        var rows = accumulators.Values
            .Select(accumulator => accumulator.Build())
            .OrderBy(row => row.Status == PriceStatuses.NoData ? 1 : 0)
            .ThenByDescending(row => row.CompetitorCount)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductExternalId ?? string.Empty, StringComparer.Ordinal)
            .ToList();

        var series = AnalyticsPeriod.EnumerateDays(from, to)
            .Select(day =>
            {
                var dayCompetitors = filteredCompetitors
                    .Where(row => row.ObservedDate == day)
                    .ToList();
                if (dayCompetitors.Count > 0)
                {
                    return new PriceDailyPoint(
                        day,
                        MetricMath.Round(dayCompetitors.Average(row => row.OwnPrice)),
                        MetricMath.Round(dayCompetitors.Average(row => row.CompetitorPrice)),
                        dayCompetitors
                            .Select(row => ResolveKey(row, byVendor))
                            .Distinct(StringComparer.Ordinal)
                            .Count());
                }

                var daySnapshots = filteredSnapshots
                    .Where(snapshot => MoscowTime.ToDate(snapshot.CapturedAt) == day)
                    .GroupBy(snapshot => snapshot.ProductId)
                    .Select(group => group.OrderByDescending(snapshot => snapshot.CapturedAt).First())
                    .ToList();
                return new PriceDailyPoint(
                    day,
                    daySnapshots.Count > 0
                        ? MetricMath.Round(daySnapshots.Average(snapshot => snapshot.FinalPrice))
                        : null,
                    null,
                    daySnapshots.Count);
            })
            .ToList();

        var totals = BuildTotals(rows);
        return new PricesMetricsResult(
            from,
            to,
            marketplace,
            category,
            sku,
            totals,
            filteredCompetitors.Count > 0,
            AnalyticsFilters.Categories(periodSnapshots.Select(snapshot => snapshot.Category)
                .Concat(periodCompetitors.Select(row => row.Category))),
            periodCompetitors
                .Select(row => row.CompetitorName.Trim())
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            series,
            rows);
    }

    private static PricesTotals BuildTotals(List<ProductPriceRow> rows)
    {
        var withCompetitor = rows.Where(row => row.Status != PriceStatuses.NoData).ToList();
        var withOwnPrice = rows.Where(row => row.OwnPrice is not null).ToList();
        var withDiscount = rows.Where(row => row.DiscountPercent is not null).ToList();
        var withIndex = rows.Where(row => row.PriceIndexPercent is not null).ToList();
        return new PricesTotals(
            rows.Count,
            withCompetitor.Count,
            withOwnPrice.Count,
            withOwnPrice.Count > 0
                ? MetricMath.Round(withOwnPrice.Average(row => row.OwnPrice!.Value))
                : null,
            withDiscount.Count > 0
                ? MetricMath.Round(withDiscount.Average(row => row.DiscountPercent!.Value))
                : null,
            withCompetitor.Count > 0
                ? MetricMath.Round(withCompetitor.Average(row => row.CompetitorAveragePrice!.Value))
                : null,
            withIndex.Count > 0
                ? MetricMath.Round(withIndex.Average(row => row.PriceIndexPercent!.Value))
                : null,
            rows.Count(row => row.Status == PriceStatuses.Cheaper),
            rows.Count(row => row.Status == PriceStatuses.Equal),
            rows.Count(row => row.Status == PriceStatuses.MoreExpensive));
    }

    private static string ResolveKey(
        CompetitorPriceFact competitor,
        Dictionary<string, Guid> byVendor)
    {
        if (competitor.ProductId is { } productId)
        {
            return $"id:{productId}";
        }

        if (!string.IsNullOrWhiteSpace(competitor.VendorCode)
            && byVendor.TryGetValue(
                $"{competitor.Marketplace}:{competitor.VendorCode.Trim().ToUpperInvariant()}",
                out var matchedProductId))
        {
            return $"id:{matchedProductId}";
        }

        return $"ext:{competitor.Marketplace}:{competitor.ProductExternalId ?? competitor.VendorCode ?? competitor.CompetitorName}";
    }

    private static PriceAccumulator GetAccumulator(
        Dictionary<string, PriceAccumulator> accumulators,
        string key,
        Guid? productId,
        Marketplace marketplace,
        string? vendorCode,
        string? externalId,
        string? title,
        string? category)
    {
        if (!accumulators.TryGetValue(key, out var accumulator))
        {
            accumulator = new PriceAccumulator(productId, marketplace, vendorCode, externalId, title, category);
            accumulators[key] = accumulator;
        }
        else
        {
            accumulator.Enrich(productId, vendorCode, externalId, title, category);
        }

        return accumulator;
    }

    private static bool InPeriod(DateOnly day, DateOnly from, DateOnly to)
        => day >= from && day <= to;

    private sealed class PriceAccumulator(
        Guid? productId,
        Marketplace marketplace,
        string? vendorCode,
        string? externalId,
        string? title,
        string? category)
    {
        private readonly Dictionary<string, decimal> latestCompetitorPrices = new(StringComparer.OrdinalIgnoreCase);
        private DateOnly? latestCompetitorDate;

        public Guid? ProductId { get; private set; } = productId;

        public Marketplace Marketplace { get; } = marketplace;

        public string? VendorCode { get; private set; } = vendorCode;

        public string? ProductExternalId { get; private set; } = externalId;

        public string? Title { get; private set; } = title;

        public string? Category { get; private set; } = category;

        private decimal? OwnPrice { get; set; }

        private decimal? DiscountPercent { get; set; }

        private decimal? PriceBeforeDiscount { get; set; }

        private decimal? CompetitorOwnPrice { get; set; }

        public void Enrich(
            Guid? nextProductId,
            string? nextVendorCode,
            string? nextExternalId,
            string? nextTitle,
            string? nextCategory)
        {
            ProductId ??= nextProductId;
            VendorCode ??= nextVendorCode;
            ProductExternalId ??= nextExternalId;
            Title ??= nextTitle;
            Category ??= nextCategory;
        }

        public void ApplySnapshot(PriceSnapshotFact snapshot)
        {
            OwnPrice = snapshot.FinalPrice;
            PriceBeforeDiscount = snapshot.Price;
            DiscountPercent = snapshot.DiscountPercent;
        }

        public void ApplyCompetitor(CompetitorPriceFact competitor)
        {
            if (latestCompetitorDate is null || competitor.ObservedDate > latestCompetitorDate)
            {
                latestCompetitorDate = competitor.ObservedDate;
                latestCompetitorPrices.Clear();
            }

            if (competitor.ObservedDate == latestCompetitorDate)
            {
                latestCompetitorPrices[competitor.CompetitorName.Trim()] = competitor.CompetitorPrice;
                CompetitorOwnPrice = competitor.OwnPrice;
            }
        }

        public ProductPriceRow Build()
        {
            var ownPrice = OwnPrice ?? CompetitorOwnPrice;
            if (latestCompetitorPrices.Count == 0)
            {
                return new ProductPriceRow(
                    ProductId,
                    Marketplace,
                    VendorCode,
                    ProductExternalId,
                    Title,
                    Category,
                    ownPrice,
                    PriceBeforeDiscount,
                    DiscountPercent,
                    null,
                    null,
                    null,
                    null,
                    null,
                    PriceStatuses.NoData,
                    0);
            }

            var competitorMin = latestCompetitorPrices.Values.Min();
            var competitorMax = latestCompetitorPrices.Values.Max();
            var competitorAverage = latestCompetitorPrices.Values.Average();
            var cheapest = latestCompetitorPrices
                .OrderBy(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .First();
            decimal? priceIndex = ownPrice is > 0m && competitorAverage > 0m
                ? MetricMath.Round(ownPrice.Value / competitorAverage * 100m)
                : null;
            var status = ownPrice is null || competitorAverage <= 0m
                ? PriceStatuses.NoData
                : ownPrice.Value < competitorAverage
                    ? PriceStatuses.Cheaper
                    : ownPrice.Value > competitorAverage
                        ? PriceStatuses.MoreExpensive
                        : PriceStatuses.Equal;
            return new ProductPriceRow(
                ProductId,
                Marketplace,
                VendorCode,
                ProductExternalId,
                Title,
                Category,
                ownPrice,
                PriceBeforeDiscount,
                DiscountPercent,
                MetricMath.Round(competitorMin),
                MetricMath.Round((decimal)competitorAverage),
                MetricMath.Round(competitorMax),
                cheapest.Key,
                priceIndex,
                status,
                latestCompetitorPrices.Count);
        }
    }
}
