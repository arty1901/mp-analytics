using MpAnalytics.Core.Audit;

namespace MpAnalytics.UnitTests.Audit;

public sealed class AuditLogEntryTests
{
    [Fact]
    public void Create_NormalizesValuesAndGeneratesVersion7Id()
    {
        var occurredAt = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.FromHours(3));

        var entry = AuditLogEntry.Create(
            Guid.Empty,
            "  costs.updated  ",
            occurredAt,
            entityType: "  sku ",
            entityId: " SKU-1 ",
            details: "  note ",
            correlationId: " corr-1 ");

        Assert.Equal(7, entry.Id.Version);
        Assert.Null(entry.ActorUserId);
        Assert.Equal("costs.updated", entry.Action);
        Assert.Equal("sku", entry.EntityType);
        Assert.Equal("SKU-1", entry.EntityId);
        Assert.Equal("note", entry.Details);
        Assert.Equal("corr-1", entry.CorrelationId);
        Assert.Equal(occurredAt.ToUniversalTime(), entry.OccurredAt);
    }

    [Fact]
    public void Create_EmptyAction_Throws()
    {
        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(
            actorUserId: null,
            action: "  ",
            occurredAt: DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Create_TooLongDetails_Throws()
    {
        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(
            actorUserId: null,
            action: AuditActions.CostUpdated,
            occurredAt: DateTimeOffset.UtcNow,
            details: new string('x', AuditLogEntry.DetailsMaxLength + 1)));
    }
}
