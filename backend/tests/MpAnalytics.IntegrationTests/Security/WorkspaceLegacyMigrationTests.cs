using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Security;
using MpAnalytics.Infrastructure.Workspaces;

namespace MpAnalytics.IntegrationTests.Security;

[Collection(ApiTestGroup.Name)]
public sealed class WorkspaceLegacyMigrationTests(ApiFactory factory)
{
    [Fact]
    public async Task MigrateAsync_RequiresOwner_ValidatesAlertChatsAndRewritesReportsIdempotently()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var ownerUsername = $"legacy_owner_{suffix}";
        var memberUsername = $"legacy_member_{suffix}";
        Guid workspaceId;
        Guid ownerId;
        Guid memberId;
        Guid ruleId;
        Guid migratedReportId;
        Guid expiredReportId;
        Guid missingReportId;
        var oldReportKey = $"reports/legacy/{suffix}-ok.xlsx";
        var oldExpiredKey = $"reports/legacy/{suffix}-expired.xlsx";
        var oldMissingKey = $"reports/legacy/{suffix}-missing.xlsx";

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var owner = AllowedUser.Create(ownerUsername, telegramUserId: null, now);
            var member = AllowedUser.Create(memberUsername, telegramUserId: 555000 + Random.Shared.Next(1, 9999), now);
            ownerId = owner.Id;
            memberId = member.Id;
            db.AllowedUsers.AddRange(owner, member);
            var workspace = Workspace.Create(Workspace.LegacyName, createdBy: null, now);
            workspaceId = workspace.Id;
            db.Workspaces.Add(workspace);
            db.Accounts.Add(Account.Create(
                Marketplace.Wb,
                $"legacy-wb-{suffix}",
                now,
                workspaceId: workspaceId));

            var rule = AlertRule.Create(
                AlertRuleTypes.Oos,
                $"Legacy rule {suffix}",
                Marketplace.Wb,
                isEnabled: true,
                threshold: 1m,
                windowDays: 7,
                cooldownMinutes: 60,
                chatId: 777000111L,
                createdBy: null,
                now,
                workspaceId: workspaceId);
            ruleId = rule.Id;
            db.AlertRules.Add(rule);

