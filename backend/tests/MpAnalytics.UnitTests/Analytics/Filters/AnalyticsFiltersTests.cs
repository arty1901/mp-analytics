using MpAnalytics.Core.Analytics;

namespace MpAnalytics.UnitTests.Analytics.Filters;

public sealed class AnalyticsFiltersTests
{
    [Theory]
    [InlineData("SKU-A", null, "sku-a", true)]
    [InlineData(null, "EXT-1", "ext-1", true)]
    [InlineData(" SKU-A ", "EXT-1", "sku-a", true)]
    [InlineData("SKU-A", "EXT-1", "SKU-A2", false)]
    [InlineData("SKU-A2", "EXT-1", "SKU-A", false)]
    [InlineData("SKU-A2", "EXT-1", "SKU-", false)]
    [InlineData("SKU-A", "EXT-1", null, true)]
    [InlineData("SKU-A", "EXT-1", "  ", true)]
    public void MatchesSku_UsesExactCaseInsensitiveMatch(
        string? vendorCode,
        string? externalId,
        string? filter,
        bool expected)
    {
        Assert.Equal(expected, AnalyticsFilters.MatchesSku(vendorCode, externalId, filter));
    }
}
