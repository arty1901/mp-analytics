namespace MpAnalytics.Contracts.Dashboard;

public sealed record FunnelTotalsResponse(
    int Views,
    int AddToCart,
    int Orders,
    int Buyouts,
    decimal? ViewToCartPercent,
    decimal? CartToOrderPercent,
    decimal? OrderToBuyoutPercent,
    decimal? OverallConversionPercent);

public sealed record FunnelDailyResponse(
    DateOnly Date,
    int Views,
    int AddToCart,
    int Orders,
    int Buyouts);

public sealed record FunnelSkuResponse(
    Guid? ProductId,
    string Marketplace,
    string ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    FunnelTotalsResponse Metrics);

public sealed record FunnelResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? Marketplace,
    string? Category,
    string? Sku,
    FunnelTotalsResponse Current,
    FunnelTotalsResponse Previous,
    IReadOnlyList<string> Categories,
    IReadOnlyList<FunnelDailyResponse> Series,
    IReadOnlyList<FunnelSkuResponse> BySku);

public sealed record RatingDistributionResponse(int Five, int Four, int Three, int Two, int One);

public sealed record ReviewsTotalsResponse(
    int ReviewCount,
    decimal? AverageRating,
    int PositiveCount,
    int NegativeCount,
    int NeutralCount,
    decimal? PositivePercent,
    decimal? NegativePercent,
    decimal? ResponseRatePercent,
    decimal? AverageResponseHours,
    int QuestionCount,
    int AnsweredQuestionCount,
    decimal? QuestionAnswerRatePercent);

public sealed record ReviewThemeResponse(
    string Theme,
    string Label,
    string Kind,
    int Count,
    decimal? SharePercent);

public sealed record ReviewDailyResponse(
    DateOnly Date,
    int ReviewCount,
    decimal? AverageRating,
    int NegativeCount,
    int QuestionCount);

public sealed record ReviewSampleResponse(
    string Marketplace,
    string? VendorCode,
    string? ProductTitle,
    int Rating,
    string Snippet,
    DateTimeOffset CreatedAt,
    bool Responded);

public sealed record ReviewsSkuResponse(
    Guid? ProductId,
    string Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    int ReviewCount,
    decimal? AverageRating,
    int PositiveCount,
    int NegativeCount,
    decimal? ResponseRatePercent,
    int QuestionCount,
    int AnsweredQuestionCount);

public sealed record ReviewsResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? Marketplace,
    string? Category,
    string? Sku,
    ReviewsTotalsResponse Current,
    ReviewsTotalsResponse Previous,
    RatingDistributionResponse Distribution,
    IReadOnlyList<string> Categories,
    IReadOnlyList<ReviewThemeResponse> Themes,
    IReadOnlyList<ReviewDailyResponse> Series,
    IReadOnlyList<ReviewSampleResponse> RecentSamples,
    IReadOnlyList<ReviewsSkuResponse> BySku);

public sealed record SearchTotalsResponse(
    int UniqueQueries,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue,
    decimal? CtrPercent,
    decimal? ClickToOrderPercent,
    decimal? OrderSharePercent,
    decimal? AveragePosition);

public sealed record SearchQueryRowResponse(
    string QueryText,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue,
    decimal? CtrPercent,
    decimal? ClickToOrderPercent,
    decimal? AveragePosition);

public sealed record SearchDailyResponse(
    DateOnly Date,
    int Impressions,
    int Clicks,
    int Orders,
    decimal Revenue);

public sealed record SearchSkuResponse(
    Guid? ProductId,
    string Marketplace,
    string? VendorCode,
    string? Title,
    string? Category,
    SearchTotalsResponse Metrics);

public sealed record SearchResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? Marketplace,
    string? Category,
    string? Sku,
    SearchTotalsResponse Current,
    SearchTotalsResponse Previous,
    IReadOnlyList<string> Categories,
    IReadOnlyList<SearchDailyResponse> Series,
    IReadOnlyList<SearchQueryRowResponse> TopQueries,
    IReadOnlyList<SearchSkuResponse> BySku);

public sealed record FinanceTotalsResponse(
    decimal Revenue,
    decimal Commission,
    decimal Logistics,
    decimal Storage,
    decimal Acquiring,
    decimal Penalties,
    decimal Deductions,
    decimal OtherDeductions,
    decimal TotalDeductions,
    decimal NetRevenue,
    decimal Payouts,
    decimal Cogs,
    decimal Ads,
    decimal ContributionMargin,
    decimal? ContributionMarginPercent,
    decimal GmvOrdered,
    decimal GmvBought,
    int OrdersCount,
    int Buyouts,
    int UnitsBought,
    int UnitsWithoutCost,
    int OperationsCount);

