namespace MpAnalytics.Core.Catalog;

public sealed class ProductLink
{
    private ProductLink()
    {
    }

    private ProductLink(
        Guid id,
        Guid wbProductId,
        Guid ozonProductId,
        ProductLinkStatus status,
        ProductLinkMatchRule matchRule,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? confirmedAt)
    {
        Id = id;
        WbProductId = wbProductId;
        OzonProductId = ozonProductId;
        Status = status;
        MatchRule = matchRule;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        ConfirmedAt = confirmedAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid WbProductId { get; private set; }

    public Guid OzonProductId { get; private set; }

    public ProductLinkStatus Status { get; private set; }

    public ProductLinkMatchRule MatchRule { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public bool IsActive => Status != ProductLinkStatus.Unlinked;

    public static ProductLink CreateSuggested(
        Guid wbProductId,
        Guid ozonProductId,
        ProductLinkMatchRule rule,
        DateTimeOffset now)
    {
        EnsureProducts(wbProductId, ozonProductId);
        if (rule == ProductLinkMatchRule.Manual)
        {
            throw new ArgumentException("Suggested link cannot use manual rule.", nameof(rule));
        }

        return new ProductLink(
            Guid.CreateVersion7(),
            wbProductId,
            ozonProductId,
            ProductLinkStatus.Suggested,
            rule,
            now,
            now,
            confirmedAt: null);
    }

    public static ProductLink CreateManual(
        Guid wbProductId,
        Guid ozonProductId,
        DateTimeOffset now)
    {
        EnsureProducts(wbProductId, ozonProductId);
        return new ProductLink(
            Guid.CreateVersion7(),
            wbProductId,
            ozonProductId,
            ProductLinkStatus.Confirmed,
            ProductLinkMatchRule.Manual,
            now,
            now,
            now);
    }

    public void Confirm(DateTimeOffset now)
    {
        if (Status != ProductLinkStatus.Suggested)
        {
            throw new InvalidOperationException("Only suggested product link can be confirmed.");
        }

        Status = ProductLinkStatus.Confirmed;
        ConfirmedAt = now;
        UpdatedAt = now;
    }

    public void Unlink(DateTimeOffset now)
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Product link is already unlinked.");
        }

        Status = ProductLinkStatus.Unlinked;
        UpdatedAt = now;
    }

    private static void EnsureProducts(Guid wbProductId, Guid ozonProductId)
    {
        if (wbProductId == Guid.Empty)
        {
            throw new ArgumentException("WB product id must not be empty.", nameof(wbProductId));
        }

        if (ozonProductId == Guid.Empty)
        {
            throw new ArgumentException("Ozon product id must not be empty.", nameof(ozonProductId));
        }

        if (wbProductId == ozonProductId)
        {
            throw new ArgumentException("Products must be different.", nameof(ozonProductId));
        }
    }
}
