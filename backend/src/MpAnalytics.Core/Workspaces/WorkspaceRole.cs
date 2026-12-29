namespace MpAnalytics.Core.Workspaces;

public enum WorkspaceRole
{
    Viewer = 0,
    Editor = 1,
    Admin = 2,
    Owner = 3,
}

public static class WorkspaceRoles
{
    public static string ToDbString(WorkspaceRole role)
        => role switch
        {
            WorkspaceRole.Viewer => "viewer",
            WorkspaceRole.Editor => "editor",
            WorkspaceRole.Admin => "admin",
            WorkspaceRole.Owner => "owner",
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown workspace role."),
        };

    public static WorkspaceRole ParseDbString(string value)
        => value switch
        {
            "viewer" => WorkspaceRole.Viewer,
            "editor" => WorkspaceRole.Editor,
            "admin" => WorkspaceRole.Admin,
            "owner" => WorkspaceRole.Owner,
            _ => throw new ArgumentException($"Unknown workspace role '{value}'.", nameof(value)),
        };

    public static bool TryParse(string? value, out WorkspaceRole role)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            role = default;
            return false;
        }

        var normalized = value.Trim().ToLowerInvariant();
        switch (normalized)
        {
            case "viewer":
                role = WorkspaceRole.Viewer;
                return true;
            case "editor":
                role = WorkspaceRole.Editor;
                return true;
            case "admin":
                role = WorkspaceRole.Admin;
                return true;
            case "owner":
                role = WorkspaceRole.Owner;
                return true;
            default:
                role = default;
                return false;
        }
    }

    public static bool CanContribute(WorkspaceRole role)
        => role >= WorkspaceRole.Editor;

    public static bool CanManageAccounts(WorkspaceRole role)
        => role >= WorkspaceRole.Admin;

    public static bool CanViewAudit(WorkspaceRole role)
        => role >= WorkspaceRole.Admin;

    public static bool CanManageMembers(WorkspaceRole role)
        => role >= WorkspaceRole.Admin;

    public static bool CanManageRole(
        WorkspaceRole actorRole,
        WorkspaceRole targetRole,
        WorkspaceRole desiredRole)
        => actorRole == WorkspaceRole.Owner
            || (actorRole == WorkspaceRole.Admin
                && targetRole <= WorkspaceRole.Editor
                && desiredRole <= WorkspaceRole.Editor);
}