public sealed record ReconciliationResponse(
    int OrdersCount,
    decimal OrdersGmv,
    int Buyouts,
    decimal SalesGmv,
    decimal FinanceRevenue,
    int FinanceSalesOperationsCount,
    int? FinanceOrdersCount,
    decimal Difference,
    decimal? DifferencePercent,
    string Status);

public sealed record FinanceDailyResponse(
    DateOnly Date,
    decimal Revenue,
    decimal TotalDeductions,
    decimal NetRevenue,
    decimal Cogs,
    decimal Ads,
    decimal ContributionMargin,
    int OperationsCount);

public sealed record FinanceOperationTypeResponse(
    string OperationType,
    string Label,
    int Count,
    decimal Amount);

public sealed record FinanceOperationResponse(
    DateTimeOffset OperationDate,
    string Marketplace,
    string OperationType,
    string OperationTypeLabel,
    string? OrderNumber,
    string? VendorCode,
    decimal Amount);

public sealed record FinanceSkuResponse(
    Guid? ProductId,
    string Marketplace,
    string? VendorCode,
    string? ProductExternalId,
    string? Title,
    string? Category,
    decimal Revenue,
    decimal SalesRevenue,
    decimal Commission,
    decimal Logistics,
    decimal Storage,
    decimal Acquiring,
    decimal Penalties,
    decimal Deductions,
    decimal OtherDeductions,
    decimal TotalDeductions,
    decimal NetRevenue,
    decimal Cogs,
    decimal Ads,
    decimal ContributionMargin,
    decimal? ContributionMarginPercent,
    int UnitsBought,
    int UnitsWithoutCost,
    decimal? ContributionPerUnit);

public sealed record FinanceResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? Marketplace,
    string? Category,
    string? Sku,
    FinanceTotalsResponse Current,
    FinanceTotalsResponse Previous,
    ReconciliationResponse Reconciliation,
    ReconciliationResponse PreviousReconciliation,
    IReadOnlyList<string> Categories,
    IReadOnlyList<FinanceDailyResponse> Series,
    IReadOnlyList<FinanceOperationTypeResponse> ByOperationType,
    IReadOnlyList<FinanceSkuResponse> BySku,
    IReadOnlyList<FinanceOperationResponse> Operations);

public sealed record SupplyTotalsResponse(
    int SupplyCount,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits,
    int DiscrepancyUnits,
    int AcceptedSupplyCount,
    int OnTimeSupplyCount,
    decimal? AcceptanceRatePercent,
    decimal? OnTimePercent,
    decimal? AverageAcceptanceDays);

public sealed record SupplyDailyResponse(
    DateOnly Date,
    int SupplyCount,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits);

public sealed record SupplyStatusResponse(
    string Status,
    string Label,
    int Count,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits);

public sealed record SupplyWarehouseResponse(
    string Warehouse,
    int SupplyCount,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits,
    decimal? AcceptanceRatePercent);

public sealed record SupplyRowResponse(
    string Marketplace,
    string Number,
    string Status,
    string StatusLabel,
    string? Warehouse,
    DateTimeOffset PlannedAt,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? AcceptedAt,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits,
    int DiscrepancyUnits,
    bool? OnTime);

public sealed record SuppliesResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? Marketplace,
    string? Warehouse,
    SupplyTotalsResponse Current,
    SupplyTotalsResponse Previous,
    IReadOnlyList<string> Warehouses,
    IReadOnlyList<SupplyDailyResponse> Series,
    IReadOnlyList<SupplyStatusResponse> ByStatus,
    IReadOnlyList<SupplyWarehouseResponse> ByWarehouse,
    IReadOnlyList<SupplyRowResponse> Supplies);

public sealed record PricesTotalsResponse(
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

public sealed record PriceDailyResponse(
    DateOnly Date,
    decimal? AverageOwnPrice,
    decimal? AverageCompetitorPrice,
    int ProductsCount);

public sealed record ProductPriceResponse(
    Guid? ProductId,
    string Marketplace,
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

public sealed record PricesResponse(
    DateOnly From,
    DateOnly To,
    string? Marketplace,
    string? Category,
    string? Sku,
    PricesTotalsResponse Totals,
    bool CompetitorDataAvailable,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Competitors,
    IReadOnlyList<PriceDailyResponse> Series,
    IReadOnlyList<ProductPriceResponse> Products);
