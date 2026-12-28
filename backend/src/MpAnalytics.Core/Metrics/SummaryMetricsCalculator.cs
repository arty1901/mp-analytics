using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;

namespace MpAnalytics.Core.Metrics;

public static class SummaryMetricsCalculator
{
    public const string UncategorizedCategory = "Без категории";

    public static SummaryMetricsResult Calculate(
        MetricsFacts facts,
        DateOnly from,
        DateOnly to,
        DateOnly previousFrom,
        DateOnly previousTo,
        Marketplace? marketplace,
        string? category = null,
        string? sku = null)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var products = BuildProductMap(facts.Products);
        var costs = new CostLookup(facts.Costs);
        Marketplace[] marketplaces = marketplace is { } selected
            ? [selected]
            : [Marketplace.Wb, Marketplace.Ozon];
        var current = new PnlAccumulator();
        var previous = new PnlAccumulator();
        var byMarketplace = marketplaces.ToDictionary(
            candidate => candidate,
            _ => new PnlAccumulator());
        var series = new List<(DateOnly Day, PnlAccumulator Metrics)>();
        var seriesByDay = new Dictionary<DateOnly, PnlAccumulator>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var accumulator = new PnlAccumulator();
            series.Add((day, accumulator));
            seriesByDay[day] = accumulator;
        }

        var bySku = new Dictionary<Guid, SkuAccumulator>();
        var byCategory = new Dictionary<string, PnlAccumulator>(StringComparer.Ordinal);

        foreach (var line in facts.OrderLines)
        {
            if (!MatchesLine(line.Marketplace, line.ProductId, line.VendorCode, products, marketplace, category, sku))
            {
                continue;
            }

            var day = MoscowTime.ToDate(line.OrderedAt);
            if (InPeriod(day, from, to))
            {
                current.AddOrder(line);
                seriesByDay[day].AddOrder(line);
                byMarketplace[line.Marketplace].AddOrder(line);
                var skuAccumulator = GetSkuAccumulator(bySku, line.ProductId);
                skuAccumulator.FirstOrderMarketplace ??= line.Marketplace;
                if (line.VendorCode is not null)
                {
                    skuAccumulator.OrderVendorCode ??= line.VendorCode;
                }

                skuAccumulator.Metrics.AddOrder(line);
                GetCategoryAccumulator(byCategory, CategoryOf(products, line.ProductId)).AddOrder(line);
            }
            else if (InPeriod(day, previousFrom, previousTo))
            {
                previous.AddOrder(line);
            }
        }

        foreach (var line in facts.SaleLines)
        {
            if (!MatchesLine(line.Marketplace, line.ProductId, line.VendorCode, products, marketplace, category, sku))
            {
                continue;
            }

            var day = MoscowTime.ToDate(line.SoldAt);
            var inCurrent = InPeriod(day, from, to);
            var inPrevious = !inCurrent && InPeriod(day, previousFrom, previousTo);
            if (!inCurrent && !inPrevious)
            {
                continue;
            }

            var vendorCode = line.VendorCode ?? products.GetValueOrDefault(line.ProductId)?.VendorCode;
            var unitCost = costs.Find(vendorCode, day);
            if (inCurrent)
            {
                current.AddSale(line, unitCost);
                seriesByDay[day].AddSale(line, unitCost);
                byMarketplace[line.Marketplace].AddSale(line, unitCost);
                var skuAccumulator = GetSkuAccumulator(bySku, line.ProductId);
                skuAccumulator.FirstSaleMarketplace ??= line.Marketplace;
                if (vendorCode is not null)
                {
                    skuAccumulator.SaleVendorCode ??= vendorCode;
                }

                skuAccumulator.Metrics.AddSale(line, unitCost);
                GetCategoryAccumulator(byCategory, CategoryOf(products, line.ProductId)).AddSale(line, unitCost);
            }
            else
            {
                previous.AddSale(line, unitCost);
            }
        }

        var marketplaceRows = marketplaces
            .Select(candidate => new MarketplaceMetrics(
                candidate,
                byMarketplace[candidate].Build()))
            .ToList();
        var seriesPoints = series
            .Select(entry =>
            {
                var metrics = entry.Metrics.Build();
                return new DailyMetricsPoint(
                    entry.Day,
                    metrics.GmvOrdered,
                    metrics.GmvBought,
                    metrics.Orders,
                    metrics.Buyouts,
                    metrics.Cancellations,
                    metrics.Returns,
                    metrics.UnitsOrdered,
                    metrics.UnitsBought,
                    metrics.Cogs,
                    metrics.GrossProfit,
                    metrics.GrossMarginPercent,
                    metrics.UnitsWithoutCost);
            })
            .ToList();
        var skuRows = BuildSkuRows(bySku, products);
        var categoryRows = byCategory
            .Select(pair => new CategoryMetricsRow(pair.Key, pair.Value.Build()))
            .OrderByDescending(row => row.Metrics.GmvBought)
            .ThenByDescending(row => row.Metrics.GmvOrdered)
            .ThenBy(row => row.Category, StringComparer.Ordinal)
            .ToList();

        return new SummaryMetricsResult(
            from,
            to,
            marketplace,
            previousFrom,
            previousTo,
            current.Build(),
            previous.Build(),
            marketplaceRows,
            seriesPoints,
            skuRows,
            categoryRows);
    }

    private static List<SkuMetricsRow> BuildSkuRows(
        Dictionary<Guid, SkuAccumulator> bySku,
        Dictionary<Guid, ProductFact> products)
    {
        var rows = new List<SkuMetricsRow>(bySku.Count);
        foreach (var (productId, accumulator) in bySku)
        {
            products.TryGetValue(productId, out var product);
            var skuMarketplace = product?.Marketplace
                ?? accumulator.FirstOrderMarketplace
                ?? accumulator.FirstSaleMarketplace
                ?? throw new InvalidOperationException("SKU metrics require a marketplace.");
            var vendorCode = product?.VendorCode
                ?? accumulator.OrderVendorCode
                ?? accumulator.SaleVendorCode;
            rows.Add(new SkuMetricsRow(
                productId,
                skuMarketplace,
                vendorCode,
                product?.Title,
                product?.Category,
                accumulator.Metrics.Build()));
        }

        return rows
            .OrderByDescending(row => row.Metrics.GmvBought)
            .ThenByDescending(row => row.Metrics.GmvOrdered)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductId)
            .ToList();
    }

    private static SkuAccumulator GetSkuAccumulator(
        Dictionary<Guid, SkuAccumulator> bySku,
        Guid productId)
    {
        if (!bySku.TryGetValue(productId, out var accumulator))
        {
            accumulator = new SkuAccumulator();
            bySku[productId] = accumulator;
        }

        return accumulator;
    }

    private static PnlAccumulator GetCategoryAccumulator(
        Dictionary<string, PnlAccumulator> byCategory,
        string category)
    {
        if (!byCategory.TryGetValue(category, out var accumulator))
        {
            accumulator = new PnlAccumulator();
            byCategory[category] = accumulator;
        }

        return accumulator;
    }

    private static Dictionary<Guid, ProductFact> BuildProductMap(IReadOnlyList<ProductFact> products)
    {
        var map = new Dictionary<Guid, ProductFact>(products.Count);
        foreach (var product in products)
        {
            map[product.Id] = product;
        }

        return map;
    }

    private static bool MatchesLine(
        Marketplace lineMarketplace,
        Guid productId,
        string? lineVendorCode,
        IReadOnlyDictionary<Guid, ProductFact> products,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        if (marketplace is not null && lineMarketplace != marketplace)
        {
            return false;
        }

        var product = products.GetValueOrDefault(productId);
        return AnalyticsFilters.MatchesCategory(product?.Category, category)
            && AnalyticsFilters.MatchesSku(
                lineVendorCode ?? product?.VendorCode,
                product?.ExternalId ?? productId.ToString(),
                sku);
    }

    private static string CategoryOf(Dictionary<Guid, ProductFact> products, Guid productId)
    {
        if (!products.TryGetValue(productId, out var product))
        {
            return UncategorizedCategory;
        }

        return string.IsNullOrWhiteSpace(product.Category)
            ? UncategorizedCategory
            : product.Category.Trim();
    }

    private static bool InPeriod(DateOnly day, DateOnly from, DateOnly to)
        => day >= from && day <= to;

    private static decimal Round(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private sealed class SkuAccumulator
    {
        public PnlAccumulator Metrics { get; } = new();

        public Marketplace? FirstOrderMarketplace { get; set; }

        public Marketplace? FirstSaleMarketplace { get; set; }

        public string? OrderVendorCode { get; set; }

        public string? SaleVendorCode { get; set; }
    }

    private sealed class PnlAccumulator
    {
        private readonly HashSet<string> orderKeys = new(StringComparer.Ordinal);
        private decimal gmvOrdered;
        private int cancellations;
        private int unitsOrdered;
        private decimal gmvBought;
        private int buyouts;
        private int returns;
        private int unitsBought;
        private decimal cogs;
        private int unitsWithoutCost;

        public void AddOrder(OrderLineFact line)
        {
            orderKeys.Add(line.DedupeKey);
            gmvOrdered += line.FinishedPrice;
            if (line.IsCanceled)
            {
                cancellations++;
            }

            unitsOrdered += line.Quantity;
        }

        public void AddSale(SaleLineFact line, decimal? unitCost)
        {
            gmvBought += line.FinishedPrice;
            unitsBought += line.Quantity;
            if (line.IsStorno)
            {
                returns++;
            }
            else
            {
                buyouts++;
            }

            if (unitCost is { } cost)
            {
                cogs += cost * line.Quantity;
            }
            else if (!line.IsStorno)
            {
                unitsWithoutCost += line.Quantity;
            }
        }

        public PnlMetrics Build()
        {
            var roundedGmvOrdered = Round(gmvOrdered);
            var ordersCount = orderKeys.Count;
            var roundedGmvBought = Round(gmvBought);
            var roundedCogs = Round(cogs);
            var grossProfit = roundedGmvBought - roundedCogs;
            var averageCheck = ordersCount > 0
                ? Round(roundedGmvOrdered / ordersCount)
                : 0m;
            var grossMarginPercent = roundedGmvBought > 0m
                ? Round(grossProfit / roundedGmvBought * 100m)
                : (decimal?)null;

            return new PnlMetrics(
                roundedGmvOrdered,
                roundedGmvBought,
                ordersCount,
                buyouts,
                cancellations,
                returns,
                unitsOrdered,
                unitsBought,
                averageCheck,
                roundedCogs,
                grossProfit,
                grossMarginPercent,
                unitsWithoutCost,
                unitsWithoutCost == 0);
        }
    }

}
