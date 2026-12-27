namespace MpAnalytics.Core.Catalog;

public sealed class PriceSnapshot
{
    private PriceSnapshot()
    {
        Currency = "RUB";
    }

    private PriceSnapshot(
        Guid id,
        Guid accountId,
        Guid productId,
        decimal price,
        decimal discountPercent,
        decimal finalPrice,
        string currency,
        DateTimeOffset capturedAt)
    {
        Id = id;
        AccountId = accountId;
        ProductId = productId;
        Price = price;
        DiscountPercent = discountPercent;
        FinalPrice = finalPrice;
        Currency = currency;
        CapturedAt = capturedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid ProductId { get; private set; }

    public decimal Price { get; private set; }

    public decimal DiscountPercent { get; private set; }

    public decimal FinalPrice { get; private set; }

    public string Currency { get; private set; }

    public DateTimeOffset CapturedAt { get; private set; }

    public static PriceSnapshot Create(
        Guid accountId,
        Guid productId,
        decimal price,
        decimal discountPercent,
        decimal finalPrice,
        string currency,
        DateTimeOffset capturedAt)
    {
        var normalizedCurrency = NormalizeCurrency(currency);

        return new PriceSnapshot(
            Guid.CreateVersion7(),
            accountId,
            productId,
            price,
            discountPercent,
            finalPrice,
            normalizedCurrency,
            capturedAt);
    }

    public void Update(
        decimal price,
        decimal discountPercent,
        decimal finalPrice,
        string currency)
    {
        Price = price;
        DiscountPercent = discountPercent;
        FinalPrice = finalPrice;
        Currency = NormalizeCurrency(currency);
    }

    private static string NormalizeCurrency(string currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            throw new ArgumentException("Currency must not be empty.", nameof(currency));
        }

        return currency.Trim().ToUpperInvariant();
    }
}
