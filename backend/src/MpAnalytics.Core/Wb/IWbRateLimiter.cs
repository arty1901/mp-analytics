namespace MpAnalytics.Core.Wb;

public enum WbRateLimitedMethod
{
    Cards,
    Prices,
    Stocks,
    Orders,
    Sales,
    Ads,
    Funnel,
    Reviews,
    Questions,
    Search,
    Finance,
    Supplies,
}

public interface IWbRateLimiter
{
    Task WaitAsync(WbRateLimitedMethod method, CancellationToken cancellationToken);
}
