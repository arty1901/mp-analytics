namespace MpAnalytics.Core.Sales;

public sealed class Sale
{
    private Sale()
    {
        ExternalId = string.Empty;
    }

    private Sale(
        Guid id,
        Guid accountId,
        string externalId,
        SaleDetails details,
        DateTimeOffset now)
    {
        Id = id;
        AccountId = accountId;
        ExternalId = externalId;
        OrderNumber = details.OrderNumber;
        OrderItemExternalId = details.OrderItemExternalId;
        ProductId = details.ProductId;
        VendorCode = NormalizeOptional(details.VendorCode);
        Barcode = details.Barcode;
        Quantity = details.Quantity;
        SoldAt = details.SoldAt;
        LastChangeAt = details.LastChangeAt;
        TotalPrice = details.TotalPrice;
        DiscountPercent = details.DiscountPercent;
        Spp = details.Spp;
        FinishedPrice = details.FinishedPrice;
        PriceWithDiscount = details.PriceWithDiscount;
        ForPay = details.ForPay;
        IsStorno = details.IsStorno;
        OrderType = details.OrderType;
        Sticker = details.Sticker;
        WarehouseName = details.WarehouseName;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public string ExternalId { get; private set; }

    public string? OrderNumber { get; private set; }

    public string? OrderItemExternalId { get; private set; }

    public Guid ProductId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Barcode { get; private set; }

    public int Quantity { get; private set; }

    public DateTimeOffset SoldAt { get; private set; }

    public DateTimeOffset LastChangeAt { get; private set; }

    public decimal TotalPrice { get; private set; }

    public decimal DiscountPercent { get; private set; }

    public decimal Spp { get; private set; }

    public decimal FinishedPrice { get; private set; }

    public decimal PriceWithDiscount { get; private set; }

    public decimal ForPay { get; private set; }

    public bool IsStorno { get; private set; }

    public string? OrderType { get; private set; }

    public string? Sticker { get; private set; }

    public string? WarehouseName { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Sale Create(
        Guid accountId,
        string externalId,
        SaleDetails details,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(externalId))
        {
            throw new ArgumentException("Sale external id must not be empty.", nameof(externalId));
        }

        return new Sale(
            Guid.CreateVersion7(),
            accountId,
            externalId.Trim(),
            Normalize(details),
            now);
    }

    public void UpdateDetails(SaleDetails details, DateTimeOffset now)
    {
        var normalized = Normalize(details);
        OrderNumber = normalized.OrderNumber;
        OrderItemExternalId = normalized.OrderItemExternalId;
        ProductId = normalized.ProductId;
        VendorCode = normalized.VendorCode;
        Barcode = normalized.Barcode;
        Quantity = normalized.Quantity;
        SoldAt = normalized.SoldAt;
        LastChangeAt = normalized.LastChangeAt;
        TotalPrice = normalized.TotalPrice;
        DiscountPercent = normalized.DiscountPercent;
        Spp = normalized.Spp;
        FinishedPrice = normalized.FinishedPrice;
        PriceWithDiscount = normalized.PriceWithDiscount;
        ForPay = normalized.ForPay;
        IsStorno = normalized.IsStorno;
        OrderType = normalized.OrderType;
        Sticker = normalized.Sticker;
        WarehouseName = normalized.WarehouseName;
        UpdatedAt = now;
    }

    private static SaleDetails Normalize(SaleDetails details)
    {
        if (details.Quantity == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(details),
                details.Quantity,
                "Sale quantity must not be zero.");
        }

        if (details.IsStorno && details.Quantity > 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(details),
                details.Quantity,
                "Storno sale quantity must be negative.");
        }

        if (!details.IsStorno && details.Quantity < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(details),
                details.Quantity,
                "Non-storno sale quantity must be positive.");
        }

        return details with
        {
            OrderNumber = NormalizeOptional(details.OrderNumber),
            OrderItemExternalId = NormalizeOptional(details.OrderItemExternalId),
            VendorCode = NormalizeOptional(details.VendorCode),
            Barcode = NormalizeOptional(details.Barcode),
            OrderType = NormalizeOptional(details.OrderType),
            Sticker = NormalizeOptional(details.Sticker),
            WarehouseName = NormalizeOptional(details.WarehouseName),
        };
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
