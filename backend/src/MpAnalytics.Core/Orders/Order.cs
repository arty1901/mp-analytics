namespace MpAnalytics.Core.Orders;

public sealed class Order
{
    private Order()
    {
        ExternalId = string.Empty;
    }

    private Order(
        Guid id,
        Guid accountId,
        string externalId,
        DateTimeOffset orderedAt,
        DateTimeOffset lastChangeAt,
        decimal totalPrice,
        DateTimeOffset now)
    {
        Id = id;
        AccountId = accountId;
        ExternalId = externalId;
        OrderedAt = orderedAt;
        LastChangeAt = lastChangeAt;
        TotalPrice = totalPrice;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public string ExternalId { get; private set; }

    public DateTimeOffset OrderedAt { get; private set; }

    public DateTimeOffset LastChangeAt { get; private set; }

    public decimal TotalPrice { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Order Create(
        Guid accountId,
        string externalId,
        DateTimeOffset orderedAt,
        DateTimeOffset lastChangeAt,
        decimal totalPrice,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(externalId))
        {
            throw new ArgumentException("Order external id must not be empty.", nameof(externalId));
        }

        return new Order(
            Guid.CreateVersion7(),
            accountId,
            externalId.Trim(),
            orderedAt,
            lastChangeAt,
            totalPrice,
            now);
    }

    public void Recalculate(IReadOnlyCollection<OrderItem> items, DateTimeOffset now)
    {
        if (items is null || items.Count == 0)
        {
            throw new ArgumentException("Order must contain at least one item.", nameof(items));
        }

        OrderedAt = items.Min(item => item.OrderedAt);
        LastChangeAt = items.Max(item => item.LastChangeAt);
        TotalPrice = items.Sum(item => item.TotalPrice);
        UpdatedAt = now;
    }
}
