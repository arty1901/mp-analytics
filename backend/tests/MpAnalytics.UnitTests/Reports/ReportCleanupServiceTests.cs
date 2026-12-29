using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.UnitTests.Reports;

public sealed class ReportCleanupServiceTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 7);

    [Fact]
    public async Task CleanupAsync_DeletesExpiredObjectsAndMarksJobsExpired()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage();
        var expired = CreateSucceeded("reports/2026/11/a.xlsx", Now.AddDays(-1));
        var active = CreateSucceeded("reports/2026/12/b.xlsx", Now.AddDays(5));
        repository.Jobs.AddRange([expired, active]);
        storage.Objects[expired.ObjectKey!] = [1];
        storage.Objects[active.ObjectKey!] = [2];
        var service = new ReportCleanupService(repository, storage, new FixedTimeProvider(Now));

        var result = await service.CleanupAsync(CancellationToken.None);

        Assert.Equal(new ReportCleanupResult(Expired: 1, Failed: 0), result);
        Assert.Equal(ReportStatus.Expired, expired.Status);
        Assert.Null(expired.ObjectKey);
        Assert.Equal(ReportStatus.Succeeded, active.Status);
        Assert.Equal("reports/2026/12/b.xlsx", active.ObjectKey);
        Assert.DoesNotContain("reports/2026/11/a.xlsx", storage.Objects.Keys);
        Assert.Contains("reports/2026/12/b.xlsx", storage.Objects.Keys);
        Assert.Equal(1, repository.SaveChangesCalls);
    }

    [Fact]
    public async Task CleanupAsync_WhenDeleteFails_KeepsJobAndCountsFailure()
    {
        var repository = new FakeReportJobRepository();
        var storage = new FakeFileStorage
        {
            DeleteFailure = _ => new StorageException("File storage delete failed."),
        };
        var expired = CreateSucceeded("reports/2026/11/c.xlsx", Now.AddDays(-1));
        repository.Jobs.Add(expired);
        var service = new ReportCleanupService(repository, storage, new FixedTimeProvider(Now));

        var result = await service.CleanupAsync(CancellationToken.None);

        Assert.Equal(new ReportCleanupResult(Expired: 0, Failed: 1), result);
        Assert.Equal(ReportStatus.Succeeded, expired.Status);
        Assert.Equal("reports/2026/11/c.xlsx", expired.ObjectKey);
        Assert.Equal(0, repository.SaveChangesCalls);
    }

    [Fact]
    public async Task CleanupAsync_ContinuesAfterSingleFailure()
    {
        var repository = new FakeReportJobRepository();
        var failedKey = "reports/2026/11/fail.xlsx";
        var storage = new FakeFileStorage
        {
            DeleteFailure = key => key == failedKey
                ? new StorageException("File storage delete failed.")
                : null,
        };
        var ok = CreateSucceeded("reports/2026/11/ok.xlsx", Now.AddDays(-2));
        var failing = CreateSucceeded(failedKey, Now.AddDays(-1));
        repository.Jobs.AddRange([ok, failing]);
        storage.Objects[ok.ObjectKey!] = [1];
        storage.Objects[failing.ObjectKey!] = [2];
        var service = new ReportCleanupService(repository, storage, new FixedTimeProvider(Now));

        var result = await service.CleanupAsync(CancellationToken.None);

        Assert.Equal(new ReportCleanupResult(Expired: 1, Failed: 1), result);
        Assert.Equal(ReportStatus.Expired, ok.Status);
        Assert.Equal(ReportStatus.Succeeded, failing.Status);
        Assert.Equal(failedKey, failing.ObjectKey);
        Assert.Equal(1, repository.SaveChangesCalls);
    }

    private static ReportJob CreateSucceeded(string objectKey, DateTimeOffset expiresAt)
    {
        var created = Now.AddDays(-10);
        var job = ReportJob.Create("summary", null, From, To, null, null, created, workspaceId: WorkspaceId);
        job.Start(created);
        job.Complete(objectKey, "file.xlsx", 10, expiresAt, created);
        return job;
    }
}
