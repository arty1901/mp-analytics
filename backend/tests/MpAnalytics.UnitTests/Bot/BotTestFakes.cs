using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.UnitTests.Bot;

internal sealed class FakeAllowlistRepository : IAllowlistRepository
{
    public AllowedUser? User { get; set; }

    public List<AllowedUser> ActiveRecipients { get; } = [];

    public int ListCalls { get; private set; }

    public long? LastTelegramUserId { get; private set; }

    public Task<AllowedUser?> FindByTelegramUserIdAsync(
        long telegramUserId,
        CancellationToken cancellationToken)
    {
        LastTelegramUserId = telegramUserId;
        return Task.FromResult(User is { } user && user.TelegramUserId == telegramUserId ? user : null);
    }

    public Task<IReadOnlyList<AllowedUser>> ListActiveWithTelegramUserIdAsync(
        CancellationToken cancellationToken)
    {
        ListCalls++;
        IReadOnlyList<AllowedUser> recipients = ActiveRecipients;
        return Task.FromResult(recipients);
    }

    public Task<AllowedUser?> TryBindTelegramUserAsync(
        string normalizedUsername,
        long telegramUserId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => Task.FromResult<AllowedUser?>(null);

    public Task<AllowedUser> GetOrCreateAsync(
        string normalizedUsername,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();
}

internal sealed class FakeTelegramMessenger : ITelegramMessenger
{
    public List<(long ChatId, string Text)> Messages { get; } = [];

    public List<(long ChatId, string FileName, byte[] Content, string? Caption)> Documents { get; } = [];

    public Exception? MessageException { get; set; }

    public Exception? DocumentException { get; set; }

    public HashSet<long> FailingChatIds { get; } = [];

    public Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        if (MessageException is { } exception)
        {
            throw exception;
        }

        if (FailingChatIds.Contains(chatId))
        {
            throw new TelegramApiException("Telegram API request failed.", 500);
        }

        Messages.Add((chatId, text));
        return Task.CompletedTask;
    }

    public Task SendDocumentAsync(
        long chatId,
        string fileName,
        byte[] content,
        string? caption,
        CancellationToken cancellationToken)
    {
        if (DocumentException is { } exception)
        {
            throw exception;
        }

        Documents.Add((chatId, fileName, content, caption));
        return Task.CompletedTask;
    }
}

internal sealed class FakeAiAssistant : IAiAssistant, IWeeklyInsightsGenerator
{
    public List<AiAskCommand> Commands { get; } = [];

    public Func<AiAskCommand, AiAskResult>? AskHandler { get; set; }

    public AiInsightResult Insight { get; set; } = new(
        "Инсайт ИИ",
        Fallback: false,
        new AiTokenUsage(10, 5, 15));

    public Exception? InsightFailure { get; set; }

    public int InsightCalls { get; private set; }

    public List<(DateOnly From, DateOnly To)> InsightPeriods { get; } = [];

    public Task<AiAskResult> AskAsync(AiAskCommand command, CancellationToken cancellationToken)
    {
        Commands.Add(command);
        var result = AskHandler?.Invoke(command) ?? AiAskResult.Answered(Answer("Ответ ИИ"));
        return Task.FromResult(result);
    }

    public Task<AiInsightResult> GenerateWeeklyInsightsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        InsightCalls++;
        InsightPeriods.Add((fromDate, toDate));
        if (InsightFailure is { } exception)
        {
            throw exception;
        }

        return Task.FromResult(Insight);
    }

    public static AiAnswer Answer(
        string text,
        AiTable? table = null,
        bool fallback = false,
        bool cached = false)
        => new(
            text,
            table,
            ["get_kpi"],
            new AiUsageSummary(new AiTokenUsage(10, 5, 15), 1, 50),
            cached,
            fallback,
            new DateOnly(2026, 12, 22),
            new DateOnly(2026, 12, 28),
            Marketplace: null,
            new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero));
}
