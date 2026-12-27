namespace MpAnalytics.Contracts.Wb;

public sealed record WbTokenRequest(string? Token);

public sealed record WbTokenStatusResponse(
    bool Configured,
    bool IsActive,
    DateTimeOffset? UpdatedAt);
