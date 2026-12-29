using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Startup;

[Collection(ApiTestGroup.Name)]
public sealed class StartupRecoveryTests(ApiFactory factory)
{
    [Fact]
    public async Task ProductionStartup_MarksAbandonedSyncRunsAndReportJobsFailed()
    {
        var now = DateTimeOffset.UtcNow;
        Guid syncRunId;
        Guid reportJobId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Wb
                && candidate.Name == Account.DefaultName);
            var run = SyncRun.Start(account.Id, SyncRunType.Full, SyncTrigger.Manual, now);
            var job = ReportJob.Create(
                ReportJob.SummaryType,
                null,
                new DateOnly(2026, 12, 1),
                new DateOnly(2026, 12, 7),
                null,
                null,
                now,
                workspaceId: workspaceId);
            db.SyncRuns.Add(run);
            db.ReportJobs.Add(job);
            await db.SaveChangesAsync();
            syncRunId = run.Id;
            reportJobId = job.Id;
        }

        using var productionFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment(Environments.Production).ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(ProductionTestConfiguration.Overrides)));
        using var client = productionFactory.CreateClient();
        Assert.Equal(
            Environments.Production,
            productionFactory.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        using var response = await client.GetAsync("/health");
        response.EnsureSuccessStatusCode();

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reloadedRun = await verifyDb.SyncRuns
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == syncRunId);
        Assert.Equal(SyncRunStatus.Failed, reloadedRun.Status);
        Assert.NotNull(reloadedRun.FinishedAt);
        var reloadedJob = await verifyDb.ReportJobs
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == reportJobId);
        Assert.Equal(ReportStatus.Failed, reloadedJob.Status);
        Assert.Equal(ReportJob.AbandonedFailureMessage, reloadedJob.Error);
        Assert.NotNull(reloadedJob.CompletedAt);
    }
}
