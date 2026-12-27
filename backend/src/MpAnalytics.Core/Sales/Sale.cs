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
        OrderNumber = NormalizeOptional(details.OrderNumber);
        OrderItemExternalId = NormalizeOptional(details.OrderItemExternalId);
        ProductId = details.ProductId;
        VendorCode = NormalizeOptional(details.VendorCode);
        Barcode = NormalizeOptional(details.Barcode);
        SoldAt = details.SoldAt;
        LastChangeAt = details.LastChangeAt;
        TotalPrice = details.TotalPrice;
        DiscountPercent = details.DiscountPercent;
        Spp = details.Spp;
        FinishedPrice = details.FinishedPrice;
        PriceWithDiscount = details.PriceWithDiscount;
        ForPay = details.ForPay;
        IsStorno = details.IsStorno;
        OrderType = NormalizeOptional(details.OrderType);
        Sticker = NormalizeOptional(details.Sticker);
        WarehouseName = NormalizeOptional(details.WarehouseName);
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
            details,
            now);
    }

    public void UpdateDetails(SaleDetails details, DateTimeOffset now)
    {
        OrderNumber = NormalizeOptional(details.OrderNumber);
        OrderItemExternalId = NormalizeOptional(details.OrderItemExternalId);
        ProductId = details.ProductId;
        VendorCode = NormalizeOptional(details.VendorCode);
        Barcode = NormalizeOptional(details.Barcode);
        SoldAt = details.SoldAt;
        LastChangeAt = details.LastChangeAt;
        TotalPrice = details.TotalPrice;
        DiscountPercent = details.DiscountPercent;
        Spp = details.Spp;
        FinishedPrice = details.FinishedPrice;
        PriceWithDiscount = details.PriceWithDiscount;
        ForPay = details.ForPay;
        IsStorno = details.IsStorno;
        OrderType = NormalizeOptional(details.OrderType);
        Sticker = NormalizeOptional(details.Sticker);
        WarehouseName = NormalizeOptional(details.WarehouseName);
        UpdatedAt = now;
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
