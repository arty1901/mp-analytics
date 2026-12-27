namespace MpAnalytics.Core.Bot;

public sealed class TelegramApiException : Exception
{
    public TelegramApiException(string message, int? statusCode = null)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
