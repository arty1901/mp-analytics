namespace MpAnalytics.Core.Auth;

public sealed class AllowedUser
{
    private AllowedUser()
    {
        Username = string.Empty;
    }

    private AllowedUser(
        Guid id,
        string username,
        long? telegramUserId,
        bool isActive,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        Username = username;
        TelegramUserId = telegramUserId;
        IsActive = isActive;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public string Username { get; private set; }

    public long? TelegramUserId { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static AllowedUser Create(
        string normalizedUsername,
        long? telegramUserId,
        DateTimeOffset now,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(normalizedUsername)
            || normalizedUsername.StartsWith('@')
            || !string.Equals(normalizedUsername, normalizedUsername.Trim(), StringComparison.Ordinal)
            || !string.Equals(normalizedUsername, normalizedUsername.ToLowerInvariant(), StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Username must be normalized: trimmed, lower-case and without a leading '@'.",
                nameof(normalizedUsername));
        }

        return new AllowedUser(
            Guid.CreateVersion7(),
            normalizedUsername,
            telegramUserId,
            isActive,
            now,
            now);
    }

    public void BindTelegramUserId(long telegramUserId, DateTimeOffset now)
    {
        if (telegramUserId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(telegramUserId),
                telegramUserId,
                "Telegram user ID must be positive.");
        }

        if (TelegramUserId is not null)
        {
            throw new InvalidOperationException("Telegram user ID is already bound.");
        }

        TelegramUserId = telegramUserId;
        UpdatedAt = now;
    }
}
