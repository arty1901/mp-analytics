using MpAnalytics.Core.Catalog;

namespace MpAnalytics.UnitTests.Catalog;

public sealed class ProductLinkTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);
    private static readonly Guid WbId = Guid.CreateVersion7();
    private static readonly Guid OzonId = Guid.CreateVersion7();

    [Fact]
    public void CreateSuggested_CreatesActiveSuggestedLink()
    {
        var link = ProductLink.CreateSuggested(WbId, OzonId, ProductLinkMatchRule.VendorCode, Now);

        Assert.NotEqual(Guid.Empty, link.Id);
        Assert.Equal(WbId, link.WbProductId);
        Assert.Equal(OzonId, link.OzonProductId);
        Assert.Equal(ProductLinkStatus.Suggested, link.Status);
        Assert.Equal(ProductLinkMatchRule.VendorCode, link.MatchRule);
        Assert.Equal(Now, link.CreatedAt);
        Assert.Equal(Now, link.UpdatedAt);
        Assert.Null(link.ConfirmedAt);
        Assert.True(link.IsActive);
    }

    [Fact]
    public void CreateSuggested_WithManualRule_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            ProductLink.CreateSuggested(WbId, OzonId, ProductLinkMatchRule.Manual, Now));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Create_WithInvalidProductIds_Throws(bool invalidWb)
    {
        var wbId = invalidWb ? Guid.Empty : WbId;
        var ozonId = invalidWb ? OzonId : Guid.Empty;

        Assert.Throws<ArgumentException>(() =>
            ProductLink.CreateSuggested(wbId, ozonId, ProductLinkMatchRule.Barcode, Now));
        Assert.Throws<ArgumentException>(() => ProductLink.CreateManual(wbId, ozonId, Now));
    }

    [Fact]
    public void Create_WithSameProductIds_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            ProductLink.CreateManual(WbId, WbId, Now));
    }

    [Fact]
    public void CreateManual_CreatesConfirmedLinkWithManualRule()
    {
        var link = ProductLink.CreateManual(WbId, OzonId, Now);

        Assert.Equal(ProductLinkStatus.Confirmed, link.Status);
        Assert.Equal(ProductLinkMatchRule.Manual, link.MatchRule);
        Assert.Equal(Now, link.ConfirmedAt);
        Assert.True(link.IsActive);
    }

    [Fact]
    public void Confirm_SuggestedLink_TransitionsToConfirmed()
    {
        var link = ProductLink.CreateSuggested(WbId, OzonId, ProductLinkMatchRule.Barcode, Now);
        var confirmedAt = Now.AddMinutes(5);

        link.Confirm(confirmedAt);

        Assert.Equal(ProductLinkStatus.Confirmed, link.Status);
        Assert.Equal(confirmedAt, link.ConfirmedAt);
        Assert.Equal(confirmedAt, link.UpdatedAt);
        Assert.Equal(Now, link.CreatedAt);
    }

    [Fact]
    public void Confirm_AlreadyConfirmedOrUnlinked_Throws()
    {
        var confirmed = ProductLink.CreateManual(WbId, OzonId, Now);
        Assert.Throws<InvalidOperationException>(() => confirmed.Confirm(Now.AddMinutes(1)));

        var unlinked = ProductLink.CreateSuggested(WbId, OzonId, ProductLinkMatchRule.VendorCode, Now);
        unlinked.Unlink(Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => unlinked.Confirm(Now.AddMinutes(2)));
    }

    [Fact]
    public void Unlink_ActiveLink_TransitionsToUnlinked()
    {
        var link = ProductLink.CreateManual(WbId, OzonId, Now);
        var unlinkedAt = Now.AddMinutes(5);

        link.Unlink(unlinkedAt);

        Assert.Equal(ProductLinkStatus.Unlinked, link.Status);
        Assert.Equal(unlinkedAt, link.UpdatedAt);
        Assert.False(link.IsActive);
    }

    [Fact]
    public void Unlink_AlreadyUnlinked_Throws()
    {
        var link = ProductLink.CreateManual(WbId, OzonId, Now);
        link.Unlink(Now.AddMinutes(1));

        Assert.Throws<InvalidOperationException>(() => link.Unlink(Now.AddMinutes(2)));
    }

    [Fact]
    public void History_Create_NormalizesEmptyActor()
    {
        var history = ProductLinkHistory.Create(
            Guid.CreateVersion7(),
            ProductLinkHistoryAction.Suggested,
            ProductLinkMatchRule.VendorCode,
            Guid.Empty,
            Now);

        Assert.Null(history.ActorUserId);
        Assert.Equal(ProductLinkHistoryAction.Suggested, history.Action);
        Assert.Equal(Now, history.CreatedAt);
    }

    [Fact]
    public void History_Create_WithEmptyLinkId_Throws()
    {
        Assert.Throws<ArgumentException>(() => ProductLinkHistory.Create(
            Guid.Empty,
            ProductLinkHistoryAction.Suggested,
            ProductLinkMatchRule.VendorCode,
            null,
            Now));
    }
}
