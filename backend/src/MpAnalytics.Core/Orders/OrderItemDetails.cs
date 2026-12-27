namespace MpAnalytics.Core.Orders;

public readonly record struct OrderItemDetails(
    Guid ProductId,
    string? VendorCode,
    string? Barcode,
    int Quantity,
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
