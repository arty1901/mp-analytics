using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Catalog;

public sealed record ProductMatchSuggestion(
    Guid WbProductId,
    Guid OzonProductId,
    ProductLinkMatchRule Rule);

public sealed record ProductMatchPlan(
    IReadOnlyList<ProductMatchSuggestion> Suggestions,
    int AmbiguousSkipped,
    int DismissedSkipped);

public static class ProductMatcher
{
    public static ProductMatchPlan Match(
        IReadOnlyList<Product> wbProducts,
        IReadOnlyList<Product> ozonProducts,
        IReadOnlySet<ProductLinkPair> unlinkedPairs)
    {
        var wb = wbProducts
            .Where(product => product.Marketplace == Marketplace.Wb)
            .OrderBy(product => product.ExternalId, StringComparer.Ordinal)
            .ToList();
        var ozon = ozonProducts
            .Where(product => product.Marketplace == Marketplace.Ozon)
            .OrderBy(product => product.ExternalId, StringComparer.Ordinal)
            .ToList();

        var ozonByBarcode = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var ozonByVendorCode = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var index = 0; index < ozon.Count; index++)
        {
            foreach (var barcode in ozon[index].Barcodes)
            {
                var normalized = Normalize(barcode);
                if (normalized is not null)
                {
                    AddIndex(ozonByBarcode, normalized, index);
                }
            }

            var vendorCode = Normalize(ozon[index].VendorCode);
            if (vendorCode is not null)
            {
                AddIndex(ozonByVendorCode, vendorCode, index);
            }
        }

        var candidates = new List<Candidate>();
        var dismissedSkipped = 0;
        foreach (var wbProduct in wb)
        {
            var matchedOzon = new Dictionary<int, ProductLinkMatchRule>();
            foreach (var rawBarcode in wbProduct.Barcodes)
            {
                var barcode = Normalize(rawBarcode);
                if (barcode is null || !ozonByBarcode.TryGetValue(barcode, out var indexes))
                {
                    continue;
                }

                foreach (var index in indexes)
                {
                    matchedOzon[index] = ProductLinkMatchRule.Barcode;
                }
            }

            var wbVendorCode = Normalize(wbProduct.VendorCode);
            if (wbVendorCode is not null && ozonByVendorCode.TryGetValue(wbVendorCode, out var codeIndexes))
            {
                foreach (var index in codeIndexes)
                {
                    matchedOzon.TryAdd(index, ProductLinkMatchRule.VendorCode);
                }
            }

            foreach (var (ozonIndex, rule) in matchedOzon)
            {
                var ozonProduct = ozon[ozonIndex];
                if (unlinkedPairs.Contains(new ProductLinkPair(wbProduct.Id, ozonProduct.Id)))
                {
                    dismissedSkipped++;
                    continue;
                }

                candidates.Add(new Candidate(
                    wbProduct.Id,
                    ozonProduct.Id,
                    wbProduct.ExternalId,
                    ozonProduct.ExternalId,
                    rule));
            }
        }

        var wbDegrees = new Dictionary<Guid, int>();
        var ozonDegrees = new Dictionary<Guid, int>();
        foreach (var candidate in candidates)
        {
            Increment(wbDegrees, candidate.WbProductId);
            Increment(ozonDegrees, candidate.OzonProductId);
        }

        var ambiguousProducts = new HashSet<Guid>();
        foreach (var (productId, degree) in wbDegrees)
        {
            if (degree > 1)
            {
                ambiguousProducts.Add(productId);
            }
        }

        foreach (var (productId, degree) in ozonDegrees)
        {
            if (degree > 1)
            {
                ambiguousProducts.Add(productId);
            }
        }

        var suggestions = candidates
            .Where(candidate => !ambiguousProducts.Contains(candidate.WbProductId)
                && !ambiguousProducts.Contains(candidate.OzonProductId))
            .OrderBy(candidate => candidate.WbExternalId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.OzonExternalId, StringComparer.Ordinal)
            .Select(candidate => new ProductMatchSuggestion(
                candidate.WbProductId,
                candidate.OzonProductId,
                candidate.Rule))
            .ToList();

        return new ProductMatchPlan(suggestions, ambiguousProducts.Count, dismissedSkipped);
    }

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    private static void AddIndex(Dictionary<string, List<int>> index, string key, int value)
    {
        if (!index.TryGetValue(key, out var list))
        {
            list = [];
            index[key] = list;
        }

        list.Add(value);
    }

    private static void Increment(Dictionary<Guid, int> degrees, Guid key)
        => degrees[key] = degrees.TryGetValue(key, out var current) ? current + 1 : 1;

    private readonly record struct Candidate(
        Guid WbProductId,
        Guid OzonProductId,
        string WbExternalId,
        string OzonExternalId,
        ProductLinkMatchRule Rule);
}
