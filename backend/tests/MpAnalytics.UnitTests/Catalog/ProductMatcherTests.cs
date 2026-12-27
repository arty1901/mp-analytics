using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.UnitTests.Catalog;

public sealed class ProductMatcherTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);
    private static readonly Guid AccountId = Guid.CreateVersion7();

    [Fact]
    public void Match_ByVendorCode_IgnoresCaseAndWhitespace()
    {
        var wb = WbProduct("  TSH-01  ", "111");
        var ozon = OzonProduct("tsh-01", "222");

        var plan = ProductMatcher.Match([wb], [ozon], NoUnlinkedPairs());

        var suggestion = Assert.Single(plan.Suggestions);
        Assert.Equal(new ProductMatchSuggestion(wb.Id, ozon.Id, ProductLinkMatchRule.VendorCode), suggestion);
        Assert.Equal(0, plan.AmbiguousSkipped);
        Assert.Equal(0, plan.DismissedSkipped);
    }

    [Fact]
    public void Match_ByBarcode_WhenVendorCodesDiffer()
    {
        var wb = WbProduct("WB-ONLY", " 2000000000001 ");
        var ozon = OzonProduct("OZ-ONLY", "2000000000001");

        var plan = ProductMatcher.Match([wb], [ozon], NoUnlinkedPairs());

        var suggestion = Assert.Single(plan.Suggestions);
        Assert.Equal(new ProductMatchSuggestion(wb.Id, ozon.Id, ProductLinkMatchRule.Barcode), suggestion);
    }

    [Fact]
    public void Match_BarcodeTakesPriorityOverVendorCode_ForSamePair()
    {
        var wb = WbProduct("SAME", "2000000000001");
        var ozon = OzonProduct("SAME", "2000000000001");

        var plan = ProductMatcher.Match([wb], [ozon], NoUnlinkedPairs());

        var suggestion = Assert.Single(plan.Suggestions);
        Assert.Equal(ProductLinkMatchRule.Barcode, suggestion.Rule);
    }

    [Fact]
    public void Match_WbProductWithTwoCandidates_IsSkippedAsAmbiguous()
    {
        var wb = WbProduct("SAME", "111");
        var ozonByVendorCode = OzonProduct("SAME", "222");
        var ozonByBarcode = OzonProduct("OTHER", "111");

        var plan = ProductMatcher.Match([wb], [ozonByVendorCode, ozonByBarcode], NoUnlinkedPairs());

        Assert.Empty(plan.Suggestions);
        Assert.Equal(1, plan.AmbiguousSkipped);
    }

    [Fact]
    public void Match_OzonProductWithTwoCandidates_IsSkippedAsAmbiguous()
    {
        var wb1 = WbProduct("SAME", null);
        var wb2 = WbProduct("same", null);
        var ozon = OzonProduct("SAME", null);

        var plan = ProductMatcher.Match([wb1, wb2], [ozon], NoUnlinkedPairs());

        Assert.Empty(plan.Suggestions);
        Assert.Equal(1, plan.AmbiguousSkipped);
    }

    [Fact]
    public void Match_CrossAmbiguity_CountsAllAmbiguousProducts()
    {
        var wb1 = WbProduct("SHARED", null);
        var wb2 = WbProduct("shared", null);
        var ozon1 = OzonProduct("SHARED", null);
        var ozon2 = OzonProduct(" shared ", null);

        var plan = ProductMatcher.Match([wb1, wb2], [ozon1, ozon2], NoUnlinkedPairs());

        Assert.Empty(plan.Suggestions);
        Assert.Equal(4, plan.AmbiguousSkipped);
    }

    [Fact]
    public void Match_DismissedPair_IsSkippedAndDoesNotBlockOtherCandidates()
    {
        var wb = WbProduct("SAME", "111");
        var ozonByVendorCode = OzonProduct("SAME", "222");
        var ozonByBarcode = OzonProduct("OTHER", "111");
        var unlinked = new HashSet<ProductLinkPair>
        {
            new(wb.Id, ozonByBarcode.Id),
        };

        var plan = ProductMatcher.Match([wb], [ozonByVendorCode, ozonByBarcode], unlinked);

        var suggestion = Assert.Single(plan.Suggestions);
        Assert.Equal(new ProductMatchSuggestion(wb.Id, ozonByVendorCode.Id, ProductLinkMatchRule.VendorCode), suggestion);
        Assert.Equal(1, plan.DismissedSkipped);
        Assert.Equal(0, plan.AmbiguousSkipped);
    }

    [Fact]
    public void Match_EmptyVendorCodesAndBarcodes_DoNotMatch()
    {
        var wb = WbProduct("   ", null);
        var ozon = OzonProduct(null, "   ");

        var plan = ProductMatcher.Match([wb], [ozon], NoUnlinkedPairs());

        Assert.Empty(plan.Suggestions);
        Assert.Equal(0, plan.AmbiguousSkipped);
    }

    [Fact]
    public void Match_ProducesDeterministicOrderAndUniqueProducts()
    {
        var wb1 = WbProduct("A-1", null);
        var wb2 = WbProduct("A-2", null);
        var ozon1 = OzonProduct("A-1", null);
        var ozon2 = OzonProduct("a-2", null);

        var first = ProductMatcher.Match([wb2, wb1], [ozon2, ozon1], NoUnlinkedPairs());
        var second = ProductMatcher.Match([wb1, wb2], [ozon1, ozon2], NoUnlinkedPairs());

        Assert.Equal(2, first.Suggestions.Count);
        Assert.Equal(
            first.Suggestions.Select(item => (item.WbProductId, item.OzonProductId, item.Rule)),
            second.Suggestions.Select(item => (item.WbProductId, item.OzonProductId, item.Rule)));
        Assert.Equal(2, first.Suggestions.Select(item => item.WbProductId).Distinct().Count());
        Assert.Equal(2, first.Suggestions.Select(item => item.OzonProductId).Distinct().Count());
    }

    [Fact]
    public void Match_IgnoresProductsOfOtherMarketplaces()
    {
        var wbAsOzon = ProductWithMarketplace(Marketplace.Ozon, "SAME", null);
        var ozon = OzonProduct("SAME", null);

        var plan = ProductMatcher.Match([wbAsOzon], [ozon], NoUnlinkedPairs());

        Assert.Empty(plan.Suggestions);
    }

    private static HashSet<ProductLinkPair> NoUnlinkedPairs() => [];

    private static Product WbProduct(string? vendorCode, string? barcode)
        => ProductWithMarketplace(Marketplace.Wb, vendorCode, barcode);

    private static Product OzonProduct(string? vendorCode, string? barcode)
        => ProductWithMarketplace(Marketplace.Ozon, vendorCode, barcode);

    private static Product ProductWithMarketplace(
        Marketplace marketplace,
        string? vendorCode,
        string? barcode)
        => Product.Create(
            AccountId,
            marketplace,
            Guid.NewGuid().ToString("N"),
            vendorCode,
            barcode is null ? null : [barcode],
            title: null,
            brand: null,
            category: null,
            Now);
}
