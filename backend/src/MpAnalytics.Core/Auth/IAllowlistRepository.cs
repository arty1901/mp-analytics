namespace MpAnalytics.Core.Auth;

public interface IAllowlistRepository
{
    Task<IReadOnlyList<AllowedUser>> ListActiveWithTelegramUserIdAsync(
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AllowedUser>> ListActiveTelegramRecipientsAsync(
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<AllowedUser?> FindByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<AllowedUser?> FindByTelegramUserIdAsync(
        long telegramUserId,
        CancellationToken cancellationToken);

    Task<AllowedUser?> TryBindTelegramUserAsync(
        string normalizedUsername,
        long telegramUserId,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<AllowedUser> GetOrCreateAsync(
        string normalizedUsername,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<bool> RevokeTokensAsync(
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}
