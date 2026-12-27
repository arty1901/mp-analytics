namespace MpAnalytics.Api.Startup;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public int AuthPermitLimit { get; set; } = 20;

    public int AuthWindowSeconds { get; set; } = 60;

    public int WebhookPermitLimit { get; set; } = 300;

    public int WebhookWindowSeconds { get; set; } = 60;

    public int ApiPermitLimit { get; set; } = 600;

    public int ApiWindowSeconds { get; set; } = 60;

    public long MaxRequestBodyBytes { get; set; } = 1_048_576;

    public void Validate()
    {
        RequirePositive(AuthPermitLimit, nameof(AuthPermitLimit));
        RequirePositive(AuthWindowSeconds, nameof(AuthWindowSeconds));
        RequirePositive(WebhookPermitLimit, nameof(WebhookPermitLimit));
        RequirePositive(WebhookWindowSeconds, nameof(WebhookWindowSeconds));
        RequirePositive(ApiPermitLimit, nameof(ApiPermitLimit));
        RequirePositive(ApiWindowSeconds, nameof(ApiWindowSeconds));
        if (MaxRequestBodyBytes <= 0)
        {
            throw new InvalidOperationException(
                $"RateLimiting:{nameof(MaxRequestBodyBytes)} must be positive.");
        }
    }

    private static void RequirePositive(int value, string name)
    {
        if (value <= 0)
        {
            throw new InvalidOperationException($"RateLimiting:{name} must be positive.");
        }
    }
}
