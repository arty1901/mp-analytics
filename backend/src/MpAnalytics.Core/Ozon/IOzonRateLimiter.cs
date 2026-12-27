namespace MpAnalytics.Core.Ozon;

public enum OzonRateLimitedMethod
{
    Products,
    ProductInfo,
    Prices,
    Stocks,
    Postings,
    Ads,
    Funnel,
    Reviews,
    Questions,
    Search,
    Finance,
    Supplies,
    Competitors,
}

public interface IOzonRateLimiter
{
    Task WaitAsync(OzonRateLimitedMethod method, CancellationToken cancellationToken);
}
