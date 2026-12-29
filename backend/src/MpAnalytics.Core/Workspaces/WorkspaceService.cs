using MpAnalytics.Core.Auth;

namespace MpAnalytics.Core.Workspaces;

public enum WorkspaceOperationStatus
{
    Success,
    Invalid,
    NotFound,
    Forbidden,
    Conflict,
}

public sealed record WorkspaceOperationResult(
    WorkspaceOperationStatus Status,
    string? Error = null,
    Workspace? Workspace = null)
{
    public bool IsSuccess => Status == WorkspaceOperationStatus.Success;

    public static WorkspaceOperationResult Success(Workspace? workspace = null)
        => new(WorkspaceOperationStatus.Success, Workspace: workspace);

    public static WorkspaceOperationResult Invalid(string error)
        => new(WorkspaceOperationStatus.Invalid, error);

    public static WorkspaceOperationResult NotFound(string? error = null)
        => new(WorkspaceOperationStatus.NotFound, error);

    public static WorkspaceOperationResult Forbidden(string? error = null)
        => new(WorkspaceOperationStatus.Forbidden, error);

    public static WorkspaceOperationResult Conflict(string error)
        => new(WorkspaceOperationStatus.Conflict, error);
}

public sealed record WorkspaceAccess(Workspace Workspace, WorkspaceRole Role);

