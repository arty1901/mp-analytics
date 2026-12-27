namespace MpAnalytics.Core.Ozon;

public sealed class OzonApiException : Exception
{
    public OzonApiException(int? statusCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
