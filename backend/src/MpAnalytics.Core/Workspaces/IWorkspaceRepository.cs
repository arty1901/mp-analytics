using MpAnalytics.Core.Auth;

namespace MpAnalytics.Core.Workspaces;

public static class WorkspaceHeaders
{
    public const string WorkspaceId = "X-Workspace-Id";
}

public sealed record WorkspaceMembershipInfo(
    Guid WorkspaceId,
    string WorkspaceName,
    WorkspaceRole Role);

public sealed record WorkspaceMemberInfo(
    Guid UserId,
    string Username,
    WorkspaceRole Role,
    bool IsActive,
    DateTimeOffset JoinedAt);

public interface IWorkspaceRepository
{
    Task<Workspace?> FindActiveByIdAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkspaceMembershipInfo>> ListMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<WorkspaceMember?> FindMembershipAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkspaceMemberInfo>> ListMemberInfosAsync(
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<int> CountOwnersAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<bool> HasAnyMembershipAsync(Guid userId, CancellationToken cancellationToken);

    Task<AllowedUser?> FindActiveUserByUsernameAsync(
        string normalizedUsername,
        CancellationToken cancellationToken);

    Task CreateAsync(
        Workspace workspace,
        WorkspaceMember owner,
        CancellationToken cancellationToken);

    void AddMember(WorkspaceMember member);

    void RemoveMember(WorkspaceMember member);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<T> ExecuteInTransactionAsync<T>(
        string lockKey,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListActiveWorkspaceIdsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListDeletionPendingWorkspaceIdsAsync(CancellationToken cancellationToken);
}
