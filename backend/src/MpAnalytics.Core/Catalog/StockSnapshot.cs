namespace MpAnalytics.Core.Catalog;

public sealed class StockSnapshot
{
    private StockSnapshot()
    {
        WarehouseName = string.Empty;
    }

    private StockSnapshot(
        Guid id,
        Guid accountId,
        Guid productId,
        string warehouseName,
        int quantity,
        DateTimeOffset capturedAt)
    {
        Id = id;
        AccountId = accountId;
        ProductId = productId;
        WarehouseName = warehouseName;
        Quantity = quantity;
        CapturedAt = capturedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid ProductId { get; private set; }

    public string WarehouseName { get; private set; }

    public int Quantity { get; private set; }

    public DateTimeOffset CapturedAt { get; private set; }

    public static StockSnapshot Create(
        Guid accountId,
        Guid productId,
        string warehouseName,
        int quantity,
        DateTimeOffset capturedAt)
    {
        if (string.IsNullOrWhiteSpace(warehouseName))
        {
            throw new ArgumentException(
                "Warehouse name must not be empty.",
                nameof(warehouseName));
        }

        return new StockSnapshot(
            Guid.CreateVersion7(),
            accountId,
            productId,
            warehouseName.Trim(),
            quantity,
            capturedAt);
    }

    public void UpdateQuantity(int quantity)
    {
        Quantity = quantity;
    }
}
