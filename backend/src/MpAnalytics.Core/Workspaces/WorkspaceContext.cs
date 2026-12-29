namespace MpAnalytics.Core.Workspaces;

public interface IWorkspaceContext
{
    bool IsScoped { get; }

    Guid? WorkspaceId { get; }

    WorkspaceRole? Role { get; }

    void Enter(Guid workspaceId, WorkspaceRole role);

    void EnterSystem(Guid workspaceId);

    void Clear();
}

public sealed class WorkspaceContext : IWorkspaceContext
{
    public bool IsScoped { get; private set; }

    public Guid? WorkspaceId { get; private set; }

    public WorkspaceRole? Role { get; private set; }

    public void Enter(Guid workspaceId, WorkspaceRole role)
    {
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace id must not be empty.", nameof(workspaceId));
        }

        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown workspace role.");
        }

        WorkspaceId = workspaceId;
        Role = role;
        IsScoped = true;
    }

    public void EnterSystem(Guid workspaceId)
    {
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace id must not be empty.", nameof(workspaceId));
        }

        WorkspaceId = workspaceId;
        Role = null;
        IsScoped = true;
    }

    public void Clear()
    {
        WorkspaceId = null;
        Role = null;
        IsScoped = false;
    }
}
