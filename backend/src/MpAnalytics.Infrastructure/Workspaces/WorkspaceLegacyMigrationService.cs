using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Security;

namespace MpAnalytics.Infrastructure.Workspaces;

public sealed record LegacyWorkspaceMigrationSummary(
    Guid? WorkspaceId,
    int AddedMembers,
    int ClearedAlertChatIds,
    int RewrittenReports,
    int ExpiredReports,
    IReadOnlyList<Guid> FailedReportIds,
    AccountCredentialMigrationSummary Credentials);

public sealed partial class WorkspaceLegacyMigrationService(
    AppDbContext dbContext,
    IFileStorage fileStorage,
    AccountCredentialMigrationService credentialMigration,
    IOptions<WorkspaceMigrationOptions> options,
    TimeProvider timeProvider,
    ILogger<WorkspaceLegacyMigrationService> logger)
{
    public async Task<LegacyWorkspaceMigrationSummary> MigrateAsync(
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var workspace = await dbContext.Workspaces
            .FirstOrDefaultAsync(
                candidate => candidate.Name == Workspace.LegacyName && candidate.DeletedAt == null,
                cancellationToken);

        var credentials = await credentialMigration.MigrateLegacyAsync(cancellationToken);
        if (workspace is null)
        {
            LogNoLegacyWorkspace(logger);
            return new LegacyWorkspaceMigrationSummary(
                null,
                0,
                0,
                0,
                0,
                [],
                credentials);
        }

        var migrationOptions = options.Value;
        var owner = await ResolveOwnerAsync(migrationOptions, cancellationToken);
        int addedMembers;
        int clearedAlertChats;
        await using (var setupTransaction = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            addedMembers = await EnsureMembersAsync(workspace, owner, migrationOptions, now, cancellationToken);
            clearedAlertChats = await ValidateAlertChatsAsync(
                workspace,
                migrationOptions,
                now,
                cancellationToken);
            await setupTransaction.CommitAsync(cancellationToken);
        }

        var rewrittenReports = 0;
        var expiredReports = 0;
        var failedReportIds = new List<Guid>();
        var workspaceReports = await dbContext.ReportJobs
            .IgnoreQueryFilters()
            .Where(job => job.WorkspaceId == workspace.Id && job.ObjectKey != null)
            .OrderBy(job => job.Id)
            .ToListAsync(cancellationToken);
        foreach (var job in workspaceReports)
        {
            var oldKey = job.ObjectKey;
            if (oldKey is null)
            {
                continue;
            }

            if (job.Status == ReportStatus.Expired)
            {
                await fileStorage.DeleteAsync(oldKey, cancellationToken);
                job.ClearExpiredObjectKey();
                expiredReports++;
                continue;
            }

            var newKey = BuildWorkspaceObjectKey(workspace.Id, oldKey);
            if (string.Equals(oldKey, newKey, StringComparison.Ordinal))
            {
                var prefix = $"workspaces/{workspace.Id:D}/";
                if (oldKey.StartsWith(prefix, StringComparison.Ordinal))
                {
                    var legacyKey = oldKey[prefix.Length..];
                    if (!string.Equals(legacyKey, oldKey, StringComparison.Ordinal))
                    {
                        await fileStorage.DeleteAsync(legacyKey, cancellationToken);
                    }
                }

                continue;
            }

            var content = await fileStorage.GetAsync(oldKey, cancellationToken);
            if (content is null)
            {
                job.MarkFailedForMigration(
                    "Файл отчёта не найден при миграции рабочего пространства.",
                    now);
                failedReportIds.Add(job.Id);
                continue;
            }

            await fileStorage.PutAsync(
                newKey,
                content,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                cancellationToken);
            var copied = await fileStorage.GetAsync(newKey, cancellationToken);
            if (copied is null || copied.LongLength != content.LongLength)
            {
                throw new InvalidOperationException(
                    $"Report object '{job.Id}' failed size verification during workspace migration.");
            }

            job.RewriteObjectKey(newKey);
            await dbContext.SaveChangesAsync(cancellationToken);
            await fileStorage.DeleteAsync(oldKey, cancellationToken);
            rewrittenReports++;
        }

        dbContext.AuditLogEntries.Add(AuditLogEntry.Create(
            actorUserId: owner.Id,
            AuditActions.WorkspaceLegacyMigrated,
            now,
            entityType: "workspace",
            entityId: workspace.Id.ToString(),
            details: $"members={addedMembers};clearedAlertChats={clearedAlertChats};rewrittenReports={rewrittenReports};expiredReports={expiredReports};failedReports={failedReportIds.Count}",
            correlationId: "cli",
            workspaceId: workspace.Id,
            workspaceName: workspace.Name));
        await dbContext.SaveChangesAsync(cancellationToken);

        LogMigrated(
            logger,
            workspace.Id,
            addedMembers,
            clearedAlertChats,
            rewrittenReports,
            expiredReports,
            failedReportIds.Count);
        return new LegacyWorkspaceMigrationSummary(
            workspace.Id,
            addedMembers,
            clearedAlertChats,
            rewrittenReports,
            expiredReports,
            failedReportIds,
            credentials);
    }

    private async Task<AllowedUser> ResolveOwnerAsync(
        WorkspaceMigrationOptions migrationOptions,
        CancellationToken cancellationToken)
    {
        var ownerUsername = TelegramUsername.Normalize(migrationOptions.OwnerUsername);
        if (ownerUsername is null)
        {
            throw new InvalidOperationException(
                "Workspaces:LegacyMigration:OwnerUsername is required to assign the legacy workspace owner.");
        }

        var owner = await dbContext.AllowedUsers
            .FirstOrDefaultAsync(
                user => user.Username == ownerUsername && user.IsActive,
                cancellationToken);
        return owner ?? throw new InvalidOperationException(
            $"Legacy workspace owner '{ownerUsername}' was not found or is inactive.");
    }

    private async Task<int> EnsureMembersAsync(
        Workspace workspace,
        AllowedUser owner,
        WorkspaceMigrationOptions migrationOptions,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var members = await dbContext.WorkspaceMembers
            .Where(member => member.WorkspaceId == workspace.Id)
            .ToListAsync(cancellationToken);
        var added = 0;
        var ownerMembership = members.FirstOrDefault(member => member.UserId == owner.Id);
        if (ownerMembership is null)
        {
            dbContext.WorkspaceMembers.Add(WorkspaceMember.Create(
                workspace.Id,
                owner.Id,
                WorkspaceRole.Owner,
                createdBy: null,
                now));
            added++;
        }
        else if (ownerMembership.Role != WorkspaceRole.Owner)
        {
            ownerMembership.ChangeRole(WorkspaceRole.Owner, now);
        }

        foreach (var configured in migrationOptions.Members ?? [])
        {
            var username = TelegramUsername.Normalize(configured.Username);
            if (username is null || !WorkspaceRoles.TryParse(configured.Role, out var role))
            {
                throw new InvalidOperationException(
                    "Each Workspaces:LegacyMigration:Members entry requires a valid username and role.");
            }

            if (role == WorkspaceRole.Owner)
            {
                throw new InvalidOperationException(
                    "Additional legacy workspace members cannot be assigned the Owner role.");
            }

            var user = await dbContext.AllowedUsers
                .FirstOrDefaultAsync(
                    candidate => candidate.Username == username,
                    cancellationToken);
            if (user is null || !user.IsActive)
            {
                throw new InvalidOperationException(
                    $"Legacy workspace member '{username}' was not found or is inactive.");
            }

            if (members.Any(member => member.UserId == user.Id))
            {
                continue;
            }

            dbContext.WorkspaceMembers.Add(WorkspaceMember.Create(
                workspace.Id,
                user.Id,
                role,
                owner.Id,
                now));
            added++;
        }

        if (added > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return added;
    }

    private async Task<int> ValidateAlertChatsAsync(
        Workspace workspace,
        WorkspaceMigrationOptions migrationOptions,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var allowedChatIds = await (
                from member in dbContext.WorkspaceMembers.AsNoTracking()
                join user in dbContext.AllowedUsers.AsNoTracking()
                    on member.UserId equals user.Id
                where member.WorkspaceId == workspace.Id
                    && user.IsActive
                    && user.TelegramUserId != null
                select user.TelegramUserId!.Value)
            .ToListAsync(cancellationToken);
        var allowedSet = allowedChatIds.ToHashSet();
        var rules = await dbContext.AlertRules
            .IgnoreQueryFilters()
            .Where(rule => rule.WorkspaceId == workspace.Id && rule.ChatId != null)
            .ToListAsync(cancellationToken);
        var unbound = rules
            .Where(rule => rule.ChatId is { } chatId && !allowedSet.Contains(chatId))
            .ToList();
        if (unbound.Count == 0)
        {
            return 0;
        }

        if (!migrationOptions.ClearUnboundAlertChatIds)
        {
            throw new InvalidOperationException(
                "Alert rules reference chat IDs that do not belong to active legacy workspace members: "
                + string.Join(", ", unbound.Select(rule => $"{rule.Id} ({rule.Name})"))
                + ". Add the chat owners to the workspace or set "
                + "Workspaces:LegacyMigration:ClearUnboundAlertChatIds=true.");
        }

        foreach (var rule in unbound)
        {
            rule.ClearChatId(now);
            dbContext.AuditLogEntries.Add(AuditLogEntry.Create(
                actorUserId: null,
                AuditActions.WorkspaceMigrationAlertChatCleared,
                now,
                entityType: "alert_rule",
                entityId: rule.Id.ToString(),
                details: "reason=unbound_recipient",
                correlationId: "cli",
                workspaceId: workspace.Id,
                workspaceName: workspace.Name));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        LogClearedAlertChats(logger, unbound.Count);
        return unbound.Count;
    }

    private static string BuildWorkspaceObjectKey(Guid workspaceId, string objectKey)
    {
        var normalized = objectKey.TrimStart('/');
        var prefix = $"workspaces/{workspaceId:D}/";
        if (normalized.StartsWith(prefix, StringComparison.Ordinal))
        {
            return normalized;
        }

        return normalized.StartsWith("reports/", StringComparison.Ordinal)
            ? prefix + normalized
            : prefix + "reports/" + normalized;
    }

    [LoggerMessage(EventId = 2140, Level = LogLevel.Information,
        Message = "No legacy workspace found; only credential migration was evaluated")]
    private static partial void LogNoLegacyWorkspace(ILogger logger);

    [LoggerMessage(EventId = 2141, Level = LogLevel.Information,
        Message = "Legacy workspace migrated: workspaceId={WorkspaceId}, addedMembers={AddedMembers}, clearedAlertChats={ClearedAlertChats}, rewrittenReports={RewrittenReports}, expiredReports={ExpiredReports}, failedReports={FailedReports}")]
    private static partial void LogMigrated(
        ILogger logger,
        Guid workspaceId,
        int addedMembers,
        int clearedAlertChats,
        int rewrittenReports,
        int expiredReports,
        int failedReports);

    [LoggerMessage(EventId = 2142, Level = LogLevel.Warning,
        Message = "Cleared {Count} unbound alert chat IDs during legacy workspace migration")]
    private static partial void LogClearedAlertChats(ILogger logger, int count);
}
