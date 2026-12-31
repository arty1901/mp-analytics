using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Jobs.Sync;
using MpAnalytics.UnitTests.Bot;
using MpAnalytics.UnitTests.Reports;
using Quartz;
using Quartz.Impl.Matchers;

namespace MpAnalytics.UnitTests.Sync;

public sealed class SyncSchedulerTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");
    [Fact]
    public async Task Scheduler_StartsSchedulesJobsAndExecutesJobsThroughDi()
    {
        var runner = new RecordingSyncRunner();
        var ozonRunner = new RecordingOzonSyncRunner();
        var rawPayloads = new RecordingRawPayloadRepository();
        var snapshots = new RecordingSnapshotCleanupRepository();
        var allowlist = new FakeAllowlistRepository();
        var metrics = new FakeMetricsRepository();
        var reportJobs = new FakeReportJobRepository();
        var fileStorage = new FakeFileStorage();
        var reportQueue = new FakeReportJobEnqueuer();
        var messenger = new FakeTelegramMessenger();
        var now = DateTimeOffset.UtcNow;
        var expiredReport = ReportJob.Create(
            ReportJob.SummaryType,
            null,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 2),
            null,
            null,
            now.AddDays(-31), workspaceId: WorkspaceId);
        expiredReport.Start(now.AddDays(-31));
        expiredReport.Complete("reports/test/expired.xlsx", "expired.xlsx", 1, now.AddDays(-1), now.AddDays(-31));
        reportJobs.Jobs.Add(expiredReport);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IWbSyncRunner>(runner);
        services.AddSingleton<IOzonSyncRunner>(ozonRunner);
        services.AddSingleton<IRawPayloadRepository>(rawPayloads);
        services.AddSingleton<ISnapshotCleanupRepository>(snapshots);
        services.AddSingleton<IAllowlistRepository>(allowlist);
        services.AddSingleton<IMetricsRepository>(metrics);
        services.AddSingleton<IReportJobRepository>(reportJobs);
        services.AddSingleton<IFileStorage>(fileStorage);
        services.AddSingleton<IReportJobEnqueuer>(reportQueue);
        services.AddSingleton<ITelegramMessenger>(messenger);
        services.AddSingleton<IWeeklyInsightsGenerator>(new FakeWeeklyInsightsGenerator());
        var workspaces = new FakeWorkspaceRepository();
        workspaces.ActiveWorkspaceIds.Add(WorkspaceId);
        services.AddSingleton<IWorkspaceRepository>(workspaces);
        services.AddScoped<IWorkspaceContext, WorkspaceContext>();
        services.AddScoped<SummaryMetricsService>();
        services.AddScoped<ReportService>();
        services.AddScoped<TelegramDigestService>();
        services.AddScoped<ReportCleanupService>();
        services.AddSingleton(new ReportOptions());
        services.AddSyncJobs(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Alerts:Scheduling:Cron"] = "0 0 0 1 1 ? 2099",
            })
            .Build());
        await using var provider = services.BuildServiceProvider();
        var hostedService = provider
            .GetServices<IHostedService>()
            .OfType<SyncSchedulerHostedService>()
            .Single();

        await hostedService.StartAsync(CancellationToken.None);
        try
        {
            var scheduler = await provider
                .GetRequiredService<ISchedulerFactory>()
                .GetScheduler(CancellationToken.None);
            Assert.True(scheduler.IsStarted);

            var jobKeys = await scheduler.GetJobKeys(
                GroupMatcher<JobKey>.AnyGroup(),
                CancellationToken.None);
            Assert.Equal(10, jobKeys.Count);
            Assert.Contains(jobKeys, key => key.Name == "wb-full-sync");
            Assert.Contains(jobKeys, key => key.Name == "wb-orders-stocks-sync");
            Assert.Contains(jobKeys, key => key.Name == "ozon-full-sync");
            Assert.Contains(jobKeys, key => key.Name == "ozon-orders-stocks-sync");
            Assert.Contains(jobKeys, key => key.Name == "raw-payload-cleanup");
            Assert.Contains(jobKeys, key => key.Name == "daily-digest");
            Assert.Contains(jobKeys, key => key.Name == "weekly-report");
            Assert.Contains(jobKeys, key => key.Name == "report-cleanup");
            Assert.Contains(jobKeys, key => key.Name == "alert-check");
            Assert.Contains(jobKeys, key => key.Name == "workspace-deletion");

            await scheduler.TriggerJob(new JobKey("wb-orders-stocks-sync"), CancellationToken.None);
            await scheduler.TriggerJob(new JobKey("ozon-orders-stocks-sync"), CancellationToken.None);
            await scheduler.TriggerJob(new JobKey("raw-payload-cleanup"), CancellationToken.None);
            await scheduler.TriggerJob(new JobKey("daily-digest"), CancellationToken.None);
            await scheduler.TriggerJob(new JobKey("weekly-report"), CancellationToken.None);
            await scheduler.TriggerJob(new JobKey("report-cleanup"), CancellationToken.None);

            var call = await runner.OrdersStocksCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(SyncRunType.OrdersStocks, call.Type);
            Assert.Equal(SyncTrigger.Scheduled, call.Trigger);
            var ozonCall = await ozonRunner.OrdersStocksCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(SyncRunType.OrdersStocks, ozonCall.Type);
            Assert.Equal(SyncTrigger.Scheduled, ozonCall.Trigger);
            await rawPayloads.CleanupCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, rawPayloads.DeleteCalls);
            await snapshots.CleanupCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, snapshots.DeleteCalls);
            await WaitUntilAsync(
                () => allowlist.ListCalls >= 2,
                "Daily digest and weekly report jobs did not run.");
            await WaitUntilAsync(
                () => expiredReport.Status == ReportStatus.Expired,
                "Report cleanup job did not expire the report.");
            Assert.Empty(messenger.Messages);
            Assert.Empty(reportQueue.Enqueued);
            Assert.Single(reportJobs.Jobs);
        }
        finally
        {
            await hostedService.StopAsync(CancellationToken.None);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string failureMessage)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException(failureMessage);
    }

    private sealed class RecordingSyncRunner : IWbSyncRunner
    {
        public Marketplace Marketplace => Marketplace.Wb;

        public TaskCompletionSource<(SyncRunType Type, SyncTrigger Trigger)> OrdersStocksCalled { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SyncStartResult> StartAsync(
            SyncRunType type,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));

        public Task ExecuteAsync(Guid runId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<SyncStartResult> StartAsync(
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));

        public Task<SyncStartResult> RunNowAsync(
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));

        public Task<SyncStartResult> RunNowAsync(
            SyncRunType type,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
        {
            if (type == SyncRunType.OrdersStocks)
            {
                OrdersStocksCalled.TrySetResult((type, trigger));
            }

            return Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));
        }
    }

    private sealed class RecordingOzonSyncRunner : IOzonSyncRunner
    {
        public Marketplace Marketplace => Marketplace.Ozon;

        public TaskCompletionSource<(SyncRunType Type, SyncTrigger Trigger)> OrdersStocksCalled { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SyncStartResult> StartAsync(
            SyncRunType type,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));

        public Task ExecuteAsync(Guid runId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<SyncStartResult> StartAsync(
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));

        public Task<SyncStartResult> RunNowAsync(
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
            => Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));

        public Task<SyncStartResult> RunNowAsync(
            SyncRunType type,
            SyncTrigger trigger,
            CancellationToken cancellationToken)
        {
            if (type == SyncRunType.OrdersStocks)
            {
                OrdersStocksCalled.TrySetResult((type, trigger));
            }

            return Task.FromResult(new SyncStartResult(SyncStartStatus.NotConfigured, null, null));
        }
    }

    private sealed class RecordingRawPayloadRepository : IRawPayloadRepository
    {
        public TaskCompletionSource CleanupCalled { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int DeleteCalls { get; private set; }

        public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
        {
            DeleteCalls++;
            CleanupCalled.TrySetResult();
            return Task.FromResult(0);
        }
    }

    private sealed class RecordingSnapshotCleanupRepository : ISnapshotCleanupRepository
    {
        public TaskCompletionSource CleanupCalled { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int DeleteCalls { get; private set; }

        public Task<SnapshotCleanupResult> DeleteOlderThanAsync(
            DateTimeOffset cutoff,
            int batchSize,
            CancellationToken cancellationToken)
        {
            DeleteCalls++;
            CleanupCalled.TrySetResult();
            return Task.FromResult(new SnapshotCleanupResult(0, 0));
        }
    }

    private sealed class FakeWeeklyInsightsGenerator : IWeeklyInsightsGenerator
    {
        public Task<AiInsightResult> GenerateWeeklyInsightsAsync(
            Guid workspaceId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => Task.FromResult(new AiInsightResult(
                "Инсайт",
                Fallback: false,
                new AiTokenUsage(0, 0, 0)));
    }
}
