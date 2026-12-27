using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.UnitTests.Metrics;

public sealed class AdsMetricsCalculatorTests
{
    private static readonly DateOnly From = new(2024, 3, 1);
    private static readonly DateOnly To = new(2024, 3, 2);
    private static readonly DateOnly PreviousFrom = new(2024, 2, 28);
    private static readonly DateOnly PreviousTo = new(2024, 2, 29);

    [Fact]
    public void Calculate_ComputesTotalsCampaignsSkuAndPreviousPeriod()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var (ads, metrics) = BuildFacts(p1, p2, p3);

        var result = AdsMetricsCalculator.Calculate(
            ads,
            metrics.SaleLines,
            metrics.Products,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            marketplace: null,
            category: null,
            sku: null,
            campaign: null);

        Assert.Equal(1800m, result.GmvBought);
        Assert.Equal(1000m, result.PreviousGmvBought);
        Assert.Equal(3400, result.Current.Impressions);
        Assert.Equal(98, result.Current.Clicks);
        Assert.Equal(440m, result.Current.Spend);
        Assert.Equal(1450m, result.Current.AttributedRevenue);
        Assert.Equal(12, result.Current.Orders);
        Assert.Equal(2.88m, result.Current.CtrPercent);
        Assert.Equal(4.49m, result.Current.Cpc);
        Assert.Equal(24.44m, result.Current.DrrPercent);
        Assert.Equal(3.30m, result.Current.Roas);

        Assert.Equal(1400, result.Previous.Impressions);
        Assert.Equal(46, result.Previous.Clicks);
        Assert.Equal(180m, result.Previous.Spend);
        Assert.Equal(700m, result.Previous.AttributedRevenue);
        Assert.Equal(6, result.Previous.Orders);
        Assert.Equal(3.29m, result.Previous.CtrPercent);
        Assert.Equal(3.91m, result.Previous.Cpc);
        Assert.Equal(18.00m, result.Previous.DrrPercent);
        Assert.Equal(3.89m, result.Previous.Roas);

        Assert.Equal(["Кепки", "Футболки"], result.Categories);
        Assert.Equal(3, result.Campaigns.Count);

        Assert.Equal(2, result.Series.Count);
        Assert.Equal(new AdDailyPoint(From, 350m, 1200m, 80, 2500, 10), result.Series[0]);
        Assert.Equal(new AdDailyPoint(To, 90m, 250m, 18, 900, 2), result.Series[1]);

        Assert.Equal(3, result.ByCampaign.Count);
        var wbSearch = result.ByCampaign[0];
        Assert.Equal("camp-1", wbSearch.CampaignId);
        Assert.Equal("WB Поиск", wbSearch.CampaignName);
        Assert.Equal(Marketplace.Wb, wbSearch.Marketplace);
        Assert.Equal(2, wbSearch.SkuCount);
        Assert.Equal(2000, wbSearch.Impressions);
        Assert.Equal(40, wbSearch.Clicks);
        Assert.Equal(200m, wbSearch.Spend);
        Assert.Equal(850m, wbSearch.AttributedRevenue);
        Assert.Equal(8, wbSearch.Orders);
        Assert.Equal(2.00m, wbSearch.CtrPercent);
        Assert.Equal(5.00m, wbSearch.Cpc);
        Assert.Equal(23.53m, wbSearch.DrrPercent);
        Assert.Equal(4.25m, wbSearch.Roas);

        var ozon = result.ByCampaign[1];
        Assert.Equal("camp-o1", ozon.CampaignId);
        Assert.Equal(Marketplace.Ozon, ozon.Marketplace);
        Assert.Equal(1, ozon.SkuCount);
        Assert.Equal(5.00m, ozon.CtrPercent);
        Assert.Equal(4.00m, ozon.Cpc);
        Assert.Equal(33.33m, ozon.DrrPercent);
        Assert.Equal(3.00m, ozon.Roas);

        var wbAuto = result.ByCampaign[2];
        Assert.Equal("camp-2", wbAuto.CampaignId);
        Assert.Equal(0, wbAuto.SkuCount);
        Assert.Equal(40m, wbAuto.Spend);
        Assert.Equal(0m, wbAuto.AttributedRevenue);
        Assert.Null(wbAuto.DrrPercent);
        Assert.Equal(0m, wbAuto.Roas);

