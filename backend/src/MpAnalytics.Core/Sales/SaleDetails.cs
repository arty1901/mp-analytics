namespace MpAnalytics.Core.Sales;

public readonly record struct SaleDetails(
    string? OrderNumber,
    string? OrderItemExternalId,
    Guid ProductId,
    string? VendorCode,
    string? Barcode,
    int Quantity,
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
