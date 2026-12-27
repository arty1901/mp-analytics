using MpAnalytics.Api.Sync;
using MpAnalytics.Contracts.Dashboard;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Api.Dashboard;

internal static class DashboardAnalyticsResponseMapper
{
    public static AssortmentResponse ToResponse(AssortmentMetricsResult result)
        => new(
            result.From,
            result.To,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            result.AbcThresholdA,
            result.AbcThresholdB,
            result.XyzThresholdX,
            result.XyzThresholdY,
            result.ProductCount,
            result.GmvBought,
            result.Cogs,
            result.GrossProfit,
            result.GrossMarginPercent,
            result.UnitsWithoutCost,
            result.CogsComplete,
            new AbcCountsResponse(
                result.AbcRevenueCounts.A,
                result.AbcRevenueCounts.B,
                result.AbcRevenueCounts.C),
            new AbcCountsResponse(
                result.AbcProfitCounts.A,
                result.AbcProfitCounts.B,
                result.AbcProfitCounts.C),
            new XyzCountsResponse(
                result.XyzCounts.X,
                result.XyzCounts.Y,
                result.XyzCounts.Z),
            result.DeadStockCount,
            result.NewCount,
            result.Categories,
            result.Series
                .Select(point => new AssortmentDailyResponse(
                    point.Date,
                    point.GmvBought,
                    point.GrossProfit,
                    point.UnitsBought))
                .ToList(),
            result.BySku
                .Select(row => new AssortmentSkuResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.Title,
                    row.Category,
                    row.GmvBought,
                    row.Cogs,
                    row.GrossProfit,
                    row.GrossMarginPercent,
                    row.GmvSharePercent,
                    row.GrossProfitSharePercent,
                    row.UnitsBought,
                    row.UnitsWithoutCost,
                    row.CogsComplete,
                    row.AbcRevenue.ToString(),
                    row.AbcProfit.ToString(),
                    row.Xyz.ToString(),
                    row.CoefficientOfVariationPercent,
                    row.LatestStock,
                    row.DeadStock,
                    row.IsNew))
                .ToList());

    public static StocksResponse ToResponse(StocksMetricsResult result)
        => new(
            result.From,
            result.To,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            result.Warehouse,
            result.TotalStockUnits,
            result.TotalStockValue,
            result.StockUnitsWithoutCost,
            result.SkuCount,
            result.ZeroStockSkuCount,
            result.TotalOosDays,
            result.LostSalesUnits,
            result.LostSalesEstimate,
            result.ObservedDays,
            result.LatestCapturedAt,
            result.Categories,
            result.Warehouses,
            result.Series
                .Select(point => new StockDailyResponse(
                    point.Date,
                    point.Observed,
                    point.StockUnits,
                    point.OosSkuCount))
                .ToList(),
            result.ByWarehouse
                .Select(item => new StockWarehouseSummaryResponse(
                    item.WarehouseName,
                    item.StockUnits,
                    item.SkuCount,
                    item.ZeroStockSkuCount,
                    item.OosDays,
                    item.ObservedDays))
                .ToList(),
            result.BySku
                .Select(row => new StockSkuResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.Title,
                    row.Category,
                    row.StockKnown,
                    row.CurrentStock,
                    row.DaysOfCover,
                    row.TurnoverDays,
                    row.AvgDailySales,
                    row.OosDays,
                    row.ObservedDays,
                    row.LostSalesUnits,
                    row.LostSalesEstimate,
                    row.GmvBought,
                    row.Cogs,
                    row.StockValue,
                    row.StockUnitsWithoutCost,
                    row.CogsComplete,
                    row.Warehouses
                        .Select(warehouse => new StockWarehouseBreakdownResponse(
                            warehouse.WarehouseName,
                            warehouse.Quantity,
                            warehouse.OosDays,
                            warehouse.ObservedDays))
                        .ToList()))
                .ToList());

    public static AdsResponse ToResponse(AdsMetricsResult result)
        => new(
            result.From,
            result.To,
            result.PreviousFrom,
            result.PreviousTo,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            result.Campaign,
            ToResponse(result.Current),
            ToResponse(result.Previous),
            result.GmvBought,
            result.PreviousGmvBought,
            result.Categories,
            result.Campaigns
                .Select(option => new AdCampaignOptionResponse(
                    SyncResponseMapper.ToApiValue(option.Marketplace),
                    option.CampaignId,
                    option.CampaignName))
                .ToList(),
            result.Series
                .Select(point => new AdDailyResponse(
                    point.Date,
                    point.Spend,
                    point.AttributedRevenue,
                    point.Clicks,
                    point.Impressions,
                    point.Orders))
                .ToList(),
            result.ByCampaign
                .Select(row => new AdCampaignResponse(
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.CampaignId,
                    row.CampaignName,
                    row.SkuCount,
                    row.Impressions,
                    row.Clicks,
                    row.Spend,
                    row.AttributedRevenue,
                    row.Orders,
                    row.CtrPercent,
                    row.Cpc,
                    row.DrrPercent,
                    row.Roas))
                .ToList(),
            result.BySku
                .Select(row => new AdSkuResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.Title,
                    row.Impressions,
                    row.Clicks,
                    row.Spend,
                    row.AttributedRevenue,
                    row.Orders,
                    row.CtrPercent,
                    row.Cpc,
                    row.DrrPercent,
                    row.Roas))
                .ToList());

    private static AdsTotalsResponse ToResponse(AdsTotals totals)
        => new(
            totals.Impressions,
            totals.Clicks,
            totals.Spend,
            totals.AttributedRevenue,
            totals.Orders,
            totals.CtrPercent,
            totals.Cpc,
            totals.DrrPercent,
            totals.Roas);

    private static string? MapMarketplace(Core.Accounts.Marketplace? marketplace)
        => marketplace is { } value ? SyncResponseMapper.ToApiValue(value) : null;
}
