namespace MpAnalytics.Core.Audit;

public static class AuditActions
{
    public const string AuthTelegramSucceeded = "auth.telegram.succeeded";
    public const string AuthTelegramDenied = "auth.telegram.denied";
    public const string AuthTelegramRejected = "auth.telegram.rejected";
    public const string AuthDevSucceeded = "auth.dev.succeeded";
    public const string AuthTokensRevoked = "auth.tokens_revoked";
    public const string WbTokenUpdated = "settings.wb_token.updated";
    public const string WbTokenRemoved = "settings.wb_token.removed";
    public const string OzonCredentialsUpdated = "settings.ozon_credentials.updated";
    public const string OzonCredentialsRemoved = "settings.ozon_credentials.removed";
    public const string CostUpdated = "costs.updated";
    public const string CostsImported = "costs.imported";
    public const string AlertRuleCreated = "alerts.rule.created";
    public const string AlertRuleUpdated = "alerts.rule.updated";
    public const string AlertRuleDeleted = "alerts.rule.deleted";
    public const string ReportCreated = "reports.created";
    public const string CatalogLinkCreated = "catalog.link.created";
    public const string CatalogLinkConfirmed = "catalog.link.confirmed";
    public const string CatalogLinkUnlinked = "catalog.link.unlinked";
    public const string CatalogAutoMatched = "catalog.auto_matched";
    public const string AllowlistUserEnsured = "admin.allowlist_user.ensured";
    public const string AllowlistUserBound = "admin.allowlist_user.bound";
    public const string WorkspaceCreated = "workspaces.created";
    public const string WorkspaceRenamed = "workspaces.renamed";
    public const string WorkspaceDeleted = "workspaces.deleted";
    public const string WorkspaceMemberAdded = "workspaces.member_added";
    public const string WorkspaceMemberRoleChanged = "workspaces.member_role_changed";
    public const string WorkspaceMemberRemoved = "workspaces.member_removed";
    public const string WorkspaceLeft = "workspaces.left";
    public const string WorkspaceOwnershipTransferred = "workspaces.ownership_transferred";
    public const string WorkspaceLegacyMigrated = "workspaces.legacy_migrated";
    public const string WorkspaceLegacyAlertChatCleared = "workspaces.legacy_alert_chat_cleared";
    public const string WorkspaceMigrationAlertChatCleared = "admin.legacy_migration.alert_chat_cleared";
}
