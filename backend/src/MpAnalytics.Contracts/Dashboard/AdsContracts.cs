namespace MpAnalytics.Contracts.Dashboard;

public sealed record AdsTotalsResponse(
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders,
    decimal? CtrPercent,
    decimal? Cpc,
    decimal? DrrPercent,
    decimal? Roas);

public sealed record AdCampaignResponse(
    string Marketplace,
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

public sealed record AdSkuResponse(
    Guid ProductId,
    string Marketplace,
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

public sealed record AdDailyResponse(
    DateOnly Date,
    decimal Spend,
    decimal AttributedRevenue,
    int Clicks,
    int Impressions,
    int Orders);

public sealed record AdCampaignOptionResponse(
    string Marketplace,
    string CampaignId,
    string? CampaignName);

public sealed record AdsResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? Marketplace,
    string? Category,
    string? Sku,
    string? Campaign,
    AdsTotalsResponse Current,
    AdsTotalsResponse Previous,
    decimal GmvBought,
    decimal PreviousGmvBought,
    IReadOnlyList<string> Categories,
    IReadOnlyList<AdCampaignOptionResponse> Campaigns,
    IReadOnlyList<AdDailyResponse> Series,
    IReadOnlyList<AdCampaignResponse> ByCampaign,
    IReadOnlyList<AdSkuResponse> BySku);
