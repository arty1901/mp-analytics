namespace MpAnalytics.Core.Workspaces;

public sealed class WorkspaceMember
{
    private WorkspaceMember()
    {
    }

    private WorkspaceMember(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        Guid? createdBy,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        WorkspaceId = workspaceId;
        UserId = userId;
        Role = role;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public WorkspaceRole Role { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static WorkspaceMember Create(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        Guid? createdBy,
        DateTimeOffset now)
    {
        EnsureIds(workspaceId, userId);
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown workspace role.");
        }

        return new WorkspaceMember(
            workspaceId,
            userId,
            role,
            createdBy is { } actor && actor != Guid.Empty ? actor : null,
            now,
            now);
    }

    public void ChangeRole(WorkspaceRole role, DateTimeOffset now)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown workspace role.");
        }

        Role = role;
        UpdatedAt = now;
    }

    private static void EnsureIds(Guid workspaceId, Guid userId)
    {
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace id must not be empty.", nameof(workspaceId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id must not be empty.", nameof(userId));
        }
    }
}
