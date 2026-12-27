namespace MpAnalytics.Contracts.Ozon;

public sealed record OzonCredentialsRequest(
    string? ClientId,
    string? ApiKey,
    string? PerformanceApiKey);

public sealed record OzonCredentialsStatusResponse(
    bool Configured,
    bool IsActive,
    bool HasPerformanceKey,
    DateTimeOffset? UpdatedAt);
