namespace MpAnalytics.Contracts.Catalog;

public sealed record CatalogProductResponse(
    Guid Id,
    string Marketplace,
    string ExternalId,
    string? VendorCode,
    string? Title,
    string? Brand,
    string? Category,
    IReadOnlyList<string> Barcodes);

public sealed record CatalogLinkResponse(
    Guid Id,
    string Status,
    string MatchRule,
    CatalogProductResponse WbProduct,
    CatalogProductResponse OzonProduct,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ConfirmedAt);

public sealed record CatalogLinkHistoryResponse(
    Guid Id,
    string Action,
    string MatchRule,
    Guid? ActorUserId,
    DateTimeOffset CreatedAt);

public sealed record CreateCatalogLinkRequest(Guid WbProductId, Guid OzonProductId);

public sealed record AutoMatchResponse(int Suggested, int AmbiguousSkipped, int DismissedSkipped);

public sealed record UnmatchedProductsResponse(
    IReadOnlyList<CatalogProductResponse> Wb,
    IReadOnlyList<CatalogProductResponse> Ozon);
