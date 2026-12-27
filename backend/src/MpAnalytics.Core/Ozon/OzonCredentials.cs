namespace MpAnalytics.Core.Ozon;

public sealed record OzonCredentials(
    string ClientId,
    string ApiKey,
    string? PerformanceApiKey = null);
