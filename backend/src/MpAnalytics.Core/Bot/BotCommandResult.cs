namespace MpAnalytics.Core.Bot;

public enum TelegramBotOutcome
{
    Handled,
    Unauthorized,
    Ignored,
}

public sealed record BotCommandResult(
    TelegramBotOutcome Outcome,
    string? Command,
    Guid? AllowedUserId = null);
