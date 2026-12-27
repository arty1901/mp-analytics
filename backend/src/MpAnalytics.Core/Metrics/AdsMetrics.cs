using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public sealed record AdsQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    string? Campaign);

public sealed record AdStatFact(
    DateOnly Date,
    Marketplace Marketplace,
    string CampaignExternalId,
    string? CampaignName,
    Guid? ProductId,
    string? VendorCode,
    string? Title,
    string? Category,
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders);

public sealed record AdsFacts(IReadOnlyList<AdStatFact> Rows);

public sealed record AdsTotals(
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders,
    decimal? CtrPercent,
    decimal? Cpc,
    decimal? DrrPercent,
    decimal? Roas);

public sealed record AdCampaignMetrics(
    Marketplace Marketplace,
    string CampaignId,
    string? CampaignName,
    int SkuCount,
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders,
    decimal? CtrPercent,
    decimal? Cpc,
    decimal? DrrPercent,
    decimal? Roas);

public sealed record AdSkuMetrics(
    Guid ProductId,
    Marketplace Marketplace,
    string? VendorCode,
    string? Title,
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders,
    decimal? CtrPercent,
    decimal? Cpc,
    decimal? DrrPercent,
    decimal? Roas);

public sealed record AdDailyPoint(
    DateOnly Date,
    decimal Spend,
    decimal AttributedRevenue,
    int Clicks,
    int Impressions,
    int Orders);

public sealed record AdCampaignOption(
    Marketplace Marketplace,
    string CampaignId,
    string? CampaignName);

public sealed record AdsMetricsResult(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    string? Campaign,
    AdsTotals Current,
    AdsTotals Previous,
    decimal GmvBought,
    decimal PreviousGmvBought,
    IReadOnlyList<string> Categories,
    IReadOnlyList<AdCampaignOption> Campaigns,
    IReadOnlyList<AdDailyPoint> Series,
    IReadOnlyList<AdCampaignMetrics> ByCampaign,
    IReadOnlyList<AdSkuMetrics> BySku);

public interface IAdsRepository
{
    Task<AdsFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}
