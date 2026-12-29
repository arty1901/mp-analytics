namespace MpAnalytics.Core.Catalog;

public sealed class ProductLinkHistory
{
    private ProductLinkHistory()
    {
    }

    private ProductLinkHistory(
        Guid id,
        Guid linkId,
        ProductLinkHistoryAction action,
        ProductLinkMatchRule matchRule,
        Guid? actorUserId,
        DateTimeOffset createdAt)
    {
        Id = id;
        LinkId = linkId;
        Action = action;
        MatchRule = matchRule;
        ActorUserId = actorUserId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid LinkId { get; private set; }

    public ProductLinkHistoryAction Action { get; private set; }

    public ProductLinkMatchRule MatchRule { get; private set; }

    public Guid? ActorUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static ProductLinkHistory Create(
        Guid linkId,
        ProductLinkHistoryAction action,
        ProductLinkMatchRule matchRule,
        Guid? actorUserId,
        DateTimeOffset now)
    {
        if (linkId == Guid.Empty)
        {
            throw new ArgumentException("Link id must not be empty.", nameof(linkId));
        }

        return new ProductLinkHistory(
            Guid.CreateVersion7(),
            linkId,
            action,
            matchRule,
            actorUserId is { } actor && actor != Guid.Empty ? actor : null,
            now);
    }
}
