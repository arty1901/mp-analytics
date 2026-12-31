namespace MpAnalytics.Core.Wb;

public sealed record WbCardsCursor(string UpdatedAt, long NmId);

public sealed record WbCardsPage(
    IReadOnlyList<WbCard> Items,
    WbCardsCursor? NextCursor,
    string RawJson);

public sealed record WbPricesPage(
    IReadOnlyList<WbPrice> Items,
    int? NextOffset,
    string RawJson);

public sealed record WbDataPage<T>(
    IReadOnlyList<T> Items,
    string RawJson,
    IReadOnlyList<string>? Warnings = null);

public sealed record WbCard(
    long NmId,
    string? VendorCode,
    string? Title,
    string? Brand,
    string? Category,
    IReadOnlyList<string> Barcodes);

public sealed record WbPrice(
    long NmId,
    string? VendorCode,
    decimal Price,
    decimal DiscountPercent,
    decimal FinalPrice,
    string Currency);

public sealed record WbStock(
    long NmId,
    string? VendorCode,
    string? Barcode,
    string WarehouseName,
    int Quantity);

public sealed record WbOrder(
    string ExternalId,
    string OrderNumber,
    long NmId,
    string? VendorCode,
    string? Barcode,
    DateTimeOffset OrderedAt,
    DateTimeOffset LastChangeAt,
    bool IsCanceled,
    DateTimeOffset? CanceledAt,
    decimal TotalPrice,
    decimal DiscountPercent,
    decimal Spp,
    decimal FinishedPrice,
    decimal PriceWithDiscount,
    string? OrderType,
    string? Sticker,
    string? WarehouseName);

public sealed record WbSale(
    string ExternalId,
    string? OrderNumber,
    string? OrderItemExternalId,
    long NmId,
    string? VendorCode,
    string? Barcode,
    DateTimeOffset SoldAt,
    DateTimeOffset LastChangeAt,
    decimal TotalPrice,
    decimal DiscountPercent,
    decimal Spp,
    decimal FinishedPrice,
    decimal PriceWithDiscount,
    decimal ForPay,
    bool IsStorno,
    string? OrderType,
    string? Sticker,
    string? WarehouseName);

public sealed record WbAdStat(
    DateOnly Date,
    string CampaignExternalId,
    string? CampaignName,
    string? ProductExternalId,
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders);

public sealed record WbStockHistoryDay(DateOnly Date, IReadOnlyList<WbStock> Items);
