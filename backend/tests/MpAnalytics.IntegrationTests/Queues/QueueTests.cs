using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MpAnalytics.Api.Bot;
using MpAnalytics.Api.Reports;
using MpAnalytics.Api.Sync;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Bot;

namespace MpAnalytics.IntegrationTests.Queues;

public sealed class QueueDispatcherTests
{
    [Fact]
    public async Task ReportJobDispatcher_IsBoundedAndRejectsWritesAfterComplete()
    {
        var dispatcher = new ReportJobDispatcher(capacity: 1);

        Assert.True(dispatcher.TryEnqueue(Guid.NewGuid()));
        Assert.False(dispatcher.TryEnqueue(Guid.NewGuid()));

        await dispatcher.StopAsync(CancellationToken.None);

        Assert.False(dispatcher.TryEnqueue(Guid.NewGuid()));
    }

    [Fact]
    public async Task SyncRunDispatcher_IsBoundedPerMarketplaceAndRejectsWritesAfterComplete()
    {
        var dispatcher = new SyncRunDispatcher(capacityPerMarketplace: 1);

        Assert.True(dispatcher.TryEnqueue(Guid.NewGuid(), Marketplace.Wb));
        Assert.False(dispatcher.TryEnqueue(Guid.NewGuid(), Marketplace.Wb));
        Assert.True(dispatcher.TryEnqueue(Guid.NewGuid(), Marketplace.Ozon));

        await dispatcher.StopAsync(CancellationToken.None);

        Assert.False(dispatcher.TryEnqueue(Guid.NewGuid(), Marketplace.Ozon));
    }

    [Fact]
    public async Task TelegramUpdateDispatcher_IsBoundedAndRejectsWritesAfterComplete()
    {
        var dispatcher = new TelegramUpdateDispatcher(capacity: 1);
        var update = new TelegramIncomingUpdate(1, 2, 2, "/start");

        Assert.True(dispatcher.TryEnqueue(update));
        Assert.False(dispatcher.TryEnqueue(update));

        await dispatcher.StopAsync(CancellationToken.None);

        Assert.False(dispatcher.TryEnqueue(update));
    }

    [Fact]
    public async Task SyncBackgroundWorker_WhenRunnerThrows_MarksRunFailed()
    {
        var now = DateTimeOffset.UtcNow;
        var run = SyncRun.Start(Guid.CreateVersion7(), SyncRunType.Full, SyncTrigger.Manual, now);
        var repository = new RecordingSyncRunRepository(run);
        var services = new ServiceCollection();
        services.AddSingleton<ISyncRunRepository>(repository);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISyncRunner>(new ThrowingSyncRunner());
        await using var provider = services.BuildServiceProvider();
        var dispatcher = new SyncRunDispatcher(capacityPerMarketplace: 1);
        var worker = new SyncBackgroundWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            dispatcher,
            NullLogger<SyncBackgroundWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(dispatcher.TryEnqueue(run.Id, Marketplace.Wb));
            await repository.Failed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        Assert.Equal(SyncRunStatus.Failed, run.Status);
        Assert.NotNull(run.FinishedAt);
    }

    private sealed class ThrowingSyncRunner : ISyncRunner
    {
        public Marketplace Marketplace => Marketplace.Wb;