public sealed class WorkspaceService(
    IWorkspaceRepository repository,
    TimeProvider timeProvider)
{
    public Task<IReadOnlyList<WorkspaceMembershipInfo>> ListMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken)
        => userId == Guid.Empty
            ? Task.FromResult<IReadOnlyList<WorkspaceMembershipInfo>>([])
            : repository.ListMembershipsAsync(userId, cancellationToken);

    public async Task<WorkspaceAccess?> GetAccessAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (workspaceId == Guid.Empty || userId == Guid.Empty)
        {
            return null;
        }

        var workspace = await repository.FindActiveByIdAsync(workspaceId, cancellationToken);
        if (workspace is null)
        {
            return null;
        }

        var member = await repository.FindMembershipAsync(workspaceId, userId, cancellationToken);
        return member is null ? null : new WorkspaceAccess(workspace, member.Role);
    }

    public async Task<IReadOnlyList<WorkspaceMemberInfo>?> ListMembersAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (await GetAccessAsync(workspaceId, userId, cancellationToken) is null)
        {
            return null;
        }

        return await repository.ListMemberInfosAsync(workspaceId, cancellationToken);
    }

    public async Task<WorkspaceOperationResult> CreateWorkspaceAsync(
        Guid userId,
        string? name,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return WorkspaceOperationResult.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        Workspace workspace;
        try
        {
            workspace = Workspace.Create(name, userId, now);
        }
        catch (ArgumentException exception)
        {
            return WorkspaceOperationResult.Invalid(exception.Message);
        }

        var owner = WorkspaceMember.Create(
            workspace.Id,
            userId,
            WorkspaceRole.Owner,
            userId,
            now);
        await repository.CreateAsync(workspace, owner, cancellationToken);
        return WorkspaceOperationResult.Success(workspace);
    }

    public Task<WorkspaceOperationResult> EnsurePersonalWorkspaceAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return Task.FromResult(WorkspaceOperationResult.NotFound());
        }

        return repository.ExecuteInTransactionAsync(
            $"workspace-personal:{userId}",
            async token =>
            {
                if (await repository.HasAnyMembershipAsync(userId, token))
                {
                    return WorkspaceOperationResult.Success();
                }

                var now = timeProvider.GetUtcNow();
                var workspace = Workspace.Create(Workspace.DefaultPersonalName, userId, now);
                var owner = WorkspaceMember.Create(
                    workspace.Id,
                    userId,
                    WorkspaceRole.Owner,
                    userId,
                    now);
                await repository.CreateAsync(workspace, owner, token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);
    }

    public Task<WorkspaceOperationResult> RenameAsync(
        Guid workspaceId,
        Guid actorUserId,
        string? name,
        CancellationToken cancellationToken)
        => MutateAsync(
            workspaceId,
            actorUserId,
            WorkspaceRole.Admin,
            async (workspace, membership, token) =>
            {
                try
                {
                    workspace.Rename(name, timeProvider.GetUtcNow());
                }
                catch (ArgumentException exception)
                {
                    return WorkspaceOperationResult.Invalid(exception.Message);
                }

                await repository.SaveChangesAsync(token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);

    public Task<WorkspaceOperationResult> AddMemberAsync(
        Guid workspaceId,
        Guid actorUserId,
        string? username,
        string? roleValue,
        CancellationToken cancellationToken)
    {
        if (!WorkspaceRoles.TryParse(roleValue, out var role))
        {
            return Task.FromResult(WorkspaceOperationResult.Invalid("Неизвестная роль."));
        }

        var normalizedUsername = TelegramUsername.Normalize(username);
        if (normalizedUsername is null)
        {
            return Task.FromResult(
                WorkspaceOperationResult.Invalid("Укажите корректный username."));
        }

        return repository.ExecuteInTransactionAsync(
            $"workspace:{workspaceId}",
            async token =>
            {
                var workspace = await repository.FindActiveByIdAsync(workspaceId, token);
                if (workspace is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                var actor = await repository.FindMembershipAsync(workspaceId, actorUserId, token);
                if (actor is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                if (!WorkspaceRoles.CanManageMembers(actor.Role))
                {
                    return WorkspaceOperationResult.Forbidden("Недостаточно прав.");
                }

                if (actor.Role != WorkspaceRole.Owner && role >= WorkspaceRole.Admin)
                {
                    return WorkspaceOperationResult.Forbidden(
                        "Назначать Owner/Admin может только Owner.");
                }

                var targetUser = await repository.FindActiveUserByUsernameAsync(
                    normalizedUsername,
                    token);
                if (targetUser is null)
                {
                    return WorkspaceOperationResult.NotFound(
                        "Пользователь не найден в списке разрешённых.");
                }

                if (await repository.FindMembershipAsync(workspaceId, targetUser.Id, token) is not null)
                {
                    return WorkspaceOperationResult.Conflict(
                        "Пользователь уже состоит в этом рабочем пространстве.");
                }

                var now = timeProvider.GetUtcNow();
                repository.AddMember(WorkspaceMember.Create(
                    workspaceId,
                    targetUser.Id,
                    role,
                    actorUserId,
                    now));
                await repository.SaveChangesAsync(token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);
    }

    public Task<WorkspaceOperationResult> ChangeRoleAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid targetUserId,
        string? roleValue,
        CancellationToken cancellationToken)
    {
        if (!WorkspaceRoles.TryParse(roleValue, out var desiredRole))
        {
            return Task.FromResult(WorkspaceOperationResult.Invalid("Неизвестная роль."));
        }

        return repository.ExecuteInTransactionAsync(
            $"workspace:{workspaceId}",
            async token =>
            {
                var actor = await FindActiveMembershipAsync(workspaceId, actorUserId, token);
                if (actor is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                var target = await FindActiveMembershipAsync(workspaceId, targetUserId, token);
                if (target is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                if (!WorkspaceRoles.CanManageRole(actor.Role, target.Role, desiredRole))
                {
                    return WorkspaceOperationResult.Forbidden("Недостаточно прав.");
                }

                if (target.Role == WorkspaceRole.Owner
                    && desiredRole != WorkspaceRole.Owner
                    && await repository.CountOwnersAsync(workspaceId, token) <= 1)
                {
                    return WorkspaceOperationResult.Conflict(
                        "В рабочем пространстве должен остаться хотя бы один Owner.");
                }

                if (target.Role != desiredRole)
                {
                    target.ChangeRole(desiredRole, timeProvider.GetUtcNow());
                    await repository.SaveChangesAsync(token);
                }

                var workspace = await repository.FindActiveByIdAsync(workspaceId, token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);
    }

    public Task<WorkspaceOperationResult> RemoveMemberAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken)
        => repository.ExecuteInTransactionAsync(
            $"workspace:{workspaceId}",
            async token =>
            {
                var actor = await FindActiveMembershipAsync(workspaceId, actorUserId, token);
                if (actor is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                if (actorUserId == targetUserId)
                {
                    return WorkspaceOperationResult.Invalid(
                        "Для выхода из пространства используйте отдельный запрос.");
                }

                var target = await FindActiveMembershipAsync(workspaceId, targetUserId, token);
                if (target is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                if (!WorkspaceRoles.CanManageRole(actor.Role, target.Role, WorkspaceRole.Viewer))
                {
                    return WorkspaceOperationResult.Forbidden("Недостаточно прав.");
                }

                if (target.Role == WorkspaceRole.Owner
                    && await repository.CountOwnersAsync(workspaceId, token) <= 1)
                {
                    return WorkspaceOperationResult.Conflict(
                        "В рабочем пространстве должен остаться хотя бы один Owner.");
                }

                repository.RemoveMember(target);
                await repository.SaveChangesAsync(token);
                var workspace = await repository.FindActiveByIdAsync(workspaceId, token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);

    public Task<WorkspaceOperationResult> LeaveAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
        => repository.ExecuteInTransactionAsync(
            $"workspace:{workspaceId}",
            async token =>
            {
                var membership = await FindActiveMembershipAsync(workspaceId, userId, token);
                if (membership is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                if (membership.Role == WorkspaceRole.Owner
                    && await repository.CountOwnersAsync(workspaceId, token) <= 1)
                {
                    return WorkspaceOperationResult.Conflict(
                        "Нельзя покинуть пространство без другого Owner.");
                }

                repository.RemoveMember(membership);
                await repository.SaveChangesAsync(token);
                var workspace = await repository.FindActiveByIdAsync(workspaceId, token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);

    public Task<WorkspaceOperationResult> TransferOwnershipAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken)
        => repository.ExecuteInTransactionAsync(
            $"workspace:{workspaceId}",
            async token =>
            {
                var actor = await FindActiveMembershipAsync(workspaceId, actorUserId, token);
                if (actor is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                if (actor.Role != WorkspaceRole.Owner)
                {
                    return WorkspaceOperationResult.Forbidden(
                        "Передать владение может только Owner.");
                }

                if (actorUserId == targetUserId)
                {
                    return WorkspaceOperationResult.Invalid(
                        "Нельзя передать владение самому себе.");
                }

                var target = await FindActiveMembershipAsync(workspaceId, targetUserId, token);
                if (target is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                var now = timeProvider.GetUtcNow();
                if (target.Role != WorkspaceRole.Owner)
                {
                    target.ChangeRole(WorkspaceRole.Owner, now);
                }

                actor.ChangeRole(WorkspaceRole.Admin, now);
                await repository.SaveChangesAsync(token);
                var workspace = await repository.FindActiveByIdAsync(workspaceId, token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);

    public Task<WorkspaceOperationResult> DeleteWorkspaceAsync(
        Guid workspaceId,
        Guid actorUserId,
        string? confirmation,
        CancellationToken cancellationToken)
        => MutateAsync(
            workspaceId,
            actorUserId,
            WorkspaceRole.Owner,
            async (workspace, _, token) =>
            {
                if (!string.Equals(
                        confirmation?.Trim(),
                        workspace.Name,
                        StringComparison.Ordinal))
                {
                    return WorkspaceOperationResult.Invalid(
                        "Для удаления введите название рабочего пространства.");
                }

                workspace.MarkDeleted(timeProvider.GetUtcNow());
                await repository.SaveChangesAsync(token);
                return WorkspaceOperationResult.Success(workspace);
            },
            cancellationToken);

    private Task<WorkspaceOperationResult> MutateAsync(
        Guid workspaceId,
        Guid actorUserId,
        WorkspaceRole requiredRole,
        Func<Workspace, WorkspaceMember, CancellationToken, Task<WorkspaceOperationResult>> action,
        CancellationToken cancellationToken)
        => repository.ExecuteInTransactionAsync(
            $"workspace:{workspaceId}",
            async token =>
            {
                var workspace = await repository.FindActiveByIdAsync(workspaceId, token);
                if (workspace is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                var membership = await repository.FindMembershipAsync(workspaceId, actorUserId, token);
                if (membership is null)
                {
                    return WorkspaceOperationResult.NotFound();
                }

                if (membership.Role < requiredRole)
                {
                    return WorkspaceOperationResult.Forbidden("Недостаточно прав.");
                }

                return await action(workspace, membership, token);
            },
            cancellationToken);

    private async Task<WorkspaceMember?> FindActiveMembershipAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (await repository.FindActiveByIdAsync(workspaceId, cancellationToken) is null)
        {
            return null;
        }

        return await repository.FindMembershipAsync(workspaceId, userId, cancellationToken);
    }
}
