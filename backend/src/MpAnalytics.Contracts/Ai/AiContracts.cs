namespace MpAnalytics.Contracts.Ai;

public sealed record AskAiRequest(
    string? Question,
    string? Context = null,
    string? From = null,
    string? To = null,
    string? Marketplace = null);

public sealed record AiTableColumnResponse(string Key, string Label, string Format);

public sealed record AiTableResponse(
    string Title,
    IReadOnlyList<AiTableColumnResponse> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, string>> Rows);

public sealed record AiUsageResponse(
    int PromptTokens,
    int CompletionTokens,
    int TotalTokens,
    int QuestionsToday,
    int DailyLimit);

public sealed record AskAiResponse(
    string Answer,
    AiTableResponse? Table,
    IReadOnlyList<string> Tools,
    AiUsageResponse Usage,
    bool Cached,
    bool Fallback,
    DateOnly From,
    DateOnly To,
    string? Marketplace,
    DateTimeOffset GeneratedAt);
