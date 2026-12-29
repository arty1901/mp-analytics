using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Ai;

public enum AiAskStatus
{
    Answered,
    LimitExceeded,
    InvalidQuestion,
}

public enum AiColumnFormat
{
    Text,
    Money,
    Count,
    Percent,
    Number,
    Date,
}

public sealed record AiTableColumn(string Key, string Label, AiColumnFormat Format);

public sealed record AiTable(
    string Title,
    IReadOnlyList<AiTableColumn> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, string>> Rows);

public sealed record AiTokenUsage(int PromptTokens, int CompletionTokens, int TotalTokens);

public sealed record AiUsageSummary(AiTokenUsage Tokens, int QuestionsToday, int DailyLimit);

public sealed record AiAnswer(
    string Text,
    AiTable? Table,
    IReadOnlyList<string> Tools,
    AiUsageSummary Usage,
    bool Cached,
    bool Fallback,
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    DateTimeOffset GeneratedAt);

public sealed record AiAskCommand(
    Guid WorkspaceId,
    Guid UserId,
    string Question,
    string? Context,
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    long? NotifyChatId = null);

public sealed record AiAskResult(AiAskStatus Status, AiAnswer? Answer = null)
{
    public static AiAskResult Answered(AiAnswer answer) => new(AiAskStatus.Answered, answer);

    public static AiAskResult LimitExceeded() => new(AiAskStatus.LimitExceeded);

    public static AiAskResult InvalidQuestion() => new(AiAskStatus.InvalidQuestion);
}

public sealed record AiInsightResult(string Text, bool Fallback, AiTokenUsage Tokens);

public interface IAiAssistant
{
    Task<AiAskResult> AskAsync(AiAskCommand command, CancellationToken cancellationToken);

    Task<AiInsightResult> GenerateWeeklyInsightsAsync(
        Guid workspaceId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);
}

public interface IWeeklyInsightsGenerator
{
    Task<AiInsightResult> GenerateWeeklyInsightsAsync(
        Guid workspaceId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);
}

public sealed record AiUsageConsumeResult(bool Allowed, int QuestionsToday, int DailyLimit);

public interface IAiUsageRepository
{
    Task<AiUsageConsumeResult> TryConsumeQuestionAsync(
        Guid workspaceId,
        Guid userId,
        DateOnly day,
        int dailyLimit,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task AddTokensAsync(
        Guid workspaceId,
        Guid userId,
        DateOnly day,
        long promptTokens,
        long completionTokens,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}

public interface IAiMessageRepository
{
    Task AddAsync(AiMessage message, CancellationToken cancellationToken);
}

public sealed class AiMessage
{
    public const int MaxContextLength = 64;
    public const int MaxToolsLength = 256;
    public const int MaxModelLength = 64;

    private AiMessage(
        Guid id,
        Guid workspaceId,
        Guid? userId,
        string question,
        string? context,
        string answer,
        string tools,
        string model,
        int promptTokens,
        int completionTokens,
        int totalTokens,
        bool cached,
        bool fallback,
        int durationMs,
        DateOnly periodFrom,
        DateOnly periodTo,
        Marketplace? marketplace,
        DateTimeOffset createdAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        UserId = userId;
        Question = question;
        Context = context;
        Answer = answer;
        Tools = tools;
        Model = model;
        PromptTokens = promptTokens;
        CompletionTokens = completionTokens;
        TotalTokens = totalTokens;
        Cached = cached;
        Fallback = fallback;
        DurationMs = durationMs;
        PeriodFrom = periodFrom;
        PeriodTo = periodTo;
        Marketplace = marketplace;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; private set; }

    public Guid? UserId { get; }

    public string Question { get; }

    public string? Context { get; }

    public string Answer { get; }

    public string Tools { get; }

    public string Model { get; }

    public int PromptTokens { get; }

    public int CompletionTokens { get; }

    public int TotalTokens { get; }

    public bool Cached { get; }

    public bool Fallback { get; }

    public int DurationMs { get; }

    public DateOnly PeriodFrom { get; }

    public DateOnly PeriodTo { get; }

    public Marketplace? Marketplace { get; }

    public DateTimeOffset CreatedAt { get; }

    public static AiMessage Create(
        Guid workspaceId,
        Guid? userId,
        string question,
        string? context,
        string answer,
        IReadOnlyList<string> tools,
        string model,
        AiTokenUsage tokens,
        bool cached,
        bool fallback,
        int durationMs,
        DateOnly periodFrom,
        DateOnly periodTo,
        Marketplace? marketplace,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(tokens);
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace id must not be empty.", nameof(workspaceId));
        }

        var normalizedQuestion = question?.Trim() ?? string.Empty;
        var normalizedAnswer = answer?.Trim() ?? string.Empty;
        if (normalizedQuestion.Length == 0 || normalizedAnswer.Length == 0)
        {
            throw new ArgumentException("AI question and answer must not be empty.");
        }

        var normalizedTools = string.Join(',', tools.Where(name => !string.IsNullOrWhiteSpace(name)));
        if (normalizedTools.Length > MaxToolsLength)
        {
            normalizedTools = normalizedTools[..MaxToolsLength];
        }

        return new AiMessage(
            Guid.CreateVersion7(),
            workspaceId,
            userId is { } id && id != Guid.Empty ? id : null,
            normalizedQuestion,
            NormalizeContext(context),
            normalizedAnswer,
            normalizedTools,
            NormalizeModel(model),
            Math.Max(0, tokens.PromptTokens),
            Math.Max(0, tokens.CompletionTokens),
            Math.Max(0, tokens.TotalTokens),
            cached,
            fallback,
            Math.Max(0, durationMs),
            periodFrom,
            periodTo,
            marketplace,
            createdAt);
    }

    private static string? NormalizeContext(string? context)
    {
        if (string.IsNullOrWhiteSpace(context))
        {
            return null;
        }

        var trimmed = context.Trim();
        return trimmed.Length > MaxContextLength ? trimmed[..MaxContextLength] : trimmed;
    }

    private static string NormalizeModel(string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return "unknown";
        }

        var trimmed = model.Trim();
        return trimmed.Length > MaxModelLength ? trimmed[..MaxModelLength] : trimmed;
    }
}
