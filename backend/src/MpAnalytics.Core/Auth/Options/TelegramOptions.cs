namespace MpAnalytics.Core.Auth;

public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    public string BotToken { get; set; } = string.Empty;

    public TimeSpan InitDataMaxAge { get; set; } = TimeSpan.FromHours(24);
}
