using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.UnitTests.Reports;

public sealed class ReportServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 7);
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");

    [Fact]
    public async Task CreateAsync_CreatesQueuedSummaryJob()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage();
        var time = new FixedTimeProvider(Now);
        var queue = new FakeReportJobEnqueuer();
        var service = new ReportService(repository, storage, queue, new ReportOptions(), time);
        var requester = Guid.NewGuid();

        var result = await service.CreateAsync(
            new ReportCreateRequest(null, Marketplace.Wb, From, To, requester, NotifyChatId: 99, WorkspaceId: WorkspaceId),
            CancellationToken.None);

        Assert.Equal(ReportCreateStatus.Created, result.Status);
        var job = Assert.Single(repository.Jobs);
        Assert.Same(job, result.Job);
        Assert.Equal(ReportJob.SummaryType, job.Type);
        Assert.Equal(Marketplace.Wb, job.Marketplace);
        Assert.Equal(From, job.PeriodFrom);
        Assert.Equal(To, job.PeriodTo);
        Assert.Equal(requester, job.RequestedBy);
        Assert.Equal(99, job.NotifyChatId);
        Assert.Equal(ReportStatus.Queued, job.Status);
        Assert.Equal(Now, job.CreatedAt);
        Assert.Equal([job.Id], queue.Enqueued);
    }

    [Fact]
    public async Task CreateAsync_RecordsReportCreatedAuditWithCorrelationAndSource()
    {
        var repository = new FakeReportJobRepository();
        var queue = new FakeReportJobEnqueuer();
        var service = new ReportService(
            repository,
            new FakeFileStorage(),
            queue,
            new ReportOptions(),
            new FixedTimeProvider(Now));
        var requester = Guid.NewGuid();

        var result = await service.CreateAsync(
            new ReportCreateRequest(
                ReportJob.SummaryType,
                Marketplace.Wb,
                From,
                To,
                requester,
                NotifyChatId: 99,
                CorrelationId: "trace-123",
                AuditSource: "telegram_bot",
                WorkspaceId: WorkspaceId),
            CancellationToken.None);

        Assert.Equal(ReportCreateStatus.Created, result.Status);
        var audit = Assert.Single(repository.Audits);
        Assert.Equal(AuditActions.ReportCreated, audit.Action);
        Assert.Equal(requester, audit.ActorUserId);
        Assert.Equal("report", audit.EntityType);
        Assert.Equal(result.Job!.Id.ToString(), audit.EntityId);
        Assert.Equal("type=summary;source=telegram_bot", audit.Details);
        Assert.Equal("trace-123", audit.CorrelationId);
        Assert.Equal(Now, audit.OccurredAt);
    }

    [Fact]
    public async Task CreateAsync_WhenQueueRejectsJob_MarksJobFailedAndReturnsQueueUnavailable()
    {
        var repository = new FakeReportJobRepository();
        var queue = new FakeReportJobEnqueuer { Accept = false };
        var service = new ReportService(repository, new FakeFileStorage(), queue, new ReportOptions(), new FixedTimeProvider(Now));

        var result = await service.CreateAsync(
            new ReportCreateRequest(ReportJob.SummaryType, null, From, To, null, null, WorkspaceId: WorkspaceId),
            CancellationToken.None);

        Assert.Equal(ReportCreateStatus.QueueUnavailable, result.Status);
        var job = Assert.Single(repository.Jobs);
        Assert.Equal(ReportStatus.Failed, job.Status);
        Assert.Equal(ReportJob.QueueUnavailableFailureMessage, job.Error);
        Assert.Equal(Now, job.CompletedAt);
        Assert.Equal([job.Id], queue.Enqueued);
    }

    [Theory]
    [InlineData("funnel")]
    [InlineData("reviews")]
    [InlineData("search")]
    [InlineData("finance")]
    [InlineData("supplies")]
    [InlineData("prices")]
    public async Task CreateAsync_AcceptsSprint7ReportTypes(string type)
    {
        var repository = new FakeReportJobRepository();
        var queue = new FakeReportJobEnqueuer();
        var service = new ReportService(
            repository,
            new FakeFileStorage(),
            queue,
            new ReportOptions(),
            new FixedTimeProvider(Now));

        var result = await service.CreateAsync(
            new ReportCreateRequest(type, null, From, To, null, null, WorkspaceId: WorkspaceId),
            CancellationToken.None);

        Assert.Equal(ReportCreateStatus.Created, result.Status);
        var job = Assert.Single(repository.Jobs);
        Assert.Equal(type, job.Type);
        Assert.Equal([job.Id], queue.Enqueued);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownType()
    {
        var repository = new FakeReportJobRepository();
        var queue = new FakeReportJobEnqueuer();
        var service = new ReportService(repository, new FakeFileStorage(), queue, new ReportOptions(), new FixedTimeProvider(Now));

        var result = await service.CreateAsync(
            new ReportCreateRequest("csv", null, From, To, null, null, WorkspaceId: WorkspaceId),
            CancellationToken.None);

        Assert.Equal(ReportCreateStatus.InvalidType, result.Status);
        Assert.Null(result.Job);
        Assert.Empty(repository.Jobs);
        Assert.Empty(queue.Enqueued);
    }

    [Fact]
    public async Task CreateAsync_RejectsInvalidAndTooLongPeriod()
    {
        var repository = new FakeReportJobRepository();
        var options = new ReportOptions { MaxPeriodDays = 30 };
        var service = new ReportService(repository, new FakeFileStorage(), new FakeReportJobEnqueuer(), options, new FixedTimeProvider(Now));

        var inverted = await service.CreateAsync(
            new ReportCreateRequest("summary", null, To, From, null, null, WorkspaceId: WorkspaceId),
            CancellationToken.None);
        var tooLong = await service.CreateAsync(
            new ReportCreateRequest("summary", null, From, From.AddDays(30), null, null, WorkspaceId: WorkspaceId),
            CancellationToken.None);

        Assert.Equal(ReportCreateStatus.InvalidPeriod, inverted.Status);
        Assert.Equal(ReportCreateStatus.InvalidPeriod, tooLong.Status);
        Assert.Empty(repository.Jobs);
    }

    [Fact]
    public async Task GetAndList_DelegatesToRepositoryAndClampsLimit()
    {
        var repository = new FakeReportJobRepository();
        var service = new ReportService(repository, new FakeFileStorage(), new FakeReportJobEnqueuer(), new ReportOptions(), new FixedTimeProvider(Now));
        var created = await service.CreateAsync(
            new ReportCreateRequest("summary", null, From, To, null, null, WorkspaceId: WorkspaceId),
            CancellationToken.None);

        var loaded = await service.GetAsync(created.Job!.Id, CancellationToken.None);
        Assert.Same(created.Job, loaded);

        await service.ListAsync(500, CancellationToken.None);
        Assert.Equal(200, repository.LastListLimit);
        await service.ListAsync(0, CancellationToken.None);
        Assert.Equal(1, repository.LastListLimit);
    }

    [Fact]
    public async Task GetDownloadUrl_OnlyForUnexpiredSucceededJob()
    {
        var storage = new FakeFileStorage();
        var time = new FixedTimeProvider(Now);
        var options = new ReportOptions { DownloadUrlTtlMinutes = 5 };
        var service = new ReportService(new FakeReportJobRepository(), storage, new FakeReportJobEnqueuer(), options, time);

        var queued = await CreateJobAsync(service);
        Assert.Null(service.GetDownloadUrl(queued));

        var running = await CreateJobAsync(service);
        running.Start(Now);
        Assert.Null(service.GetDownloadUrl(running));

        var failed = await CreateJobAsync(service);
        failed.Start(Now);
        failed.Fail("error", Now);
        Assert.Null(service.GetDownloadUrl(failed));

        var succeeded = await CreateJobAsync(service);
        succeeded.Start(Now);
        succeeded.Complete("reports/2026/12/a.xlsx", "a.xlsx", 10, Now.AddDays(1), Now);
        var url = service.GetDownloadUrl(succeeded);
        Assert.Equal("https://storage.test/reports/2026/12/a.xlsx?ttl=300", url);

        var expired = await CreateJobAsync(service);
        expired.Start(Now);
        expired.Complete("reports/2026/12/b.xlsx", "b.xlsx", 10, Now.AddHours(1), Now);
        time.Now = Now.AddHours(1);
        Assert.Null(service.GetDownloadUrl(expired));
        Assert.Single(storage.PresignedRequests);
        Assert.Equal(TimeSpan.FromMinutes(5), storage.PresignedRequests[0].Ttl);
    }

    private static async Task<ReportJob> CreateJobAsync(ReportService service)
    {
        var result = await service.CreateAsync(
            new ReportCreateRequest("summary", null, From, To, null, null, WorkspaceId: WorkspaceId),
            CancellationToken.None);
        Assert.Equal(ReportCreateStatus.Created, result.Status);
        Assert.NotNull(result.Job);
        return result.Job!;
    }
}
