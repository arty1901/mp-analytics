using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public static class AssortmentMetricsCalculator
{
    public const string UncategorizedCategory = "Без категории";

    public static AssortmentMetricsResult Calculate(
        AssortmentFacts facts,
        DateOnly from,
        DateOnly to,
        Marketplace? marketplace,
        string? category,
        string? sku,
        AssortmentOptions options)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(options);

        var normalizedCategory = NormalizeFilter(category);
        var normalizedSku = NormalizeFilter(sku);
        var days = to.DayNumber - from.DayNumber + 1;
        var marketplaceProducts = facts.Products
            .Where(product => marketplace is null || product.Marketplace == marketplace)
            .ToList();
        var categories = marketplaceProducts
            .Select(product => NormalizeFilter(product.Category))
            .Where(value => value is not null)
            .Select(value => value!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();
        var selectedProducts = marketplaceProducts
            .Where(product => MatchesCategory(product.Category, normalizedCategory))
            .Where(product => MatchesSku(product.VendorCode, normalizedSku))
            .GroupBy(product => product.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var costs = new CostLookup(facts.Costs);
        var accumulators = selectedProducts.Keys.ToDictionary(
            productId => productId,
            _ => new ProductAccumulator(days));

        foreach (var line in facts.SaleLines)
        {
            if (!accumulators.TryGetValue(line.ProductId, out var accumulator))
            {
                continue;
            }

            var day = MoscowTime.ToDate(line.SoldAt);
            if (day < from || day > to)
            {
                continue;
            }

            var offset = day.DayNumber - from.DayNumber;
            var vendorCode = line.VendorCode ?? selectedProducts[line.ProductId].VendorCode;
            var unitCost = costs.Find(vendorCode, day);
            accumulator.AddSale(line, unitCost, offset);
        }

        var stocks = new Dictionary<Guid, int>();
        foreach (var stock in facts.Stocks)
        {
            if (!selectedProducts.ContainsKey(stock.ProductId))
            {
                continue;
            }

            stocks[stock.ProductId] = stocks.GetValueOrDefault(stock.ProductId) + stock.Quantity;
        }

        var revenueClasses = ClassifyAbc(
            accumulators.ToDictionary(pair => pair.Key, pair => pair.Value.GmvBought),
            options.AbcThresholdA,
            options.AbcThresholdB);
        var profitClasses = ClassifyAbc(
            accumulators.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.GmvBought - pair.Value.Cogs),
            options.AbcThresholdA,
            options.AbcThresholdB);

        var totalRawGmv = accumulators.Values.Sum(value => value.GmvBought);
        var totalRawCogs = accumulators.Values.Sum(value => value.Cogs);
        var totalRawProfit = totalRawGmv - totalRawCogs;
        var rows = new List<AssortmentSkuMetrics>(selectedProducts.Count);
        foreach (var (productId, product) in selectedProducts)
        {
            var accumulator = accumulators[productId];
            var gmvBought = MetricMath.Round(accumulator.GmvBought);
            var cogs = MetricMath.Round(accumulator.Cogs);
            var grossProfit = gmvBought - cogs;
            var grossMarginPercent = gmvBought > 0m
                ? MetricMath.Round(grossProfit / gmvBought * 100m)
                : (decimal?)null;
            var (xyz, coefficientOfVariation) = ClassifyXyz(
                accumulator.DailyUnits,
                options.XyzThresholdX,
                options.XyzThresholdY);
            var latestStock = stocks.GetValueOrDefault(productId);
            var unitsBought = accumulator.UnitsBought;

            rows.Add(new AssortmentSkuMetrics(
                productId,
                product.Marketplace,
                product.VendorCode,
                product.Title,
                NullIfBlank(product.Category),
                gmvBought,
                cogs,
                grossProfit,
                grossMarginPercent,
                totalRawGmv > 0m ? MetricMath.Round(accumulator.GmvBought / totalRawGmv * 100m) : null,
                totalRawProfit > 0m
                    ? MetricMath.Round(
                        (accumulator.GmvBought - accumulator.Cogs) / totalRawProfit * 100m)
                    : null,
                unitsBought,
                accumulator.UnitsWithoutCost,
                accumulator.UnitsWithoutCost == 0,
                revenueClasses[productId],
                profitClasses[productId],
                xyz,
                coefficientOfVariation,
                latestStock,
                latestStock > 0 && unitsBought <= 0,
                IsNewProduct(product, from, to)));
        }

        rows = rows
            .OrderByDescending(row => row.GmvBought)
            .ThenByDescending(row => row.GrossProfit)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductId)
            .ToList();

        var totalGmv = MetricMath.Round(totalRawGmv);
        var totalCogs = MetricMath.Round(totalRawCogs);
        var totalProfit = totalGmv - totalCogs;
        var totalUnitsWithoutCost = rows.Sum(row => row.UnitsWithoutCost);
        var series = BuildSeries(accumulators, from, days);

        return new AssortmentMetricsResult(
            from,
            to,
            marketplace,
            normalizedCategory,
            normalizedSku,
            options.AbcThresholdA,
            options.AbcThresholdB,
            options.XyzThresholdX,
            options.XyzThresholdY,
            rows.Count,
            totalGmv,
            totalCogs,
            totalProfit,
            totalGmv > 0m ? MetricMath.Round(totalProfit / totalGmv * 100m) : null,
            totalUnitsWithoutCost,
            totalUnitsWithoutCost == 0,
            CountAbc(rows, row => row.AbcRevenue),
            CountAbc(rows, row => row.AbcProfit),
            new XyzCounts(
                rows.Count(row => row.Xyz == XyzClass.X),
                rows.Count(row => row.Xyz == XyzClass.Y),
                rows.Count(row => row.Xyz == XyzClass.Z)),
            rows.Count(row => row.DeadStock),
            rows.Count(row => row.IsNew),
            categories,
            series,
            rows);
    }

    private static List<AssortmentDailyPoint> BuildSeries(
        Dictionary<Guid, ProductAccumulator> accumulators,
        DateOnly from,
        int days)
    {
        var points = new List<AssortmentDailyPoint>(days);
        for (var offset = 0; offset < days; offset++)
        {
            var gmv = 0m;
            var profit = 0m;
            var units = 0;
            foreach (var accumulator in accumulators.Values)
            {
                gmv += accumulator.DailyGmv[offset];
                profit += accumulator.DailyProfit[offset];
                units += accumulator.DailyUnits[offset];
            }

            points.Add(new AssortmentDailyPoint(
                from.AddDays(offset),
                MetricMath.Round(gmv),
                MetricMath.Round(profit),
                units));
        }

        return points;
    }

    private static Dictionary<Guid, AbcClass> ClassifyAbc(
        Dictionary<Guid, decimal> values,
        decimal thresholdA,
        decimal thresholdB)
    {
        var result = values.Keys.ToDictionary(productId => productId, _ => AbcClass.C);
        var positive = values
            .Where(pair => pair.Value > 0m)
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key)
            .ToList();
        var total = positive.Sum(pair => pair.Value);
        if (total <= 0m)
        {
            return result;
        }

        var cumulative = 0m;
        foreach (var pair in positive)
        {
            var priorShare = cumulative / total * 100m;
            result[pair.Key] = priorShare < thresholdA
                ? AbcClass.A
                : priorShare < thresholdB
                    ? AbcClass.B
                    : AbcClass.C;
            cumulative += pair.Value;
        }

        return result;
    }

    private static (XyzClass Class, decimal? CoefficientPercent) ClassifyXyz(
        int[] dailyUnits,
        decimal thresholdX,
        decimal thresholdY)
    {
        if (dailyUnits.Length == 0)
        {
            return (XyzClass.Z, null);
        }

        var mean = dailyUnits.Sum(value => (double)value) / dailyUnits.Length;
        if (mean <= 0d)
        {
            return (XyzClass.Z, null);
        }

        var variance = dailyUnits.Sum(value => Math.Pow(value - mean, 2d)) / dailyUnits.Length;
        var coefficientPercent = Math.Sqrt(variance) / mean * 100d;
        var rounded = MetricMath.Round((decimal)coefficientPercent);
        var xyzClass = coefficientPercent <= (double)thresholdX
            ? XyzClass.X
            : coefficientPercent <= (double)thresholdY
                ? XyzClass.Y
                : XyzClass.Z;
        return (xyzClass, rounded);
    }

    private static AbcCounts CountAbc(
        IReadOnlyList<AssortmentSkuMetrics> rows,
        Func<AssortmentSkuMetrics, AbcClass> selector)
        => new(
            rows.Count(row => selector(row) == AbcClass.A),
            rows.Count(row => selector(row) == AbcClass.B),
            rows.Count(row => selector(row) == AbcClass.C));

    private static bool IsNewProduct(
        AssortmentProductFact product,
        DateOnly from,
        DateOnly to)
    {
        var createdAt = MoscowTime.ToDate(product.CreatedAt);
        return createdAt >= from && createdAt <= to;
    }

    private static bool MatchesCategory(string? productCategory, string? category)
        => category is null
            || string.Equals(NormalizeFilter(productCategory), category, StringComparison.OrdinalIgnoreCase);

    private static bool MatchesSku(string? productSku, string? sku)
        => sku is null
            || string.Equals(NormalizeFilter(productSku), sku, StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeFilter(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed class ProductAccumulator(int days)
    {
        public decimal GmvBought { get; private set; }

        public decimal Cogs { get; private set; }

        public int UnitsBought { get; private set; }

        public int UnitsWithoutCost { get; private set; }

        public decimal[] DailyGmv { get; } = new decimal[days];

        public decimal[] DailyProfit { get; } = new decimal[days];

        public int[] DailyUnits { get; } = new int[days];

        public void AddSale(AssortmentSaleFact line, decimal? unitCost, int dayOffset)
        {
            GmvBought += line.FinishedPrice;
            UnitsBought += line.Quantity;
            DailyGmv[dayOffset] += line.FinishedPrice;
            DailyUnits[dayOffset] += line.Quantity;
            var costAmount = 0m;
            if (unitCost is { } cost)
            {
                costAmount = cost * line.Quantity;
                Cogs += costAmount;
            }
            else if (!line.IsStorno)
            {
                UnitsWithoutCost += line.Quantity;
            }

            DailyProfit[dayOffset] += line.FinishedPrice - costAmount;
        }
    }
}
