namespace MpAnalytics.Core.Orders;

public sealed class OrderItem
{
    private OrderItem()
    {
        ExternalId = string.Empty;
    }

    private OrderItem(
        Guid id,
        Guid orderId,
        Guid accountId,
        string externalId,
        OrderItemDetails details,
        DateTimeOffset now)
    {
        Id = id;
        OrderId = orderId;
        AccountId = accountId;
        ExternalId = externalId;
        ProductId = details.ProductId;
        VendorCode = details.VendorCode;
        Barcode = details.Barcode;
        Quantity = details.Quantity;
        OrderedAt = details.OrderedAt;
        LastChangeAt = details.LastChangeAt;
        IsCanceled = details.IsCanceled;
        CanceledAt = details.CanceledAt;
        TotalPrice = details.TotalPrice;
        DiscountPercent = details.DiscountPercent;
        Spp = details.Spp;
        FinishedPrice = details.FinishedPrice;
        PriceWithDiscount = details.PriceWithDiscount;
        OrderType = details.OrderType;
        Sticker = details.Sticker;
        WarehouseName = details.WarehouseName;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; private set; }

    public Guid AccountId { get; private set; }

    public string ExternalId { get; private set; }

    public Guid ProductId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Barcode { get; private set; }

    public int Quantity { get; private set; }

    public DateTimeOffset OrderedAt { get; private set; }

    public DateTimeOffset LastChangeAt { get; private set; }

    public bool IsCanceled { get; private set; }

    public DateTimeOffset? CanceledAt { get; private set; }

    public decimal TotalPrice { get; private set; }

    public decimal DiscountPercent { get; private set; }

    public decimal Spp { get; private set; }

    public decimal FinishedPrice { get; private set; }

    public decimal PriceWithDiscount { get; private set; }

    public string? OrderType { get; private set; }

    public string? Sticker { get; private set; }

    public string? WarehouseName { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static OrderItem Create(
        Guid orderId,
        Guid accountId,
        string externalId,
        OrderItemDetails details,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(externalId))
        {
            throw new ArgumentException("Order item external id must not be empty.", nameof(externalId));
        }

        return new OrderItem(
            Guid.CreateVersion7(),
            orderId,
            accountId,
            externalId.Trim(),
            Normalize(details),
            now);
    }

    public void UpdateDetails(OrderItemDetails details, DateTimeOffset now)
    {
        var normalized = Normalize(details);
        ProductId = normalized.ProductId;
        VendorCode = normalized.VendorCode;
        Barcode = normalized.Barcode;
        Quantity = normalized.Quantity;
        OrderedAt = normalized.OrderedAt;
        LastChangeAt = normalized.LastChangeAt;
        IsCanceled = normalized.IsCanceled;
        CanceledAt = normalized.CanceledAt;
        TotalPrice = normalized.TotalPrice;
        DiscountPercent = normalized.DiscountPercent;
        Spp = normalized.Spp;
        FinishedPrice = normalized.FinishedPrice;
        PriceWithDiscount = normalized.PriceWithDiscount;
        OrderType = normalized.OrderType;
        Sticker = normalized.Sticker;
        WarehouseName = normalized.WarehouseName;
        UpdatedAt = now;
    }

    private static OrderItemDetails Normalize(OrderItemDetails details)
    {
        if (details.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(details),
                details.Quantity,
                "Order item quantity must be positive.");
        }

        return details with
        {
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
