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
