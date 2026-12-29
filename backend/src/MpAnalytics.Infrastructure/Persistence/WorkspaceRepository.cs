using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class WorkspaceRepository(AppDbContext dbContext) : IWorkspaceRepository
{
    public Task<Workspace?> FindActiveByIdAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
        => dbContext.Workspaces.FirstOrDefaultAsync(
            workspace => workspace.Id == workspaceId && workspace.DeletedAt == null,
            cancellationToken);

    public async Task<IReadOnlyList<WorkspaceMembershipInfo>> ListMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken)
        => await (
                from member in dbContext.WorkspaceMembers.AsNoTracking()
                join workspace in dbContext.Workspaces.AsNoTracking()
                    on member.WorkspaceId equals workspace.Id
                where member.UserId == userId && workspace.DeletedAt == null
                orderby workspace.Name, workspace.Id
                select new WorkspaceMembershipInfo(
                    workspace.Id,
                    workspace.Name,
                    member.Role))
            .ToListAsync(cancellationToken);

    public Task<WorkspaceMember?> FindMembershipAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
        => dbContext.WorkspaceMembers.FirstOrDefaultAsync(
            member => member.WorkspaceId == workspaceId
                && member.UserId == userId
                && dbContext.Workspaces.Any(workspace =>
                    workspace.Id == workspaceId && workspace.DeletedAt == null),
            cancellationToken);

    public async Task<IReadOnlyList<WorkspaceMemberInfo>> ListMemberInfosAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
        => await (
                from member in dbContext.WorkspaceMembers.AsNoTracking()
                join user in dbContext.AllowedUsers.AsNoTracking()
                    on member.UserId equals user.Id
                where member.WorkspaceId == workspaceId
                orderby member.Role descending, user.Username
                select new WorkspaceMemberInfo(
                    member.UserId,
                    user.Username,
                    member.Role,
                    user.IsActive,
                    member.CreatedAt))
            .ToListAsync(cancellationToken);

    public Task<int> CountOwnersAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
        => dbContext.WorkspaceMembers
            .CountAsync(
                member => member.WorkspaceId == workspaceId
                    && member.Role == WorkspaceRole.Owner,
                cancellationToken);

    public Task<bool> HasAnyMembershipAsync(
        Guid userId,
        CancellationToken cancellationToken)
        => dbContext.WorkspaceMembers.AnyAsync(
            member => member.UserId == userId
                && dbContext.Workspaces.Any(workspace =>
                    workspace.Id == member.WorkspaceId && workspace.DeletedAt == null),
            cancellationToken);

    public Task<AllowedUser?> FindActiveUserByUsernameAsync(
        string normalizedUsername,
        CancellationToken cancellationToken)
        => dbContext.AllowedUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                user => user.Username == normalizedUsername && user.IsActive,
                cancellationToken);

    public async Task CreateAsync(
        Workspace workspace,
        WorkspaceMember owner,
        CancellationToken cancellationToken)
    {
        dbContext.Workspaces.Add(workspace);
        dbContext.WorkspaceMembers.Add(owner);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public void AddMember(WorkspaceMember member)
        => dbContext.WorkspaceMembers.Add(member);

    public void RemoveMember(WorkspaceMember member)
        => dbContext.WorkspaceMembers.Remove(member);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);

    public async Task<T> ExecuteInTransactionAsync<T>(
        string lockKey,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
        try
        {
            if (ownsTransaction)
            {
                transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            }

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                cancellationToken);
            var result = await action(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<IReadOnlyList<Guid>> ListActiveWorkspaceIdsAsync(
        CancellationToken cancellationToken)
        => await dbContext.Workspaces
            .AsNoTracking()
            .Where(workspace => workspace.DeletedAt == null)
            .OrderBy(workspace => workspace.Id)
            .Select(workspace => workspace.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListDeletionPendingWorkspaceIdsAsync(
        CancellationToken cancellationToken)
        => await dbContext.Workspaces
            .AsNoTracking()
            .Where(workspace => workspace.DeletedAt != null)
            .OrderBy(workspace => workspace.DeletedAt)
            .Select(workspace => workspace.Id)
            .ToListAsync(cancellationToken);
}
