using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public static class AdsMetricsCalculator
{
    public static AdsMetricsResult Calculate(
        AdsFacts facts,
        IReadOnlyList<SaleLineFact> saleLines,
        IReadOnlyList<ProductFact> products,
        DateOnly from,
        DateOnly to,
        DateOnly previousFrom,
        DateOnly previousTo,
        Marketplace? marketplace,
        string? category,
        string? sku,
        string? campaign)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(saleLines);
        ArgumentNullException.ThrowIfNull(products);

        var normalizedCategory = NormalizeFilter(category);
        var normalizedSku = NormalizeFilter(sku);
        var normalizedCampaign = NormalizeFilter(campaign);
        var days = to.DayNumber - from.DayNumber + 1;
        var currentPeriodRows = facts.Rows
            .Where(row => row.Date >= from
                && row.Date <= to
                && (marketplace is null || row.Marketplace == marketplace))
            .ToList();
        var categories = currentPeriodRows
            .Select(row => NormalizeFilter(row.Category))
            .Where(value => value is not null)
            .Select(value => value!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();
        var campaignOptions = currentPeriodRows
            .GroupBy(row => (row.Marketplace, row.CampaignExternalId))
            .Select(group => new AdCampaignOption(
                group.Key.Marketplace,
                group.Key.CampaignExternalId,
                group.Select(row => row.CampaignName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))))
            .OrderBy(option => option.Marketplace)
            .ThenBy(option => option.CampaignId, StringComparer.Ordinal)
            .ToList();

        var current = new TotalsAccumulator();
        var previous = new TotalsAccumulator();
        var series = new List<DailyAccumulator>(days);
        for (var offset = 0; offset < days; offset++)
        {
            series.Add(new DailyAccumulator(from.AddDays(offset)));
        }

        var byCampaign = new Dictionary<(Marketplace Marketplace, string CampaignId), CampaignAccumulator>();
        var bySku = new Dictionary<Guid, SkuAccumulator>();
        foreach (var row in facts.Rows)
        {
            if (marketplace is not null && row.Marketplace != marketplace)
            {
                continue;
            }

            if (!MatchesScope(row, normalizedCategory, normalizedSku, normalizedCampaign))
            {
                continue;
            }

            if (row.Date >= from && row.Date <= to)
            {
                current.Add(row);
                var offset = row.Date.DayNumber - from.DayNumber;
                if (offset >= 0 && offset < series.Count)
                {
                    series[offset].Add(row);
                }

                var campaignKey = (row.Marketplace, row.CampaignExternalId);
                if (!byCampaign.TryGetValue(campaignKey, out var campaignAccumulator))
                {
                    campaignAccumulator = new CampaignAccumulator(row.CampaignName);
                    byCampaign[campaignKey] = campaignAccumulator;
                }

                campaignAccumulator.Add(row);
                if (row.ProductId is { } productId)
                {
                    if (!bySku.TryGetValue(productId, out var skuAccumulator))
                    {
                        skuAccumulator = new SkuAccumulator(
                            productId,
                            row.Marketplace,
                            row.VendorCode,
                            row.Title);
                        bySku[productId] = skuAccumulator;
                    }

                    skuAccumulator.Add(row);
                }
            }
            else if (row.Date >= previousFrom && row.Date <= previousTo)
            {
                previous.Add(row);
            }
        }

        var productMap = products
            .GroupBy(product => product.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var gmvBought = 0m;
        var previousGmvBought = 0m;
        foreach (var line in saleLines)
        {
            if (!MatchesSaleScope(line, productMap, marketplace, normalizedCategory, normalizedSku))
            {
                continue;
            }

            var day = MoscowTime.ToDate(line.SoldAt);
            if (day >= from && day <= to)
            {
                gmvBought += line.FinishedPrice;
            }
            else if (day >= previousFrom && day <= previousTo)
            {
                previousGmvBought += line.FinishedPrice;
            }
        }

        var roundedGmvBought = MetricMath.Round(gmvBought);
        var roundedPreviousGmvBought = MetricMath.Round(previousGmvBought);
        var campaignRows = byCampaign
            .Select(pair => pair.Value.Build(pair.Key.Marketplace, pair.Key.CampaignId))
            .OrderByDescending(row => row.Spend)
            .ThenByDescending(row => row.AttributedRevenue)
            .ThenBy(row => row.CampaignId, StringComparer.Ordinal)
            .ThenBy(row => row.Marketplace)
            .ToList();
        var skuRows = bySku.Values
            .Select(accumulator => accumulator.Build())
            .OrderByDescending(row => row.Spend)
            .ThenByDescending(row => row.AttributedRevenue)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(row => row.ProductId)
            .ToList();
        var seriesPoints = series
            .Select(accumulator => accumulator.Build())
            .ToList();

        return new AdsMetricsResult(
            from,
            to,
            previousFrom,
            previousTo,
            marketplace,
            normalizedCategory,
            normalizedSku,
            normalizedCampaign,
            current.Build(roundedGmvBought),
            previous.Build(roundedPreviousGmvBought),
            roundedGmvBought,
            roundedPreviousGmvBought,
            categories,
            campaignOptions,
            seriesPoints,
            campaignRows,
            skuRows);
    }

    private static bool MatchesScope(
        AdStatFact row,
        string? category,
        string? sku,
        string? campaign)
    {
        if (campaign is not null
            && !string.Equals(
                row.CampaignExternalId.Trim(),
                campaign,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (category is not null
            && !string.Equals(
                NormalizeFilter(row.Category),
                category,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (sku is not null
            && !string.Equals(
                NormalizeFilter(row.VendorCode),
                sku,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private static bool MatchesSaleScope(
        SaleLineFact line,
        Dictionary<Guid, ProductFact> products,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        if (marketplace is not null && line.Marketplace != marketplace)
        {
            return false;
        }

        products.TryGetValue(line.ProductId, out var product);
        if (category is not null
            && !string.Equals(
                NormalizeFilter(product?.Category),
                category,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var vendorCode = product?.VendorCode ?? line.VendorCode;
        if (sku is not null
            && !string.Equals(
                NormalizeFilter(vendorCode),
                sku,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private static string? NormalizeFilter(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed class TotalsAccumulator
    {
        private int impressions;
        private int clicks;
        private decimal spend;
        private decimal attributedRevenue;
        private int orders;

        public void Add(AdStatFact row)
        {
            impressions += row.Impressions;
            clicks += row.Clicks;
            spend += row.Spend;
            attributedRevenue += row.AttributedRevenue;
            orders += row.Orders;
        }

        public AdsTotals Build(decimal gmvBought)
        {
            var roundedSpend = MetricMath.Round(spend);
            var roundedRevenue = MetricMath.Round(attributedRevenue);
            return new AdsTotals(
                impressions,
                clicks,
                roundedSpend,
                roundedRevenue,
                orders,
                impressions > 0 ? MetricMath.Round(clicks / (decimal)impressions * 100m) : null,
                MetricMath.Divide(roundedSpend, clicks),
                MetricMath.Percent(roundedSpend, gmvBought),
                MetricMath.Divide(roundedRevenue, roundedSpend));
        }
    }

    private sealed class DailyAccumulator(DateOnly date)
    {
        private decimal spend;
        private decimal attributedRevenue;
        private int clicks;
        private int impressions;
        private int orders;

        public void Add(AdStatFact row)
        {
            spend += row.Spend;
            attributedRevenue += row.AttributedRevenue;
            clicks += row.Clicks;
            impressions += row.Impressions;
            orders += row.Orders;
        }

        public AdDailyPoint Build()
            => new(
                date,
                MetricMath.Round(spend),
                MetricMath.Round(attributedRevenue),
                clicks,
                impressions,
                orders);
    }

    private sealed class CampaignAccumulator(string? campaignName)
    {
        private readonly HashSet<Guid> productIds = [];
        private int impressions;
        private int clicks;
        private decimal spend;
        private decimal attributedRevenue;
        private int orders;

        public void Add(AdStatFact row)
        {
            if (row.ProductId is { } productId)
            {
                productIds.Add(productId);
            }

            impressions += row.Impressions;
            clicks += row.Clicks;
            spend += row.Spend;
            attributedRevenue += row.AttributedRevenue;
            orders += row.Orders;
        }

        public AdCampaignMetrics Build(Marketplace marketplace, string campaignId)
        {
            var roundedSpend = MetricMath.Round(spend);
            var roundedRevenue = MetricMath.Round(attributedRevenue);
            return new AdCampaignMetrics(
                marketplace,
                campaignId,
                string.IsNullOrWhiteSpace(campaignName) ? null : campaignName.Trim(),
                productIds.Count,
                impressions,
                clicks,
                roundedSpend,
                roundedRevenue,
                orders,
                impressions > 0 ? MetricMath.Round(clicks / (decimal)impressions * 100m) : null,
                MetricMath.Divide(roundedSpend, clicks),
                MetricMath.Percent(roundedSpend, roundedRevenue),
                MetricMath.Divide(roundedRevenue, roundedSpend));
        }
    }

    private sealed class SkuAccumulator(
        Guid productId,
        Marketplace marketplace,
        string? vendorCode,
        string? title)
    {
        private int impressions;
        private int clicks;
        private decimal spend;
        private decimal attributedRevenue;
        private int orders;

        public void Add(AdStatFact row)
        {
            impressions += row.Impressions;
            clicks += row.Clicks;
            spend += row.Spend;
            attributedRevenue += row.AttributedRevenue;
            orders += row.Orders;
        }

        public AdSkuMetrics Build()
        {
            var roundedSpend = MetricMath.Round(spend);
            var roundedRevenue = MetricMath.Round(attributedRevenue);
            return new AdSkuMetrics(
                productId,
                marketplace,
                vendorCode,
                title,
                impressions,
                clicks,
                roundedSpend,
                roundedRevenue,
                orders,
                impressions > 0 ? MetricMath.Round(clicks / (decimal)impressions * 100m) : null,
                MetricMath.Divide(roundedSpend, clicks),
                MetricMath.Percent(roundedSpend, roundedRevenue),
                MetricMath.Divide(roundedRevenue, roundedSpend));
        }
    }
}
