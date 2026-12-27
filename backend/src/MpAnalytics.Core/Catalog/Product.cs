using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Catalog;

public sealed class Product
{
    private Product()
    {
        ExternalId = string.Empty;
        Barcodes = [];
    }

    private Product(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        string? vendorCode,
        string[] barcodes,
        string? title,
        string? brand,
        string? category,
        DateTimeOffset now)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        ExternalId = externalId;
        VendorCode = vendorCode;
        Barcodes = barcodes;
        Title = title;
        Brand = brand;
        Category = category;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public string ExternalId { get; private set; }

    public string? VendorCode { get; private set; }

    public string[] Barcodes { get; private set; }

    public string? Title { get; private set; }

    public string? Brand { get; private set; }

    public string? Category { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Product Create(
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        string? vendorCode,
        IEnumerable<string>? barcodes,
        string? title,
        string? brand,
        string? category,
        DateTimeOffset now)
    {
        var normalizedExternalId = NormalizeRequired(externalId, nameof(externalId));

        return new Product(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            normalizedExternalId,
            NormalizeOptional(vendorCode),
            NormalizeBarcodes(barcodes),
            NormalizeOptional(title),
            NormalizeOptional(brand),
            NormalizeOptional(category),
            now);
    }

    public void UpdateDetails(
        string? vendorCode,
        IEnumerable<string>? barcodes,
        string? title,
        string? brand,
        string? category,
        DateTimeOffset now)
    {
        VendorCode = NormalizeOptional(vendorCode);
        Barcodes = NormalizeBarcodes(barcodes);
        Title = NormalizeOptional(title);
        Brand = NormalizeOptional(brand);
        Category = NormalizeOptional(category);
        UpdatedAt = now;
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be empty.", parameterName);
        }

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string[] NormalizeBarcodes(IEnumerable<string>? barcodes)
        => barcodes is null
            ? []
            : barcodes
                .Where(barcode => !string.IsNullOrWhiteSpace(barcode))
                .Select(barcode => barcode.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
}
