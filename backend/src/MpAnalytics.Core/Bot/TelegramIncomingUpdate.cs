namespace MpAnalytics.Core.Bot;

public sealed record TelegramIncomingUpdate(long UpdateId, long ChatId, long UserId, string? Text);
