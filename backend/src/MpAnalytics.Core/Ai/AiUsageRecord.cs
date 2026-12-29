namespace MpAnalytics.Core.Ai;

public sealed class AiUsageRecord
{
    private AiUsageRecord()
    {
    }

    private AiUsageRecord(Guid id, Guid userId, DateOnly usageDate, DateTimeOffset now)
    {
        Id = id;
        UserId = userId;
        UsageDate = usageDate;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public DateOnly UsageDate { get; private set; }

    public int QuestionCount { get; private set; }

    public long PromptTokens { get; private set; }

    public long CompletionTokens { get; private set; }

    public long TotalTokens { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static AiUsageRecord Create(Guid userId, DateOnly usageDate, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id must not be empty.", nameof(userId));
        }

        return new AiUsageRecord(Guid.CreateVersion7(), userId, usageDate, now);
    }
}
