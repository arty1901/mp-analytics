namespace MpAnalytics.Core.Ozon;

public enum OzonPostingType
{
    Fbo,
    Fbs,
}

public sealed record OzonProductsPage(
    IReadOnlyList<OzonProductListItem> Items,
    string? NextLastId,
    string RawJson);

public sealed record OzonProductListItem(long ProductId, string OfferId, bool Archived);

public sealed record OzonProductInfoPage(IReadOnlyList<OzonProductInfo> Items, string RawJson);

public sealed record OzonProductInfo(
    long ProductId,
    string OfferId,
    long? Sku,
    string? Name,
    string? Brand,
    IReadOnlyList<string> Barcodes,
    string? Category);

public sealed record OzonPricesPage(
    IReadOnlyList<OzonPrice> Items,
    string? NextCursor,
    string RawJson);

public sealed record OzonPrice(
    long ProductId,
    string? OfferId,
    decimal Price,
    decimal DiscountPercent,
    decimal FinalPrice,
    string Currency);

public sealed record OzonStocksPage(
    IReadOnlyList<OzonProductStock> Items,
    string? NextCursor,
    string RawJson);

public sealed record OzonProductStock(
    long ProductId,
    string? OfferId,
    string WarehouseName,
    int Quantity);

public sealed record OzonPostingsPage(
    IReadOnlyList<OzonPosting> Items,
    bool HasMore,
    string? NextCursor,
    string RawJson);

public sealed record OzonPosting(
    string PostingNumber,
    string Status,
    DateTimeOffset InProcessAt,
    DateTimeOffset? ShipmentDate,
    DateTimeOffset? DeliveringDate,
    IReadOnlyList<OzonPostingItem> Items);

public sealed record OzonPostingItem(
    long ProductId,
    string? OfferId,
    long? Sku,
    string? Name,
    int Quantity,
    decimal Price);

public sealed record OzonAdStat(
    DateOnly Date,
    string CampaignExternalId,
    string? CampaignName,
    string? ProductExternalId,
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders);

public sealed record OzonAdStatsPage(IReadOnlyList<OzonAdStat> Items, string RawJson);

public sealed record OzonDataPage<T>(
    IReadOnlyList<T> Items,
    string RawJson,
    IReadOnlyList<string>? Warnings = null);

public sealed record OzonStockHistoryDay(DateOnly Date, IReadOnlyList<OzonProductStock> Items);
