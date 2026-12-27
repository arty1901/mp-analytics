using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence;

internal static class CatalogQueryMapper
{
    public static CatalogProduct ToCatalogProduct(Product product)
        => new(
            product.Id,
            product.Marketplace,
            product.ExternalId,
            product.VendorCode,
            product.Title,
            product.Brand,
            product.Category,
            product.Barcodes,
            product.UpdatedAt);

    public static CatalogLink ToCatalogLink(
        ProductLink link,
        Product wbProduct,
        Product ozonProduct)
        => new(
            link.Id,
            link.Status,
            link.MatchRule,
            ToCatalogProduct(wbProduct),
            ToCatalogProduct(ozonProduct),
            link.CreatedAt,
            link.UpdatedAt,
            link.ConfirmedAt);

    public static ProductLinkHistoryEntry ToHistoryEntry(ProductLinkHistory history)
        => new(
            history.Id,
            history.LinkId,
            history.Action,
            history.MatchRule,
            history.ActorUserId,
            history.CreatedAt);
}
