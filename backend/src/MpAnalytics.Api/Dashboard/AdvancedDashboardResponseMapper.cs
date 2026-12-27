using MpAnalytics.Api.Sync;
using MpAnalytics.Contracts.Dashboard;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;

namespace MpAnalytics.Api.Dashboard;

internal static class AdvancedDashboardResponseMapper
{
    public static FunnelResponse ToResponse(FunnelMetricsResult result)
        => new(
            result.From,
            result.To,
            result.PreviousFrom,
            result.PreviousTo,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            ToResponse(result.Current),
            ToResponse(result.Previous),
            result.Categories,
            result.Series
                .Select(point => new FunnelDailyResponse(
                    point.Date,
                    point.Views,
                    point.AddToCart,
                    point.Orders,
                    point.Buyouts))
                .ToList(),
            result.BySku
                .Select(row => new FunnelSkuResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.ProductExternalId,
                    row.VendorCode,
                    row.Title,
                    row.Category,
                    ToResponse(row.Metrics)))
                .ToList());

    public static ReviewsResponse ToResponse(ReviewsMetricsResult result)
        => new(
            result.From,
            result.To,
            result.PreviousFrom,
            result.PreviousTo,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            ToResponse(result.Current),
            ToResponse(result.Previous),
            new RatingDistributionResponse(
                result.Distribution.Five,
                result.Distribution.Four,
                result.Distribution.Three,
                result.Distribution.Two,
                result.Distribution.One),
            result.Categories,
            result.Themes
                .Select(theme => new ReviewThemeResponse(
                    theme.Theme,
                    theme.Label,
                    theme.Kind,
                    theme.Count,
                    theme.SharePercent))
                .ToList(),
            result.Series
                .Select(point => new ReviewDailyResponse(
                    point.Date,
                    point.ReviewCount,
                    point.AverageRating,
                    point.NegativeCount,
                    point.QuestionCount))
                .ToList(),
            result.RecentSamples
                .Select(sample => new ReviewSampleResponse(
                    SyncResponseMapper.ToApiValue(sample.Marketplace),
                    sample.VendorCode,
                    sample.ProductTitle,
                    sample.Rating,
                    sample.Snippet,
                    sample.CreatedAt,
                    sample.Responded))
                .ToList(),
            result.BySku
                .Select(row => new ReviewsSkuResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.Title,
                    row.Category,
                    row.ReviewCount,
                    row.AverageRating,
                    row.PositiveCount,
                    row.NegativeCount,
                    row.ResponseRatePercent,
                    row.QuestionCount,
                    row.AnsweredQuestionCount))
                .ToList());

    public static SearchResponse ToResponse(SearchMetricsResult result)
        => new(
            result.From,
            result.To,
            result.PreviousFrom,
            result.PreviousTo,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            ToResponse(result.Current),
            ToResponse(result.Previous),
            result.Categories,
            result.Series
                .Select(point => new SearchDailyResponse(
                    point.Date,
                    point.Impressions,
                    point.Clicks,
                    point.Orders,
                    point.Revenue))
                .ToList(),
            result.TopQueries
                .Select(row => new SearchQueryRowResponse(
                    row.QueryText,
                    row.Impressions,
                    row.Clicks,
                    row.Orders,
                    row.Revenue,
                    row.CtrPercent,
                    row.ClickToOrderPercent,
                    row.AveragePosition))
                .ToList(),
            result.BySku
                .Select(row => new SearchSkuResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.Title,
                    row.Category,
                    ToResponse(row.Metrics)))
                .ToList());

    public static FinanceResponse ToResponse(FinanceMetricsResult result)
        => new(
            result.From,
            result.To,
            result.PreviousFrom,
            result.PreviousTo,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            ToResponse(result.Current),
            ToResponse(result.Previous),
            ToResponse(result.Reconciliation),
            ToResponse(result.PreviousReconciliation),
            result.Categories,
            result.Series
                .Select(point => new FinanceDailyResponse(
                    point.Date,
                    point.Revenue,
                    point.TotalDeductions,
                    point.NetRevenue,
                    point.Cogs,
                    point.Ads,
                    point.ContributionMargin,
                    point.OperationsCount))
                .ToList(),
            result.ByOperationType
                .Select(row => new FinanceOperationTypeResponse(
                    row.OperationType,
                    row.Label,
                    row.Count,
                    row.Amount))
                .ToList(),
            result.BySku
                .Select(row => new FinanceSkuResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.ProductExternalId,
                    row.Title,
                    row.Category,
                    row.Revenue,
                    row.SalesRevenue,
                    row.Commission,
                    row.Logistics,
                    row.Storage,
                    row.Acquiring,
                    row.Penalties,
                    row.Deductions,
                    row.OtherDeductions,
                    row.TotalDeductions,
                    row.NetRevenue,
                    row.Cogs,
                    row.Ads,
                    row.ContributionMargin,
                    row.ContributionMarginPercent,
                    row.UnitsBought,
                    row.UnitsWithoutCost,
                    row.ContributionPerUnit))
                .ToList(),
            result.Operations
                .Select(row => new FinanceOperationResponse(
                    row.OperationDate,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.OperationType,
                    row.OperationTypeLabel,
                    row.OrderNumber,
                    row.VendorCode,
                    row.Amount))
                .ToList());

    public static SuppliesResponse ToResponse(SuppliesMetricsResult result)
        => new(
            result.From,
            result.To,
            result.PreviousFrom,
            result.PreviousTo,
            MapMarketplace(result.Marketplace),
            result.Warehouse,
            ToResponse(result.Current),
            ToResponse(result.Previous),
            result.Warehouses,
            result.Series
                .Select(point => new SupplyDailyResponse(
                    point.Date,
                    point.SupplyCount,
                    point.PlannedUnits,
                    point.AcceptedUnits,
                    point.RejectedUnits))
                .ToList(),
            result.ByStatus
                .Select(row => new SupplyStatusResponse(
                    row.Status,
                    row.Label,
                    row.Count,
                    row.PlannedUnits,
                    row.AcceptedUnits,
                    row.RejectedUnits))
                .ToList(),
            result.ByWarehouse
                .Select(row => new SupplyWarehouseResponse(
                    row.WarehouseName,
                    row.SupplyCount,
                    row.PlannedUnits,
                    row.AcceptedUnits,
                    row.RejectedUnits,
                    row.AcceptanceRatePercent))
                .ToList(),
            result.Supplies
                .Select(row => new SupplyRowResponse(
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.Number,
                    row.Status,
                    row.StatusLabel,
                    row.WarehouseName,
                    row.PlannedAt,
                    row.ShippedAt,
                    row.AcceptedAt,
                    row.PlannedUnits,
                    row.AcceptedUnits,
                    row.RejectedUnits,
                    row.DiscrepancyUnits,
                    row.OnTime))
                .ToList());

    public static PricesResponse ToResponse(PricesMetricsResult result)
        => new(
            result.From,
            result.To,
            MapMarketplace(result.Marketplace),
            result.Category,
            result.Sku,
            ToResponse(result.Totals),
            result.CompetitorDataAvailable,
            result.Categories,
            result.Competitors,
            result.Series
                .Select(point => new PriceDailyResponse(
                    point.Date,
                    point.AverageOwnPrice,
                    point.AverageCompetitorPrice,
                    point.ProductsCount))
                .ToList(),
            result.Products
                .Select(row => new ProductPriceResponse(
                    row.ProductId,
                    SyncResponseMapper.ToApiValue(row.Marketplace),
                    row.VendorCode,
                    row.ProductExternalId,
                    row.Title,
                    row.Category,
                    row.OwnPrice,
                    row.PriceBeforeDiscount,
                    row.DiscountPercent,
                    row.CompetitorMinPrice,
                    row.CompetitorAveragePrice,
                    row.CompetitorMaxPrice,
                    row.CheapestCompetitorName,
                    row.PriceIndexPercent,
                    row.Status,
                    row.CompetitorCount))
                .ToList());

    private static FunnelTotalsResponse ToResponse(FunnelTotals totals)
        => new(
            totals.Views,
            totals.AddToCart,
            totals.Orders,
            totals.Buyouts,
            totals.ViewToCartPercent,
            totals.CartToOrderPercent,
            totals.OrderToBuyoutPercent,
            totals.OverallConversionPercent);

    private static ReviewsTotalsResponse ToResponse(ReviewsTotals totals)
        => new(
            totals.ReviewCount,
            totals.AverageRating,
            totals.PositiveCount,
            totals.NegativeCount,
            totals.NeutralCount,
            totals.PositivePercent,
            totals.NegativePercent,
            totals.ResponseRatePercent,
            totals.AverageResponseHours,
            totals.QuestionCount,
            totals.AnsweredQuestionCount,
            totals.QuestionAnswerRatePercent);

    private static SearchTotalsResponse ToResponse(SearchTotals totals)
        => new(
            totals.UniqueQueries,
            totals.Impressions,
            totals.Clicks,
            totals.Orders,
            totals.Revenue,
            totals.CtrPercent,
            totals.ClickToOrderPercent,
            totals.OrderSharePercent,
            totals.AveragePosition);

    private static FinanceTotalsResponse ToResponse(FinanceTotals totals)
        => new(
            totals.Revenue,
            totals.Commission,
            totals.Logistics,
            totals.Storage,
            totals.Acquiring,
            totals.Penalties,
            totals.Deductions,
            totals.OtherDeductions,
            totals.TotalDeductions,
            totals.NetRevenue,
            totals.Payouts,
            totals.Cogs,
            totals.Ads,
            totals.ContributionMargin,
            totals.ContributionMarginPercent,
            totals.GmvOrdered,
            totals.GmvBought,
            totals.OrdersCount,
            totals.Buyouts,
            totals.UnitsBought,
            totals.UnitsWithoutCost,
            totals.OperationsCount);

    private static ReconciliationResponse ToResponse(ReconciliationResult reconciliation)
        => new(
            reconciliation.OrdersCount,
            reconciliation.OrdersGmv,
            reconciliation.Buyouts,
            reconciliation.SalesGmv,
            reconciliation.FinanceRevenue,
            reconciliation.FinanceSalesOperationsCount,
            reconciliation.FinanceOrdersCount,
            reconciliation.Difference,
            reconciliation.DifferencePercent,
            reconciliation.Status);

    private static SupplyTotalsResponse ToResponse(SupplyTotals totals)
        => new(
            totals.SupplyCount,
            totals.PlannedUnits,
            totals.AcceptedUnits,
            totals.RejectedUnits,
            totals.DiscrepancyUnits,
            totals.AcceptedSupplyCount,
            totals.OnTimeSupplyCount,
            totals.AcceptanceRatePercent,
            totals.OnTimePercent,
            totals.AverageAcceptanceDays);

    private static PricesTotalsResponse ToResponse(PricesTotals totals)
        => new(
            totals.ProductsCount,
            totals.ProductsWithCompetitorData,
            totals.ProductsWithOwnPrice,
            totals.AverageOwnPrice,
            totals.AverageDiscountPercent,
            totals.AverageCompetitorPrice,
            totals.AveragePriceIndexPercent,
            totals.CheaperCount,
            totals.EqualCount,
            totals.MoreExpensiveCount);

    private static string? MapMarketplace(Marketplace? marketplace)
        => marketplace is { } value ? SyncResponseMapper.ToApiValue(value) : null;
}
