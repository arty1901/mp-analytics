namespace MpAnalytics.Contracts.Workspaces;

public sealed record WorkspaceMembershipResponse(
    Guid WorkspaceId,
    string Name,
    string Role);

public sealed record MeResponse(
    Guid Id,
    string Username,
    long? TelegramUserId,
    IReadOnlyList<WorkspaceMembershipResponse> Workspaces);

public sealed record WorkspaceResponse(
    Guid Id,
    string Name,
    string Role,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateWorkspaceRequest(string? Name);

public sealed record RenameWorkspaceRequest(string? Name);

public sealed record DeleteWorkspaceRequest(string? Confirmation);

public sealed record WorkspaceMemberResponse(
    Guid UserId,
    string Username,
    string Role,
    bool IsActive,
    DateTimeOffset JoinedAt);

public sealed record AddWorkspaceMemberRequest(string? Username, string? Role);

public sealed record ChangeWorkspaceMemberRoleRequest(string? Role);

public sealed record TransferWorkspaceOwnershipRequest(Guid UserId);
