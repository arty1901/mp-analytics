using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public sealed record VarianceQuery(DateOnly From, DateOnly To, Marketplace? Marketplace);

public sealed record VariancePnlDelta(
    decimal GmvOrderedDelta,
    decimal GmvBoughtDelta,
    decimal GrossProfitDelta,
    decimal? GrossMarginDeltaPp,
    int OrdersDelta,
    int UnitsBoughtDelta);

public sealed record VarianceContributor(
    Guid? ProductId,
    string Key,
    string Label,
    Marketplace? Marketplace,
    string? Category,
    decimal GmvBoughtCurrent,
    decimal GmvBoughtPrevious,
    decimal GmvBoughtDelta,
    decimal GrossProfitCurrent,
    decimal GrossProfitPrevious,
    decimal GrossProfitDelta);

public sealed record VarianceAnalysisResult(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    Marketplace? Marketplace,
    PnlMetrics Current,
    PnlMetrics Previous,
    VariancePnlDelta Delta,
    IReadOnlyList<VarianceContributor> ByMarketplace,
    IReadOnlyList<VarianceContributor> ByCategory,
    IReadOnlyList<VarianceContributor> BySku);

public sealed class VarianceAnalysisService(IMetricsRepository repository)
{
    public async Task<VarianceAnalysisResult> GetAsync(
        VarianceQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.From > query.To)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query,
                "Period start must not be after period end.");
        }

        var days = query.To.DayNumber - query.From.DayNumber + 1;
        if (days > MetricsLimits.MaxPeriodDays)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query,
                $"Period must not exceed {MetricsLimits.MaxPeriodDays} days.");
        }

        var previousTo = query.From.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(days - 1));
        var facts = await repository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        var summary = SummaryMetricsCalculator.Calculate(
            facts,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace);
        var current = summary.Current;
        var previous = summary.Previous;
        var delta = new VariancePnlDelta(
            current.GmvOrdered - previous.GmvOrdered,
            current.GmvBought - previous.GmvBought,
            current.GrossProfit - previous.GrossProfit,
            current.GrossMarginPercent is { } currentMargin
                && previous.GrossMarginPercent is { } previousMargin
                    ? currentMargin - previousMargin
                    : null,
            current.Orders - previous.Orders,
            current.UnitsBought - previous.UnitsBought);

        var marketplaceContributors = BuildMarketplaceContributors(
            facts,
            query,
            previousFrom,
            previousTo);
        var (categoryContributors, skuContributors) = BuildBreakdownContributors(
            facts,
            query,
            previousFrom,
            previousTo);

        return new VarianceAnalysisResult(
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            current,
            previous,
            delta,
            marketplaceContributors,
            categoryContributors,
            skuContributors);
    }

    private static List<VarianceContributor> BuildMarketplaceContributors(
        MetricsFacts facts,
        VarianceQuery query,
        DateOnly previousFrom,
        DateOnly previousTo)
    {
        Marketplace[] marketplaces = query.Marketplace is { } selected
            ? [selected]
            : [Marketplace.Wb, Marketplace.Ozon];
        var rows = new List<VarianceContributor>(marketplaces.Length);
        foreach (var marketplace in marketplaces)
        {
            var summary = SummaryMetricsCalculator.Calculate(
                facts,
                query.From,
                query.To,
                previousFrom,
                previousTo,
                marketplace);
            var value = marketplace == Marketplace.Wb ? "wb" : "ozon";
            var label = marketplace == Marketplace.Wb ? "WB" : "Ozon";
            rows.Add(BuildContributor(
                productId: null,
                key: value,
                label: label,
                marketplace: marketplace,
                category: null,
                summary.Current.GmvBought,
                summary.Current.Cogs,
                summary.Previous.GmvBought,
                summary.Previous.Cogs));
        }

        return rows;
    }

    private static (
        List<VarianceContributor> Categories,
        List<VarianceContributor> Skus) BuildBreakdownContributors(
        MetricsFacts facts,
        VarianceQuery query,
        DateOnly previousFrom,
        DateOnly previousTo)
    {
        var products = facts.Products
            .GroupBy(product => product.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var costs = new CostLookup(facts.Costs);
        var byCategory = new Dictionary<string, ContributorAccumulator>(StringComparer.Ordinal);
        var bySku = new Dictionary<Guid, SkuVarianceAccumulator>();
        foreach (var line in facts.SaleLines)
        {
            products.TryGetValue(line.ProductId, out var product);
            var marketplace = product?.Marketplace ?? line.Marketplace;
            if (query.Marketplace is { } selected && marketplace != selected)
            {
                continue;
            }

            var day = MoscowTime.ToDate(line.SoldAt);
            var inCurrent = day >= query.From && day <= query.To;
            var inPrevious = !inCurrent && day >= previousFrom && day <= previousTo;
            if (!inCurrent && !inPrevious)
            {
                continue;
            }

            var vendorCode = line.VendorCode ?? product?.VendorCode;
            var unitCost = costs.Find(vendorCode, day);
            var category = NormalizeCategory(product?.Category);
            if (!byCategory.TryGetValue(category, out var categoryAccumulator))
            {
                categoryAccumulator = new ContributorAccumulator();
                byCategory[category] = categoryAccumulator;
            }

            if (!bySku.TryGetValue(line.ProductId, out var skuAccumulator))
            {
                skuAccumulator = new SkuVarianceAccumulator(
                    line.ProductId,
                    NormalizeSkuKey(vendorCode, product?.Title, line.ProductId),
                    vendorCode ?? product?.Title ?? line.ProductId.ToString(),
                    marketplace,
                    string.IsNullOrWhiteSpace(product?.Category) ? null : product.Category.Trim());
                bySku[line.ProductId] = skuAccumulator;
            }

            categoryAccumulator.Add(line, unitCost, inCurrent);
            skuAccumulator.Metrics.Add(line, unitCost, inCurrent);
        }

        var categoryRows = byCategory
            .Select(pair => BuildContributor(
                productId: null,
                key: pair.Key,
                label: pair.Key,
                marketplace: null,
                category: pair.Key,
                pair.Value.Current.GmvBought,
                pair.Value.Current.Cogs,
                pair.Value.Previous.GmvBought,
                pair.Value.Previous.Cogs))
            .OrderByDescending(row => Math.Abs(row.GmvBoughtDelta))
            .ThenByDescending(row => Math.Abs(row.GrossProfitDelta))
            .ThenBy(row => row.Key, StringComparer.Ordinal)
            .ToList();
        var skuRows = bySku.Values
            .Select(accumulator => BuildContributor(
                accumulator.ProductId,
                accumulator.Key,
                accumulator.Label,
                accumulator.Marketplace,
                accumulator.Category,
                accumulator.Metrics.Current.GmvBought,
                accumulator.Metrics.Current.Cogs,
                accumulator.Metrics.Previous.GmvBought,
                accumulator.Metrics.Previous.Cogs))
            .OrderByDescending(row => Math.Abs(row.GmvBoughtDelta))
            .ThenByDescending(row => Math.Abs(row.GrossProfitDelta))
            .ThenBy(row => row.Key, StringComparer.Ordinal)
            .ToList();

        return (categoryRows, skuRows);
    }

    private static VarianceContributor BuildContributor(
        Guid? productId,
        string key,
        string label,
        Marketplace? marketplace,
        string? category,
        decimal currentGmvRaw,
        decimal currentCogsRaw,
        decimal previousGmvRaw,
        decimal previousCogsRaw)
    {
        var currentGmv = MetricMath.Round(currentGmvRaw);
        var currentCogs = MetricMath.Round(currentCogsRaw);
        var currentProfit = currentGmv - currentCogs;
        var previousGmv = MetricMath.Round(previousGmvRaw);
        var previousCogs = MetricMath.Round(previousCogsRaw);
        var previousProfit = previousGmv - previousCogs;
        return new VarianceContributor(
            productId,
            key,
            label,
            marketplace,
            category,
            currentGmv,
            previousGmv,
            currentGmv - previousGmv,
            currentProfit,
            previousProfit,
            currentProfit - previousProfit);
    }

    private static string NormalizeCategory(string? category)
        => string.IsNullOrWhiteSpace(category)
            ? SummaryMetricsCalculator.UncategorizedCategory
            : category.Trim();

    private static string NormalizeSkuKey(string? vendorCode, string? title, Guid productId)
    {
        if (!string.IsNullOrWhiteSpace(vendorCode))
        {
            return vendorCode.Trim();
        }

        return !string.IsNullOrWhiteSpace(title) ? title.Trim() : productId.ToString();
    }

    private sealed class ContributorAccumulator
    {
        public PeriodValue Current { get; } = new();

        public PeriodValue Previous { get; } = new();

        public void Add(SaleLineFact line, decimal? unitCost, bool current)
        {
            (current ? Current : Previous).Add(line, unitCost);
        }
    }

    private sealed class SkuVarianceAccumulator(
        Guid productId,
        string key,
        string label,
        Marketplace marketplace,
        string? category)
    {
        public Guid ProductId { get; } = productId;

        public string Key { get; } = key;

        public string Label { get; } = label;

        public Marketplace Marketplace { get; } = marketplace;

        public string? Category { get; } = category;

        public ContributorAccumulator Metrics { get; } = new();
    }

    private sealed class PeriodValue
    {
        public decimal GmvBought { get; private set; }

        public decimal Cogs { get; private set; }

        public void Add(SaleLineFact line, decimal? unitCost)
        {
            GmvBought += line.FinishedPrice;
            if (unitCost is { } cost)
            {
                Cogs += cost * line.Quantity;
            }
        }
    }
}
