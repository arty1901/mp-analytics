namespace MpAnalytics.Ai.Tools;

internal static class AiToolNames
{
    public const string GetKpi = "get_kpi";
    public const string GetSalesBySku = "get_sales_by_sku";
    public const string GetStockHealth = "get_stock_health";
    public const string GetAdsEfficiency = "get_ads_efficiency";
    public const string ExplainVariance = "explain_variance";
    public const string GetReviewsSummary = "get_reviews_summary";
    public const string GetFunnel = "get_funnel";
    public const string GenerateReport = "generate_report";

    public static readonly IReadOnlyList<string> All =
    [
        GetKpi,
        GetSalesBySku,
        GetStockHealth,
        GetAdsEfficiency,
        ExplainVariance,
        GetReviewsSummary,
        GetFunnel,
        GenerateReport,
    ];
}
