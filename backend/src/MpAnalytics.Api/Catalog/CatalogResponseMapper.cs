using MpAnalytics.Contracts.Catalog;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Api.Catalog;

internal static class CatalogResponseMapper
{
    public static bool TryParseStatus(string? value, out ProductLinkStatus? status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "active":
                status = null;
                return true;
            case "suggested":
                status = ProductLinkStatus.Suggested;
                return true;
            case "confirmed":
                status = ProductLinkStatus.Confirmed;
                return true;
            case "unlinked":
                status = ProductLinkStatus.Unlinked;
                return true;
            default:
                status = null;
                return false;
        }
    }

    public static CatalogProductResponse ToResponse(CatalogProduct product)
        => new(
            product.Id,
            ToApiValue(product.Marketplace),
            product.ExternalId,
            product.VendorCode,
            product.Title,
            product.Brand,
            product.Category,
            product.Barcodes);

    public static CatalogLinkResponse ToResponse(CatalogLink link)
        => new(
            link.Id,
            ToApiValue(link.Status),
            ToApiValue(link.MatchRule),
            ToResponse(link.WbProduct),
            ToResponse(link.OzonProduct),
            link.CreatedAt,
            link.UpdatedAt,
            link.ConfirmedAt);

    public static CatalogLinkHistoryResponse ToResponse(ProductLinkHistoryEntry entry)
        => new(
            entry.Id,
            ToApiValue(entry.Action),
            ToApiValue(entry.MatchRule),
            entry.ActorUserId,
            entry.CreatedAt);

    public static string ToApiValue(ProductLinkStatus status)
        => status switch
        {
            ProductLinkStatus.Suggested => "suggested",
            ProductLinkStatus.Confirmed => "confirmed",
            ProductLinkStatus.Unlinked => "unlinked",
            _ => throw new InvalidOperationException($"Unknown product link status '{status}'."),
        };

    public static string ToApiValue(ProductLinkMatchRule rule)
        => rule switch
        {
            ProductLinkMatchRule.VendorCode => "vendor_code",
            ProductLinkMatchRule.Barcode => "barcode",
            ProductLinkMatchRule.Manual => "manual",
            _ => throw new InvalidOperationException($"Unknown product link match rule '{rule}'."),
        };

    public static string ToApiValue(ProductLinkHistoryAction action)
        => action switch
        {
            ProductLinkHistoryAction.Suggested => "suggested",
            ProductLinkHistoryAction.Confirmed => "confirmed",
            ProductLinkHistoryAction.Unlinked => "unlinked",
            ProductLinkHistoryAction.ManualLinked => "manual_linked",
            _ => throw new InvalidOperationException($"Unknown product link history action '{action}'."),
        };

    public static string ToApiValue(Marketplace marketplace)
        => marketplace switch
        {
            Marketplace.Wb => "wb",
            Marketplace.Ozon => "ozon",
            _ => throw new InvalidOperationException($"Unknown marketplace '{marketplace}'."),
        };
}