            var migrated = ReportJob.Create(
                ReportJob.SummaryType,
                null,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 2),
                null,
                null,
                now,
                workspaceId: workspaceId);
            migrated.Start(now);
            migrated.Complete(oldReportKey, "ok.xlsx", 3, now.AddDays(30), now);
            migratedReportId = migrated.Id;

            var expired = ReportJob.Create(
                ReportJob.SummaryType,
                null,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 2),
                null,
                null,
                now,
                workspaceId: workspaceId);
            expired.Start(now);
            expired.Complete(oldExpiredKey, "expired.xlsx", 3, now.AddDays(-1), now);
            db.ReportJobs.Add(expired);
            expiredReportId = expired.Id;

            var missing = ReportJob.Create(
                ReportJob.SummaryType,
                null,
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 2),
                null,
                null,
                now,
                workspaceId: workspaceId);
            missing.Start(now);
            missing.Complete(oldMissingKey, "missing.xlsx", 3, now.AddDays(30), now);
            missingReportId = missing.Id;

            db.ReportJobs.AddRange(migrated, missing);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE report_jobs
                SET status = 'expired', object_key = {oldExpiredKey}
                WHERE id = {expiredReportId}
                """);
        }

        var storage = factory.Services.GetRequiredService<IFileStorage>();
        await storage.PutAsync(oldReportKey, new byte[] { 1, 2, 3 }, "application/octet-stream", CancellationToken.None);
        await storage.PutAsync(oldExpiredKey, new byte[] { 4, 5, 6 }, "application/octet-stream", CancellationToken.None);

        try
        {
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var service = CreateService(scope.ServiceProvider, new WorkspaceMigrationOptions
                {
                    OwnerUsername = ownerUsername,
                    Members = [new WorkspaceMigrationMemberOptions { Username = memberUsername, Role = "editor" }],
                    ClearUnboundAlertChatIds = false,
                });
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => service.MigrateAsync(CancellationToken.None));
            }

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.False(await db.WorkspaceMembers.AnyAsync(member =>
                    member.WorkspaceId == workspaceId));
            }

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var service = CreateService(scope.ServiceProvider, new WorkspaceMigrationOptions
                {
                    OwnerUsername = ownerUsername,
                    Members = [new WorkspaceMigrationMemberOptions { Username = memberUsername, Role = "editor" }],
                    ClearUnboundAlertChatIds = true,
                });
                var summary = await service.MigrateAsync(CancellationToken.None);

                Assert.Equal(workspaceId, summary.WorkspaceId);
                Assert.Equal(2, summary.AddedMembers);
                Assert.Equal(1, summary.ClearedAlertChatIds);
                Assert.Equal(1, summary.RewrittenReports);
                Assert.Equal(1, summary.ExpiredReports);
                Assert.Contains(missingReportId, summary.FailedReportIds);

                var second = await service.MigrateAsync(CancellationToken.None);
                Assert.Equal(0, second.AddedMembers);
                Assert.Equal(0, second.ClearedAlertChatIds);
                Assert.Equal(0, second.RewrittenReports);
                Assert.Equal(0, second.ExpiredReports);
            }

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var ownerMembership = await db.WorkspaceMembers.SingleAsync(member =>
                    member.WorkspaceId == workspaceId && member.UserId == ownerId);
                Assert.Equal(WorkspaceRole.Owner, ownerMembership.Role);
                var memberMembership = await db.WorkspaceMembers.SingleAsync(member =>
                    member.WorkspaceId == workspaceId && member.UserId == memberId);
                Assert.Equal(WorkspaceRole.Editor, memberMembership.Role);
                var rule = await db.AlertRules.IgnoreQueryFilters().SingleAsync(candidate => candidate.Id == ruleId);
                Assert.Null(rule.ChatId);
                var migratedJob = await db.ReportJobs.IgnoreQueryFilters().SingleAsync(job => job.Id == migratedReportId);
                Assert.Equal($"workspaces/{workspaceId:D}/{oldReportKey}", migratedJob.ObjectKey);
                var expiredJob = await db.ReportJobs.IgnoreQueryFilters().SingleAsync(job => job.Id == expiredReportId);
                Assert.Equal(ReportStatus.Expired, expiredJob.Status);
                Assert.Null(expiredJob.ObjectKey);
                var missingJob = await db.ReportJobs.IgnoreQueryFilters().SingleAsync(job => job.Id == missingReportId);
                Assert.Equal(ReportStatus.Failed, missingJob.Status);
                Assert.Null(missingJob.ObjectKey);
                Assert.True(await db.AuditLogEntries.AnyAsync(entry =>
                    entry.WorkspaceId == workspaceId
                    && entry.Action == "workspaces.legacy_migrated"));
            }

            Assert.Null(await storage.GetAsync(oldReportKey, CancellationToken.None));
            Assert.NotNull(await storage.GetAsync($"workspaces/{workspaceId:D}/{oldReportKey}", CancellationToken.None));
            Assert.Null(await storage.GetAsync(oldExpiredKey, CancellationToken.None));
        }
        finally
        {
            await storage.DeletePrefixAsync($"workspaces/{workspaceId:D}/", CancellationToken.None);
            await using var cleanupScope = factory.Services.CreateAsyncScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Workspaces.IgnoreQueryFilters().Where(workspace => workspace.Id == workspaceId).ExecuteDeleteAsync();
            await db.AllowedUsers
                .Where(user => user.Id == ownerId || user.Id == memberId)
                .ExecuteDeleteAsync();
        }
    }

    private static WorkspaceLegacyMigrationService CreateService(
        IServiceProvider services,
        WorkspaceMigrationOptions options)
        => new(
            services.GetRequiredService<AppDbContext>(),
            services.GetRequiredService<IFileStorage>(),
            services.GetRequiredService<AccountCredentialMigrationService>(),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<WorkspaceLegacyMigrationService>.Instance);
}
