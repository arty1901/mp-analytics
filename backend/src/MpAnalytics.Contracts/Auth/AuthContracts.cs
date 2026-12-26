namespace MpAnalytics.Contracts.Auth;

public sealed record TelegramAuthRequest(string? InitData);

public sealed record AuthTokenResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    UserResponse User);

public sealed record UserResponse(
    Guid Id,
    string Username,
    long? TelegramUserId);
