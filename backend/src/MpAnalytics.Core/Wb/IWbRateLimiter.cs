namespace MpAnalytics.Core.Wb;

public enum WbRateLimitedMethod
{
    Cards,
    Prices,
    Stocks,
    Orders,
    Sales,
    Ads,
}

public interface IWbRateLimiter
{
    Task WaitAsync(WbRateLimitedMethod method, CancellationToken cancellationToken);
}