        var skuRows = result.BySku;
        Assert.Equal(3, skuRows.Count);
        Assert.Equal(p3, skuRows[0].ProductId);
        Assert.Equal(5.00m, skuRows[0].CtrPercent);
        Assert.Equal(33.33m, skuRows[0].DrrPercent);
        Assert.Equal(3.00m, skuRows[0].Roas);
        Assert.Equal(p1, skuRows[1].ProductId);
        Assert.Equal(2.00m, skuRows[1].CtrPercent);
        Assert.Equal(5.00m, skuRows[1].Cpc);
        Assert.Equal(20.00m, skuRows[1].DrrPercent);
        Assert.Equal(5.00m, skuRows[1].Roas);
        Assert.Equal(p2, skuRows[2].ProductId);
        Assert.Equal(50.00m, skuRows[2].DrrPercent);
        Assert.Equal(2.00m, skuRows[2].Roas);
    }

    [Fact]
    public void Calculate_AppliesMarketplaceCategorySkuAndCampaignFilters()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var (ads, metrics) = BuildFacts(p1, p2, p3);

        var wb = AdsMetricsCalculator.Calculate(
            ads,
            metrics.SaleLines,
            metrics.Products,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            Marketplace.Wb,
            category: null,
            sku: null,
            campaign: null);
        Assert.Equal(2400, wb.Current.Impressions);
        Assert.Equal(48, wb.Current.Clicks);
        Assert.Equal(240m, wb.Current.Spend);
        Assert.Equal(850m, wb.Current.AttributedRevenue);
        Assert.Equal(8, wb.Current.Orders);
        Assert.Equal(2.00m, wb.Current.CtrPercent);
        Assert.Equal(5.00m, wb.Current.Cpc);
        Assert.Equal(18.46m, wb.Current.DrrPercent);
        Assert.Equal(3.54m, wb.Current.Roas);
        Assert.Equal(1300m, wb.GmvBought);
        Assert.Equal(["Кепки", "Футболки"], wb.Categories);
        Assert.Equal(2, wb.Campaigns.Count);

        var category = AdsMetricsCalculator.Calculate(
            ads,
            metrics.SaleLines,
            metrics.Products,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            marketplace: null,
            category: "Футболки",
            sku: null,
            campaign: null);
        Assert.Equal(2500, category.Current.Impressions);
        Assert.Equal(80, category.Current.Clicks);
        Assert.Equal(350m, category.Current.Spend);
        Assert.Equal(1350m, category.Current.AttributedRevenue);
        Assert.Equal(11, category.Current.Orders);
        Assert.Equal(23.33m, category.Current.DrrPercent);
        Assert.Equal(1500m, category.GmvBought);
        Assert.Equal([p3, p1], category.BySku.Select(row => row.ProductId).ToArray());

        var sku = AdsMetricsCalculator.Calculate(
            ads,
            metrics.SaleLines,
            metrics.Products,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            marketplace: null,
            category: null,
            sku: "sku-a",
            campaign: null);
        Assert.Equal(1500, sku.Current.Impressions);
        Assert.Equal(150m, sku.Current.Spend);
        Assert.Equal(750m, sku.Current.AttributedRevenue);
        Assert.Equal(15.00m, sku.Current.DrrPercent);
        Assert.Equal(5.00m, sku.Current.Roas);
        var onlySku = Assert.Single(sku.BySku);
        Assert.Equal(p1, onlySku.ProductId);
        Assert.Single(sku.ByCampaign);
        Assert.Equal("camp-1", sku.ByCampaign[0].CampaignId);
        Assert.Equal(3, sku.Campaigns.Count);

        var campaign = AdsMetricsCalculator.Calculate(
            ads,
            metrics.SaleLines,
            metrics.Products,
            From,
            To,
            PreviousFrom,
            PreviousTo,
            marketplace: null,
            category: null,
            sku: null,
            campaign: "camp-1");
        Assert.Equal(2000, campaign.Current.Impressions);
        Assert.Equal(200m, campaign.Current.Spend);
        Assert.Equal(850m, campaign.Current.AttributedRevenue);
        Assert.Equal(11.11m, campaign.Current.DrrPercent);
        Assert.Equal(4.25m, campaign.Current.Roas);
        Assert.Single(campaign.ByCampaign);
        Assert.Equal(2, campaign.BySku.Count);
        Assert.Equal(1800m, campaign.GmvBought);
    }

    [Fact]
    public void Calculate_EmptyFacts_ReturnsZeroTotalsAndNullRates()
    {
        var result = AdsMetricsCalculator.Calculate(
            new AdsFacts([]),
            [],
            [],
            From,
            To,
            PreviousFrom,
            PreviousTo,
            marketplace: null,
            category: null,
            sku: null,
            campaign: null);

        Assert.Equal(0, result.Current.Impressions);
        Assert.Equal(0m, result.Current.Spend);
        Assert.Null(result.Current.CtrPercent);
        Assert.Null(result.Current.Cpc);
        Assert.Null(result.Current.DrrPercent);
        Assert.Null(result.Current.Roas);
        Assert.Equal(0m, result.GmvBought);
        Assert.Empty(result.ByCampaign);
        Assert.Empty(result.BySku);
        Assert.Empty(result.Categories);
        Assert.Empty(result.Campaigns);
        Assert.Equal(2, result.Series.Count);
        Assert.All(result.Series, point =>
        {
            Assert.Equal(0m, point.Spend);
            Assert.Equal(0m, point.AttributedRevenue);
        });
    }

    private static (AdsFacts Ads, MetricsFacts Metrics) BuildFacts(Guid p1, Guid p2, Guid p3)
    {
        AdStatFact[] rows =
        [
            new(From, Marketplace.Wb, "camp-1", "WB Поиск", p1, "SKU-A", "Футболка", "Футболки", 1000, 20, 100m, 500m, 5),
            new(To, Marketplace.Wb, "camp-1", "WB Поиск", p1, "SKU-A", "Футболка", "Футболки", 500, 10, 50m, 250m, 2),
            new(From, Marketplace.Wb, "camp-1", "WB Поиск", p2, "SKU-B", "Кепка", "Кепки", 500, 10, 50m, 100m, 1),
            new(To, Marketplace.Wb, "camp-2", "WB Авто", null, null, null, null, 400, 8, 40m, 0m, 0),
            new(From, Marketplace.Ozon, "camp-o1", "Ozon Performance", p3, "SKU-C", "Худи", "Футболки", 1000, 50, 200m, 600m, 4),
            new(PreviousFrom, Marketplace.Wb, "camp-1", "WB Поиск", p1, "SKU-A", "Футболка", "Футболки", 800, 16, 80m, 400m, 4),
            new(PreviousFrom, Marketplace.Ozon, "camp-o1", "Ozon Performance", p3, "SKU-C", "Худи", "Футболки", 600, 30, 100m, 300m, 2),
        ];

        ProductFact[] products =
        [
            new(p1, Marketplace.Wb, "wb-1", "SKU-A", "Футболка", "Футболки"),
            new(p2, Marketplace.Wb, "wb-2", "SKU-B", "Кепка", "Кепки"),
            new(p3, Marketplace.Ozon, "oz-3", "SKU-C", "Худи", "Футболки"),
        ];

        SaleLineFact[] sales =
        [
            new(Utc(2024, 3, 1, 10), 1000m, 1, false, Marketplace.Wb, p1, "SKU-A"),
            new(Utc(2024, 3, 1, 10), 300m, 1, false, Marketplace.Wb, p2, "SKU-B"),
            new(Utc(2024, 3, 2, 10), 500m, 1, false, Marketplace.Ozon, p3, "SKU-C"),
            new(Utc(2024, 2, 28, 10), 600m, 1, false, Marketplace.Wb, p1, "SKU-A"),
            new(Utc(2024, 2, 29, 10), 400m, 1, false, Marketplace.Ozon, p3, "SKU-C"),
        ];

        return (
            new AdsFacts(rows),
            new MetricsFacts([], sales, products, []));
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour)
        => new(year, month, day, hour, 0, 0, TimeSpan.Zero);
}
