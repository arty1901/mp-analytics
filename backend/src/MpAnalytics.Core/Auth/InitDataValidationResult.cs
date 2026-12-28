namespace MpAnalytics.Core.Auth;

public enum InitDataValidationError
{
    None,
    EmptyInitData,
    Malformed,
    MissingHash,
    InvalidHash,
    MissingAuthDate,
    AuthDateExpired,
    AuthDateInFuture,
    MissingUser,
    InvalidUser,
}

public sealed record InitDataValidationResult
{
    private InitDataValidationResult()
    {
    }

    public required InitDataValidationError Error { get; init; }

    public bool IsValid => Error == InitDataValidationError.None;

    public TelegramUser? User { get; init; }

    public string? QueryId { get; init; }

    public DateTimeOffset? AuthDate { get; init; }

    public static InitDataValidationResult Valid(
        TelegramUser user,
        string? queryId,
        DateTimeOffset authDate)
        => new()
        {
            Error = InitDataValidationError.None,
            User = user,
            QueryId = queryId,
            AuthDate = authDate,
        };

    public static InitDataValidationResult Invalid(InitDataValidationError error)
        => new() { Error = error };
}
