using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Sync;

namespace MpAnalytics.UnitTests.Sync;

public sealed class MarketplaceSyncRunnerTests
{
    [Fact]
    public async Task ExecuteAsync_WhenInitialReadFails_MarksRunFailed()
    {
        var now = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var run = SyncRun.Start(Guid.CreateVersion7(), SyncRunType.Full, SyncTrigger.Manual, now);
        var repository = new FailFirstReadRepository(run);
        var runner = new TestSyncRunner(repository, new FixedTimeProvider(now));

        await runner.ExecuteAsync(run.Id, CancellationToken.None);

        Assert.Equal(SyncRunStatus.Failed, run.Status);
        Assert.Equal(now, run.FinishedAt);
        Assert.Equal(1, repository.SaveCalls);
    }

    private sealed class TestSyncRunner(
        ISyncRunRepository syncRunRepository,
        TimeProvider timeProvider)
        : MarketplaceSyncRunner(
            new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql("Host=localhost;Database=unused")
                .Options),
            null!,
            syncRunRepository,
            null!,
            null!,
            null!,
            Microsoft.Extensions.Options.Options.Create(new SyncOptions()),
            timeProvider,
            NullLogger.Instance)
    {
        public override Marketplace Marketplace => Marketplace.Wb;

        protected override string DisplayName => "Test";

        protected override bool TryValidateCredentialsJson(string credentialsJson) => true;

        protected override Task ExecuteStagesAsync(
            SyncRun run,
            Account account,
            string credentialsJson,
            IReadOnlyDictionary<string, DateTimeOffset> orderWindows,
            SyncProgress progress,
            CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class FailFirstReadRepository(SyncRun run) : ISyncRunRepository
    {
        private int getCalls;

        public int SaveCalls { get; private set; }

        public Task<SyncRun?> TryStartSelectedAsync(
            Guid accountId,
            IReadOnlyList<string> blocks,
            SyncTrigger trigger,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SyncRun?> GetAsync(Guid runId, CancellationToken cancellationToken)
        {
            getCalls++;
            if (getCalls == 1)
            {
                return Task.FromException<SyncRun?>(new InvalidOperationException("database unavailable"));
            }

            return Task.FromResult<SyncRun?>(runId == run.Id ? run : null);
        }

        public Task SaveAsync(SyncRun savedRun, CancellationToken cancellationToken)
        {
            SaveCalls++;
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
