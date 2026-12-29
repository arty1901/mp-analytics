using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Auth;
using Npgsql;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AllowedUserRepository(AppDbContext dbContext) : IAllowlistRepository
{
    public async Task<IReadOnlyList<AllowedUser>> ListActiveWithTelegramUserIdAsync(
        CancellationToken cancellationToken)
        => await dbContext.AllowedUsers
            .AsNoTracking()
            .Where(user => user.IsActive && user.TelegramUserId != null)
            .OrderBy(user => user.Username)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AllowedUser>> ListActiveTelegramRecipientsAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
        => await (
                from member in dbContext.WorkspaceMembers.AsNoTracking()
                join user in dbContext.AllowedUsers.AsNoTracking()
                    on member.UserId equals user.Id
                where member.WorkspaceId == workspaceId
                    && user.IsActive
                    && user.TelegramUserId != null
                    && dbContext.Workspaces.Any(workspace =>
                        workspace.Id == workspaceId && workspace.DeletedAt == null)
                orderby user.Username
                select user)
            .ToListAsync(cancellationToken);

    public Task<AllowedUser?> FindByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
        => dbContext.AllowedUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<AllowedUser?> FindByTelegramUserIdAsync(
        long telegramUserId,
        CancellationToken cancellationToken)
        => dbContext.AllowedUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                user => user.TelegramUserId == telegramUserId,
                cancellationToken);

    public async Task<AllowedUser?> TryBindTelegramUserAsync(
        string normalizedUsername,
        long telegramUserId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.AllowedUsers.FirstOrDefaultAsync(
            candidate => candidate.Username == normalizedUsername
                && candidate.IsActive
                && candidate.TelegramUserId == null,
            cancellationToken);
        if (user is null)
        {
            return null;
        }

        user.BindTelegramUserId(telegramUserId, now);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return user;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            dbContext.Entry(user).State = EntityState.Detached;
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.Entry(user).State = EntityState.Detached;
            return await dbContext.AllowedUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    candidate => candidate.TelegramUserId == telegramUserId,
                    cancellationToken);
        }
    }

    public async Task<bool> RevokeTokensAsync(
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var updatedAt = now.ToUniversalTime();
        var affected = await dbContext.AllowedUsers
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.TokenVersion, user => user.TokenVersion + 1)
                    .SetProperty(user => user.UpdatedAt, updatedAt),
                cancellationToken);
        return affected > 0;
    }

    public async Task<AllowedUser> GetOrCreateAsync(
        string normalizedUsername,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.AllowedUsers.FirstOrDefaultAsync(
            user => user.Username == normalizedUsername,
            cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var created = AllowedUser.Create(normalizedUsername, telegramUserId: null, now);
        dbContext.AllowedUsers.Add(created);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            dbContext.Entry(created).State = EntityState.Detached;
            var concurrentlyCreated = await dbContext.AllowedUsers.FirstOrDefaultAsync(
                user => user.Username == normalizedUsername,
                cancellationToken);
            if (concurrentlyCreated is not null)
            {
                return concurrentlyCreated;
            }

            throw new InvalidOperationException(
                "Failed to create or load the allowed user.",
                exception);
        }
    }
}
