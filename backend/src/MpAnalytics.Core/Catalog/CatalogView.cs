using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Catalog;

public sealed record CatalogProduct(
    Guid Id,
    Marketplace Marketplace,
    string ExternalId,
    string? VendorCode,
    string? Title,
    string? Brand,
    string? Category,
    IReadOnlyList<string> Barcodes,
    DateTimeOffset UpdatedAt);

public sealed record CatalogLink(
    Guid Id,
    ProductLinkStatus Status,
    ProductLinkMatchRule MatchRule,
    CatalogProduct WbProduct,
    CatalogProduct OzonProduct,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ConfirmedAt);

public sealed record UnmatchedProducts(
    IReadOnlyList<CatalogProduct> Wb,
    IReadOnlyList<CatalogProduct> Ozon);

public sealed record ProductLinkHistoryEntry(
    Guid Id,
    Guid LinkId,
    ProductLinkHistoryAction Action,
    ProductLinkMatchRule MatchRule,
    Guid? ActorUserId,
    DateTimeOffset CreatedAt);

public sealed record AutoMatchResult(int Suggested, int AmbiguousSkipped, int DismissedSkipped);

public enum ProductLinkOperationStatus
{
    Success,
    NotFound,
    Conflict,
    InvalidPair,
}

public sealed record ProductLinkOperationResult(
    ProductLinkOperationStatus Status,
    CatalogLink? Link = null);

public sealed record ProductLinkHistoryResult(
    bool Found,
    IReadOnlyList<ProductLinkHistoryEntry> History);

public sealed class ProductLinkConflictException : Exception
{
    public ProductLinkConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
