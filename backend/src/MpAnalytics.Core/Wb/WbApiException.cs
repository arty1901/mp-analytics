namespace MpAnalytics.Core.Wb;

public sealed class WbApiException : Exception
{
    public WbApiException(int? statusCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
