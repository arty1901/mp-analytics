namespace MpAnalytics.Core.Workspaces;

public sealed class WorkspaceMigrationOptions
{
    public const string SectionName = "Workspaces:LegacyMigration";

    public string? OwnerUsername { get; set; }

    public List<WorkspaceMigrationMemberOptions> Members { get; set; } = [];

    public bool ClearUnboundAlertChatIds { get; set; }
}

public sealed class WorkspaceMigrationMemberOptions
{
    public string? Username { get; set; }

    public string? Role { get; set; }
}
