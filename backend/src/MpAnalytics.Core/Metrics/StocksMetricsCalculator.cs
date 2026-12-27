using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public static class StocksMetricsCalculator
{
    public static StocksMetricsResult Calculate(
        StocksFacts facts,
        DateOnly from,
        DateOnly to,
        Marketplace? marketplace,
        string? category,
        string? sku,
        string? warehouse)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var normalizedCategory = NormalizeFilter(category);
        var normalizedSku = NormalizeFilter(sku);
        var normalizedWarehouse = NormalizeFilter(warehouse);
        var days = to.DayNumber - from.DayNumber + 1;
        var marketplaceProducts = facts.Products
            .Where(product => marketplace is null || product.Marketplace == marketplace)
            .GroupBy(product => product.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var categories = marketplaceProducts.Values
            .Select(product => NormalizeFilter(product.Category))
            .Where(value => value is not null)
            .Select(value => value!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();
        var warehouses = facts.DailySnapshots
            .Where(snapshot => marketplaceProducts.ContainsKey(snapshot.ProductId))
            .Select(snapshot => snapshot.WarehouseName.Trim())
            .Concat(facts.LatestSnapshots
                .Where(snapshot => marketplaceProducts.ContainsKey(snapshot.ProductId))
                .Select(snapshot => snapshot.WarehouseName.Trim()))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
        var selectedProducts = marketplaceProducts.Values
            .Where(product => MatchesCategory(product.Category, normalizedCategory))
            .Where(product => MatchesSku(product.VendorCode, normalizedSku))
            .ToDictionary(product => product.Id, product => product);
        var selectedProductIds = selectedProducts.Keys.ToHashSet();

        var costs = new CostLookup(facts.Costs);
        var sales = selectedProductIds.ToDictionary(
            productId => productId,
            _ => new SalesAccumulator());
        foreach (var line in facts.SaleLines)
        {
            if (!sales.TryGetValue(line.ProductId, out var accumulator))
            {
                continue;
            }

            var day = MoscowTime.ToDate(line.SoldAt);
            if (day < from || day > to)
            {
                continue;
            }

            var vendorCode = line.VendorCode ?? selectedProducts[line.ProductId].VendorCode;
            accumulator.Add(line, costs.Find(vendorCode, day));
        }

        var daily = new Dictionary<(Guid ProductId, string Warehouse), Dictionary<DateOnly, SnapshotValue>>();
        foreach (var snapshot in facts.DailySnapshots)
        {
            var warehouseName = snapshot.WarehouseName.Trim();
            if (!selectedProductIds.Contains(snapshot.ProductId)
                || snapshot.Day < from
                || snapshot.Day > to
                || !MatchesWarehouse(warehouseName, normalizedWarehouse))
            {
                continue;
            }

            var key = (snapshot.ProductId, warehouseName);
            if (!daily.TryGetValue(key, out var byDay))
            {
                byDay = [];
                daily[key] = byDay;
            }

            if (!byDay.TryGetValue(snapshot.Day, out var existing)
                || snapshot.CapturedAt > existing.CapturedAt)
            {
                byDay[snapshot.Day] = new SnapshotValue(snapshot.Quantity, snapshot.CapturedAt);
            }
        }

        var latest = new Dictionary<(Guid ProductId, string Warehouse), SnapshotValue>();
        foreach (var snapshot in facts.LatestSnapshots)
        {
            var warehouseName = snapshot.WarehouseName.Trim();
            if (!selectedProductIds.Contains(snapshot.ProductId)
                || !MatchesWarehouse(warehouseName, normalizedWarehouse))
            {
                continue;
            }

            var key = (snapshot.ProductId, warehouseName);
            if (!latest.TryGetValue(key, out var existing)
                || snapshot.CapturedAt > existing.CapturedAt)
            {
                latest[key] = new SnapshotValue(snapshot.Quantity, snapshot.CapturedAt);
            }
        }

        foreach (var (key, byDay) in daily)
        {
            foreach (var (_, value) in byDay)
            {
                if (!latest.TryGetValue(key, out var existing)
                    || value.CapturedAt > existing.CapturedAt)
                {
                    latest[key] = value;
                }
            }
        }

        var seriesObserved = new bool[days];
        var seriesStock = new int[days];
        var seriesOos = new int[days];
        var warehouseObservedDays = new Dictionary<string, HashSet<DateOnly>>(StringComparer.Ordinal);
        var rows = new List<StockSkuMetrics>();
        var latestCapturedAt = (DateTimeOffset?)null;

        foreach (var product in selectedProducts.Values)
        {
            var productSales = sales[product.Id];
            var productDaily = daily
                .Where(pair => pair.Key.ProductId == product.Id)
                .ToDictionary(pair => pair.Key.Warehouse, pair => pair.Value);
            var productLatest = latest
                .Where(pair => pair.Key.ProductId == product.Id)
                .ToDictionary(pair => pair.Key.Warehouse, pair => pair.Value);
            var productWarehouses = productDaily.Keys
                .Concat(productLatest.Keys)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();
            var hasSnapshot = productWarehouses.Count > 0;
            if (normalizedWarehouse is not null ? !hasSnapshot : !hasSnapshot && !productSales.HasSales)
            {
                continue;
            }

            foreach (var warehouseName in productWarehouses)
            {
                if (!warehouseObservedDays.TryGetValue(warehouseName, out var observed))
                {
                    observed = [];
                    warehouseObservedDays[warehouseName] = observed;
                }

                if (productDaily.TryGetValue(warehouseName, out var byDay))
                {
                    foreach (var day in byDay.Keys)
                    {
                        observed.Add(day);
                    }
                }
            }

            var stockKnown = productLatest.Count > 0;
            var currentStock = productLatest.Values.Sum(value => value.Quantity);
            if (productLatest.Count > 0)
            {
                var productLatestCapturedAt = productLatest.Values.Max(value => value.CapturedAt);
                latestCapturedAt = latestCapturedAt is { } currentLatest
                    && currentLatest >= productLatestCapturedAt
                        ? currentLatest
                        : productLatestCapturedAt;
            }

            var unitCost = costs.Find(product.VendorCode, to);
            var stockValue = 0m;
            var stockUnitsWithoutCost = 0;
            var warehouseBreakdown = new List<StockWarehouseBreakdown>(productWarehouses.Count);
            foreach (var warehouseName in productWarehouses)
            {
                var quantity = productLatest.TryGetValue(warehouseName, out var latestValue)
                    ? latestValue.Quantity
                    : 0;
                if (quantity > 0)
                {
                    if (unitCost is { } cost)
                    {
                        stockValue += cost * quantity;
                    }
                    else
                    {
                        stockUnitsWithoutCost += quantity;
                    }
                }

                var observedDays = 0;
                var oosDays = 0;
                if (productDaily.TryGetValue(warehouseName, out var byDay))
                {
                    observedDays = byDay.Count;
                    oosDays = byDay.Values.Count(value => value.Quantity <= 0);
                }

                warehouseBreakdown.Add(new StockWarehouseBreakdown(
                    warehouseName,
                    quantity,
                    oosDays,
                    observedDays));
            }

            var skuObservedDays = 0;
            var skuOosDays = 0;
            var stockTotalSum = 0m;
            for (var offset = 0; offset < days; offset++)
            {
                var day = from.AddDays(offset);
                var observed = false;
                var dayStock = 0;
                foreach (var byDay in productDaily.Values)
                {
                    if (byDay.TryGetValue(day, out var value))
                    {
                        observed = true;
                        dayStock += value.Quantity;
                    }
                }

                if (!observed)
                {
                    continue;
                }

                skuObservedDays++;
                stockTotalSum += dayStock;
                seriesObserved[offset] = true;
                seriesStock[offset] += dayStock;
                if (dayStock <= 0)
                {
                    skuOosDays++;
                    seriesOos[offset]++;
                }
            }

            var gmvBought = MetricMath.Round(productSales.GmvBought);
            var cogs = MetricMath.Round(productSales.Cogs);
            var avgDailySalesRaw = Math.Max(0, productSales.UnitsBought) / (decimal)days;
            var daysOfCover = stockKnown && avgDailySalesRaw > 0m
                ? MetricMath.Round(currentStock / avgDailySalesRaw)
                : (decimal?)null;
            var turnoverDays = skuObservedDays > 0 && avgDailySalesRaw > 0m
                ? MetricMath.Round(stockTotalSum / skuObservedDays / avgDailySalesRaw)
                : (decimal?)null;
            var lostSalesUnitsRaw = skuOosDays * avgDailySalesRaw;
            var averageSalePrice = productSales.UnitsBought > 0
                ? productSales.GmvBought / productSales.UnitsBought
                : 0m;
            var lostSalesEstimate = averageSalePrice > 0m
                ? MetricMath.Round(lostSalesUnitsRaw * averageSalePrice)
                : 0m;

            rows.Add(new StockSkuMetrics(
                product.Id,
                product.Marketplace,
                product.VendorCode,
                product.Title,
                NullIfBlank(product.Category),
                stockKnown,
                currentStock,
                daysOfCover,
                turnoverDays,
                MetricMath.Round(avgDailySalesRaw),
                skuOosDays,
                skuObservedDays,
                MetricMath.Round(lostSalesUnitsRaw),
                lostSalesEstimate,
                gmvBought,
                cogs,
                MetricMath.Round(stockValue),
                stockUnitsWithoutCost,
                stockUnitsWithoutCost == 0,
                warehouseBreakdown));
        }

        rows = rows
            .OrderBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductId)
            .ToList();
        var series = new List<StockDailyPoint>(days);
        for (var offset = 0; offset < days; offset++)
        {
            series.Add(new StockDailyPoint(
                from.AddDays(offset),
                seriesObserved[offset],
                seriesObserved[offset] ? seriesStock[offset] : null,
                seriesObserved[offset] ? seriesOos[offset] : null));
        }

        var byWarehouse = rows
            .SelectMany(row => row.Warehouses)
            .GroupBy(item => item.WarehouseName, StringComparer.Ordinal)
            .Select(group => new StockWarehouseSummary(
                group.Key,
                group.Sum(item => item.Quantity),
                group.Count(),
                group.Count(item => item.Quantity <= 0),
                group.Sum(item => item.OosDays),
                warehouseObservedDays.TryGetValue(group.Key, out var observed)
                    ? observed.Count
                    : 0))
            .OrderBy(item => item.WarehouseName, StringComparer.Ordinal)
            .ToList();

        return new StocksMetricsResult(
            from,
            to,
            marketplace,
            normalizedCategory,
            normalizedSku,
            normalizedWarehouse,
            rows.Sum(row => row.CurrentStock),
            MetricMath.Round(rows.Sum(row => row.StockValue)),
            rows.Sum(row => row.StockUnitsWithoutCost),
            rows.Count,
            rows.Count(row => row.StockKnown && row.CurrentStock <= 0),
            rows.Sum(row => row.OosDays),
            MetricMath.Round(rows.Sum(row => row.LostSalesUnits)),
            MetricMath.Round(rows.Sum(row => row.LostSalesEstimate)),
            seriesObserved.Count(value => value),
            latestCapturedAt,
            categories,
            warehouses,
            series,
            byWarehouse,
            rows);
    }

    private static bool MatchesCategory(string? productCategory, string? category)
        => category is null
            || string.Equals(NormalizeFilter(productCategory), category, StringComparison.OrdinalIgnoreCase);

    private static bool MatchesSku(string? productSku, string? sku)
        => sku is null
            || string.Equals(NormalizeFilter(productSku), sku, StringComparison.OrdinalIgnoreCase);

    private static bool MatchesWarehouse(string warehouseName, string? warehouse)
        => warehouse is null || string.Equals(warehouseName, warehouse, StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeFilter(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private readonly record struct SnapshotValue(int Quantity, DateTimeOffset CapturedAt);

    private sealed class SalesAccumulator
    {
        public decimal GmvBought { get; private set; }

        public decimal Cogs { get; private set; }

        public int UnitsBought { get; private set; }

        public bool HasSales { get; private set; }

        public void Add(StocksSaleFact line, decimal? unitCost)
        {
            HasSales = true;
            GmvBought += line.FinishedPrice;
            UnitsBought += line.Quantity;
            if (unitCost is { } cost)
            {
                Cogs += cost * line.Quantity;
            }
        }
    }
}