        public Task<SyncStartResult> StartAsync(
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncStartResult> RunNowAsync(
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task ExecuteAsync(Guid runId, CancellationToken cancellationToken)
            => throw new InvalidOperationException("runner failure");

        public Task<SyncStartResult> StartAsync(
            SyncRunType type,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncStartResult> RunNowAsync(
            SyncRunType type,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class RecordingSyncRunRepository(SyncRun run) : ISyncRunRepository
    {
        public TaskCompletionSource<SyncRun> Failed { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SyncRun?> TryStartSelectedAsync(
            Guid accountId,
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> GetAsync(Guid runId, CancellationToken cancellationToken)
            => Task.FromResult<SyncRun?>(runId == run.Id ? run : null);

        public Task SaveAsync(SyncRun savedRun, CancellationToken cancellationToken)
        {
            Failed.TrySetResult(savedRun);
            return Task.CompletedTask;
        }

        public Task<SyncRun?> TryStartAsync(
            Guid accountId,
            SyncRunType type,
            SyncTrigger trigger,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> GetActiveAsync(Guid accountId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> GetLatestSuccessfulAsync(
            Guid accountId,
            SyncRunType? type,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SyncRun>> GetRecentAsync(
            Guid accountId,
            int limit,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<DateTimeOffset?> GetLastSuccessfulFinishedAtAsync(
            Guid accountId,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<DateTimeOffset?> GetLastSuccessfulFinishedAtAsync(
            Guid accountId,
            IReadOnlyCollection<string> blockKeys,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<int> FailAbandonedAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<int> CountFailedSinceAsync(
            Marketplace? marketplace,
            DateTimeOffset since,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}

[Collection(ApiTestGroup.Name)]
public sealed class QueueWorkerTests(ApiFactory factory)
{
    [Fact]
    public async Task ReportBackgroundWorker_OnShutdown_FailsPendingJobs()
    {
        var now = DateTimeOffset.UtcNow;
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var jobs = new[]
        {
            ReportJob.Create(
                ReportJob.SummaryType,
                null,
                new DateOnly(2026, 12, 1),
                new DateOnly(2026, 12, 7),
                null,
                null,
                now,
                workspaceId: workspaceId),
            ReportJob.Create(
                ReportJob.SummaryType,
                null,
                new DateOnly(2026, 12, 8),
                new DateOnly(2026, 12, 14),
                null,
                null,
                now,
                workspaceId: workspaceId),
        };
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ReportJobs.AddRange(jobs);
            await db.SaveChangesAsync();
        }

        try
        {
            var dispatcher = new ReportJobDispatcher(capacity: 10);
            foreach (var job in jobs)
            {
                Assert.True(dispatcher.TryEnqueue(job.Id));
            }

            using var stopping = new CancellationTokenSource();
            var worker = new ReportBackgroundWorker(
                dispatcher,
                factory.Services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<ReportBackgroundWorker>.Instance);
            await worker.StartAsync(stopping.Token);
            stopping.Cancel();
            await worker.StopAsync(CancellationToken.None);

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var reloaded = await verifyDb.ReportJobs
                .AsNoTracking()
                .Where(job => job.Id == jobs[0].Id || job.Id == jobs[1].Id)
                .ToListAsync();
            Assert.Equal(2, reloaded.Count);
            Assert.All(reloaded, job =>
            {
                Assert.Equal(ReportStatus.Failed, job.Status);
                Assert.Equal(ReportJob.ShutdownFailureMessage, job.Error);
                Assert.NotNull(job.CompletedAt);
            });
        }
        finally
        {
            await using var cleanupScope = factory.Services.CreateAsyncScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ids = jobs.Select(job => job.Id).ToArray();
            await db.ReportJobs.Where(job => ids.Contains(job.Id)).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task ReportBackgroundWorker_RetriesPendingDeliveryOnStart()
    {
        var chatId = BotTestApi.NextChatId();
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        var now = DateTimeOffset.UtcNow;
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var job = ReportJob.Create(
            ReportJob.SummaryType,
            null,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 7),
            null,
            chatId,
            now,
            workspaceId: workspaceId);
        job.Start(now);
        var objectKey = $"workspaces/{workspaceId:D}/reports/test/{job.Id}.xlsx";
        job.Complete(objectKey, "report.xlsx", 3, now.AddDays(30), now);
        var storage = factory.Services.GetRequiredService<IFileStorage>();
        await storage.PutAsync(objectKey, new byte[] { 1, 2, 3 }, "application/octet-stream", CancellationToken.None);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ReportJobs.Add(job);
            await db.SaveChangesAsync();
        }

        try
        {
            var dispatcher = new ReportJobDispatcher(capacity: 1);
            var worker = new ReportBackgroundWorker(
                dispatcher,
                factory.Services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<ReportBackgroundWorker>.Instance);
            await worker.StartAsync(CancellationToken.None);
            try
            {
                var delivered = await BotTestApi.WaitForReportAsync(
                    factory,
                    chatId,
                    candidate => candidate.DeliveredAt is not null || candidate.DeliveryError is not null,
                    "Pending report delivery was not retried.");
                Assert.Equal(job.Id, delivered.Id);
                Assert.NotNull(delivered.DeliveredAt);
                Assert.Null(delivered.DeliveryError);
            }
            finally
            {
                await worker.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            await storage.DeleteAsync(objectKey, CancellationToken.None);
            await using var cleanupScope = factory.Services.CreateAsyncScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.ReportJobs.Where(candidate => candidate.Id == job.Id).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task ReportProcessor_RealDatabase_FailsJobWithInvalidType()
    {
        var now = DateTimeOffset.UtcNow;
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var job = ReportJob.Create(
            "bogus",
            null,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 7),
            null,
            null,
            now,
            workspaceId: workspaceId);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ReportJobs.Add(job);
            await db.SaveChangesAsync();
        }

        try
        {
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<IWorkspaceContext>()
                    .EnterSystem(workspaceId);
                var processor = scope.ServiceProvider.GetRequiredService<ReportProcessor>();
                var result = await processor.ProcessAsync(job.Id, CancellationToken.None);
                Assert.Equal(ReportExecutionStatus.Failed, result.Status);
            }

            await using (var verifyScope = factory.Services.CreateAsyncScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var reloaded = await db.ReportJobs
                    .AsNoTracking()
                    .SingleAsync(candidate => candidate.Id == job.Id);
                Assert.Equal(ReportStatus.Failed, reloaded.Status);
                Assert.Equal(ReportJob.DefaultFailureMessage, reloaded.Error);
                Assert.NotNull(reloaded.CompletedAt);
            }
        }
        finally
        {
            await using var cleanupScope = factory.Services.CreateAsyncScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.ReportJobs.Where(candidate => candidate.Id == job.Id).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task SyncBackgroundWorker_OnShutdown_FailsPendingRunsPerMarketplace()
    {
        var now = DateTimeOffset.UtcNow;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var accounts = await db.Accounts
                .Where(account =>
                    account.WorkspaceId == workspaceId && account.Name == Account.DefaultName)
                .ToListAsync();
            var wbAccount = accounts.Single(account => account.Marketplace == Marketplace.Wb);
            var ozonAccount = accounts.Single(account => account.Marketplace == Marketplace.Ozon);
            var wbRun = SyncRun.Start(wbAccount.Id, SyncRunType.Full, SyncTrigger.Manual, now);
            var ozonRun = SyncRun.Start(ozonAccount.Id, SyncRunType.Full, SyncTrigger.Manual, now);
            db.SyncRuns.AddRange(wbRun, ozonRun);
            await db.SaveChangesAsync();

            try
            {
                var dispatcher = new SyncRunDispatcher(capacityPerMarketplace: 4);
                Assert.True(dispatcher.TryEnqueue(wbRun.Id, Marketplace.Wb));
                Assert.True(dispatcher.TryEnqueue(ozonRun.Id, Marketplace.Ozon));

                using var stopping = new CancellationTokenSource();
                var worker = new SyncBackgroundWorker(
                    factory.Services.GetRequiredService<IServiceScopeFactory>(),
                    dispatcher,
                    NullLogger<SyncBackgroundWorker>.Instance);
                await worker.StartAsync(stopping.Token);
                stopping.Cancel();
                await worker.StopAsync(CancellationToken.None);

                await using var verifyScope = factory.Services.CreateAsyncScope();
                var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var reloaded = await verifyDb.SyncRuns
                    .AsNoTracking()
                    .Where(run => run.Id == wbRun.Id || run.Id == ozonRun.Id)
                    .ToListAsync();
                Assert.Equal(2, reloaded.Count);
                Assert.All(reloaded, run =>
                {
                    Assert.Equal(SyncRunStatus.Failed, run.Status);
                    Assert.NotNull(run.FinishedAt);
                });
            }
            finally
            {
                var ids = new[] { wbRun.Id, ozonRun.Id };
                await db.SyncRuns.Where(run => ids.Contains(run.Id)).ExecuteDeleteAsync();
            }
        }
    }
}
