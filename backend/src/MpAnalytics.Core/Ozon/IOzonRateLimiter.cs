namespace MpAnalytics.Core.Ozon;

public enum OzonRateLimitedMethod
{
    Products,
    ProductInfo,
    Prices,
    Stocks,
    Postings,
}

public interface IOzonRateLimiter
{
    Task WaitAsync(OzonRateLimitedMethod method, CancellationToken cancellationToken);
}
