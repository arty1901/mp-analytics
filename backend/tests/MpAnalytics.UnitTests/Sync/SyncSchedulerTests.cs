using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Sync;
using MpAnalytics.Jobs.Sync;
using Quartz;
using Quartz.Impl.Matchers;

namespace MpAnalytics.UnitTests.Sync;

public sealed class SyncSchedulerTests
{
    [Fact]
    public async Task Scheduler_StartsSchedulesJobsAndExecutesJobsThroughDi()
    {
        var runner = new RecordingSyncRunner();
        var ozonRunner = new RecordingOzonSyncRunner();
        var rawPayloads = new RecordingRawPayloadRepository();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IWbSyncRunner>(runner);
        services.AddSingleton<IOzonSyncRunner>(ozonRunner);
        services.AddSingleton<IRawPayloadRepository>(rawPayloads);
        services.AddSyncJobs(new ConfigurationBuilder().Build());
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
            Assert.Equal(5, jobKeys.Count);
            Assert.Contains(jobKeys, key => key.Name == "wb-full-sync");
            Assert.Contains(jobKeys, key => key.Name == "wb-orders-stocks-sync");
            Assert.Contains(jobKeys, key => key.Name == "ozon-full-sync");
            Assert.Contains(jobKeys, key => key.Name == "ozon-orders-stocks-sync");
            Assert.Contains(jobKeys, key => key.Name == "raw-payload-cleanup");

            await scheduler.TriggerJob(new JobKey("wb-orders-stocks-sync"), CancellationToken.None);
            await scheduler.TriggerJob(new JobKey("ozon-orders-stocks-sync"), CancellationToken.None);
            await scheduler.TriggerJob(new JobKey("raw-payload-cleanup"), CancellationToken.None);

            var call = await runner.OrdersStocksCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(SyncRunType.OrdersStocks, call.Type);
            Assert.Equal(SyncTrigger.Scheduled, call.Trigger);
            var ozonCall = await ozonRunner.OrdersStocksCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(SyncRunType.OrdersStocks, ozonCall.Type);
            Assert.Equal(SyncTrigger.Scheduled, ozonCall.Trigger);
            await rawPayloads.CleanupCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, rawPayloads.DeleteCalls);
        }
        finally
        {
            await hostedService.StopAsync(CancellationToken.None);
        }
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
}
