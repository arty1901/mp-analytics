using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Costs;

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
        Marketplace? marketplace)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var products = BuildProductMap(facts.Products);
        var costs = new CostLookup(facts.Costs);
        var orderLines = facts.OrderLines
            .Where(line => marketplace is null || line.Marketplace == marketplace)
            .Select(line => new DatedOrderLine(MoscowTime.ToDate(line.OrderedAt), line))
            .ToList();
        var saleLines = facts.SaleLines
            .Where(line => marketplace is null || line.Marketplace == marketplace)
            .Select(line => new DatedSaleLine(MoscowTime.ToDate(line.SoldAt), line))
            .ToList();

        var currentOrders = orderLines.Where(line => InPeriod(line.Day, from, to)).ToList();
        var currentSales = saleLines.Where(line => InPeriod(line.Day, from, to)).ToList();
        var previousOrders = orderLines.Where(line => InPeriod(line.Day, previousFrom, previousTo)).ToList();
        var previousSales = saleLines.Where(line => InPeriod(line.Day, previousFrom, previousTo)).ToList();

        var current = Aggregate(currentOrders, currentSales, costs);
        var previous = Aggregate(previousOrders, previousSales, costs);

        Marketplace[] marketplaces = marketplace is { } selected
            ? [selected]
            : [Marketplace.Wb, Marketplace.Ozon];
        var byMarketplace = marketplaces
            .Select(candidate => new MarketplaceMetrics(
                candidate,
                Aggregate(
                    currentOrders.Where(line => line.Line.Marketplace == candidate).ToList(),
                    currentSales.Where(line => line.Line.Marketplace == candidate).ToList(),
                    costs)))
            .ToList();

        var series = BuildSeries(currentOrders, currentSales, from, to, costs);
        var bySku = BuildBySku(currentOrders, currentSales, products, costs);
        var byCategory = BuildByCategory(currentOrders, currentSales, products, costs);

        return new SummaryMetricsResult(
            from,
            to,
            marketplace,
            previousFrom,
            previousTo,
            current,
            previous,
            byMarketplace,
            series,
            bySku,
            byCategory);
    }

    private static List<DailyMetricsPoint> BuildSeries(
        IReadOnlyList<DatedOrderLine> orders,
        IReadOnlyList<DatedSaleLine> sales,
        DateOnly from,
        DateOnly to,
        CostLookup costs)
    {
        var points = new List<DailyMetricsPoint>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var dayOrders = orders.Where(line => line.Day == day).ToList();
            var daySales = sales.Where(line => line.Day == day).ToList();
            var metrics = Aggregate(dayOrders, daySales, costs);
            points.Add(new DailyMetricsPoint(
                day,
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
                metrics.UnitsWithoutCost));
        }

        return points;
    }

    private static List<SkuMetricsRow> BuildBySku(
        IReadOnlyList<DatedOrderLine> orders,
        IReadOnlyList<DatedSaleLine> sales,
        Dictionary<Guid, ProductFact> products,
        CostLookup costs)
    {
        var orderGroups = orders
            .GroupBy(line => line.Line.ProductId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var saleGroups = sales
            .GroupBy(line => line.Line.ProductId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var productIds = orderGroups.Keys.Union(saleGroups.Keys).ToList();

        var rows = new List<SkuMetricsRow>(productIds.Count);
        foreach (var productId in productIds)
        {
            products.TryGetValue(productId, out var product);
            var productOrders = orderGroups.GetValueOrDefault(productId) ?? [];
            var productSales = saleGroups.GetValueOrDefault(productId) ?? [];
            var marketplace = product?.Marketplace
                ?? (productOrders.Count > 0
                    ? productOrders[0].Line.Marketplace
                    : productSales[0].Line.Marketplace);
            var vendorCode = product?.VendorCode
                ?? productOrders.Select(line => line.Line.VendorCode).FirstOrDefault(code => code is not null)
                ?? productSales.Select(line => line.Line.VendorCode).FirstOrDefault(code => code is not null);
            rows.Add(new SkuMetricsRow(
                productId,
                marketplace,
                vendorCode,
                product?.Title,
                product?.Category,
                Aggregate(productOrders, productSales, costs)));
        }

        return rows
            .OrderByDescending(row => row.Metrics.GmvBought)
            .ThenByDescending(row => row.Metrics.GmvOrdered)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductId)
            .ToList();
    }

    private static List<CategoryMetricsRow> BuildByCategory(
        IReadOnlyList<DatedOrderLine> orders,
        IReadOnlyList<DatedSaleLine> sales,
        Dictionary<Guid, ProductFact> products,
        CostLookup costs)
    {
        var categories = new Dictionary<Guid, string>();
        foreach (var product in products.Values)
        {
            categories[product.Id] = NormalizeCategory(product.Category);
        }

        string CategoryOf(Guid productId)
            => categories.TryGetValue(productId, out var category) ? category : UncategorizedCategory;

        var orderGroups = orders
            .GroupBy(line => CategoryOf(line.Line.ProductId), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var saleGroups = sales
            .GroupBy(line => CategoryOf(line.Line.ProductId), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var keys = orderGroups.Keys.Union(saleGroups.Keys, StringComparer.Ordinal);

        var rows = new List<CategoryMetricsRow>();
        foreach (var category in keys)
        {
            var categoryOrders = orderGroups.GetValueOrDefault(category) ?? [];
            var categorySales = saleGroups.GetValueOrDefault(category) ?? [];
            rows.Add(new CategoryMetricsRow(category, Aggregate(categoryOrders, categorySales, costs)));
        }

        return rows
            .OrderByDescending(row => row.Metrics.GmvBought)
            .ThenByDescending(row => row.Metrics.GmvOrdered)
            .ThenBy(row => row.Category, StringComparer.Ordinal)
            .ToList();
    }

    private static PnlMetrics Aggregate(
        IReadOnlyList<DatedOrderLine> orders,
        IReadOnlyList<DatedSaleLine> sales,
        CostLookup costs)
    {
        var gmvOrdered = Round(orders.Sum(line => line.Line.FinishedPrice));
        var ordersCount = orders
            .Select(line => (line.Line.Marketplace, line.Line.OrderNumber))
            .Distinct()
            .Count();
        var cancellations = orders.Count(line => line.Line.IsCanceled);
        var unitsOrdered = orders.Sum(line => line.Line.Quantity);

        var gmvBought = 0m;
        var cogs = 0m;
        var buyouts = 0;
        var returns = 0;
        var unitsBought = 0;
        var unitsWithoutCost = 0;
        foreach (var dated in sales)
        {
            var sale = dated.Line;
            gmvBought += sale.FinishedPrice;
            unitsBought += sale.Quantity;
            if (sale.IsStorno)
            {
                returns++;
            }
            else
            {
                buyouts++;
            }

            var unitCost = costs.Find(sale.VendorCode, dated.Day);
            if (unitCost is { } cost)
            {
                cogs += cost * sale.Quantity;
            }
            else if (!sale.IsStorno)
            {
                unitsWithoutCost += sale.Quantity;
            }
        }

        gmvBought = Round(gmvBought);
        cogs = Round(cogs);
        var grossProfit = gmvBought - cogs;
        var averageCheck = ordersCount > 0 ? Round(gmvOrdered / ordersCount) : 0m;
        var grossMarginPercent = gmvBought > 0m ? Round(grossProfit / gmvBought * 100m) : (decimal?)null;

        return new PnlMetrics(
            gmvOrdered,
            gmvBought,
            ordersCount,
            buyouts,
            cancellations,
            returns,
            unitsOrdered,
            unitsBought,
            averageCheck,
            cogs,
            grossProfit,
            grossMarginPercent,
            unitsWithoutCost,
            unitsWithoutCost == 0);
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

    private static string NormalizeCategory(string? category)
        => string.IsNullOrWhiteSpace(category) ? UncategorizedCategory : category.Trim();

    private static bool InPeriod(DateOnly day, DateOnly from, DateOnly to)
        => day >= from && day <= to;

    private static decimal Round(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private sealed record DatedOrderLine(DateOnly Day, OrderLineFact Line);

    private sealed record DatedSaleLine(DateOnly Day, SaleLineFact Line);

    private sealed class CostLookup
    {
        private readonly Dictionary<string, List<CostFact>> bySku = new(StringComparer.Ordinal);

        public CostLookup(IReadOnlyList<CostFact> costs)
        {
            foreach (var cost in costs)
            {
                var sku = CostHistory.NormalizeSku(cost.Sku);
                if (sku is null)
                {
                    continue;
                }

                if (!bySku.TryGetValue(sku, out var versions))
                {
                    versions = [];
                    bySku[sku] = versions;
                }

                versions.Add(cost);
            }

            foreach (var versions in bySku.Values)
            {
                versions.Sort((left, right) => right.EffectiveFrom.CompareTo(left.EffectiveFrom));
            }
        }

        public decimal? Find(string? vendorCode, DateOnly day)
        {
            var sku = CostHistory.NormalizeSku(vendorCode);
            if (sku is null || !bySku.TryGetValue(sku, out var versions))
            {
                return null;
            }

            foreach (var version in versions)
            {
                if (version.EffectiveFrom <= day)
                {
                    return version.TotalUnitCost;
                }
            }

            return null;
        }
    }
}
