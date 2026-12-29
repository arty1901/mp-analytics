using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.UnitTests.Reports;

public sealed class ReportJobTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 7);

    [Fact]
    public void Create_SetsQueuedStateAndNormalizesInputs()
    {
        var requester = Guid.NewGuid();

        var job = ReportJob.Create(
            "  SUMMARY ",
            Marketplace.Ozon,
            From,
            To,
            requester,
            notifyChatId: 42,
            Now, workspaceId: WorkspaceId);

        Assert.NotEqual(Guid.Empty, job.Id);
        Assert.Equal("summary", job.Type);
        Assert.Equal(Marketplace.Ozon, job.Marketplace);
        Assert.Equal(From, job.PeriodFrom);
        Assert.Equal(To, job.PeriodTo);
        Assert.Equal(ReportStatus.Queued, job.Status);
        Assert.Equal(requester, job.RequestedBy);
        Assert.Equal(42, job.NotifyChatId);
        Assert.Equal(Now, job.CreatedAt);
        Assert.Null(job.StartedAt);
        Assert.Null(job.CompletedAt);
    }

    [Fact]
    public void Create_NormalizesEmptyRequesterToNull()
    {
        var job = ReportJob.Create("summary", null, From, To, Guid.Empty, null, Now, workspaceId: WorkspaceId);

        Assert.Null(job.RequestedBy);
    }

    [Fact]
    public void Create_RejectsInvalidArguments()
    {
        Assert.Throws<ArgumentException>(() => ReportJob.Create(" ", null, From, To, null, null, Now, workspaceId: WorkspaceId));
        Assert.Throws<ArgumentException>(
            () => ReportJob.Create(new string('x', ReportJob.MaxTypeLength + 1), null, From, To, null, null, Now, workspaceId: WorkspaceId));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ReportJob.Create("summary", null, To, From, null, null, Now, workspaceId: WorkspaceId));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ReportJob.Create("summary", null, From, To, null, 0, Now, workspaceId: WorkspaceId));
    }

    [Fact]
    public void Start_Completes_Fails_Expires_AndRecordsDelivery()
    {
        var job = ReportJob.Create("summary", Marketplace.Wb, From, To, null, null, Now, workspaceId: WorkspaceId);
        job.Start(Now.AddMinutes(1));
        Assert.Equal(ReportStatus.Running, job.Status);
        Assert.Equal(Now.AddMinutes(1), job.StartedAt);

        job.Complete("reports/2026/12/id.xlsx", "report.xlsx", 1234, Now.AddDays(30), Now.AddMinutes(2));
        Assert.Equal(ReportStatus.Succeeded, job.Status);
        Assert.Equal("reports/2026/12/id.xlsx", job.ObjectKey);
        Assert.Equal("report.xlsx", job.FileName);
        Assert.Equal(1234, job.SizeBytes);
        Assert.Equal(Now.AddDays(30), job.ExpiresAt);
        Assert.Equal(Now.AddMinutes(2), job.CompletedAt);
        Assert.Null(job.Error);

        job.RecordDeliveryError("  delivery failed  ");
        Assert.Equal("delivery failed", job.DeliveryError);
        Assert.Null(job.DeliveredAt);
        job.RecordDelivery(Now.AddMinutes(3));
        Assert.Equal(Now.AddMinutes(3), job.DeliveredAt);
        Assert.Null(job.DeliveryError);

        job.Expire();
        Assert.Equal(ReportStatus.Expired, job.Status);
        Assert.Null(job.ObjectKey);
    }

    [Fact]
    public void Fail_SetsSafeErrorAndIgnoresEmptyMessage()
    {
        var job = ReportJob.Create("summary", null, From, To, null, null, Now, workspaceId: WorkspaceId);
        job.Start(Now);

        job.Fail(" ", Now.AddMinutes(1));

        Assert.Equal(ReportStatus.Failed, job.Status);
        Assert.Equal(ReportJob.DefaultFailureMessage, job.Error);
        Assert.Equal(Now.AddMinutes(1), job.CompletedAt);
    }

    [Fact]
    public void Transitions_RejectInvalidStates()
    {
        var job = ReportJob.Create("summary", null, From, To, null, null, Now, workspaceId: WorkspaceId);

        Assert.Throws<InvalidOperationException>(() => job.Complete("key", "file.xlsx", 1, Now, Now));
        Assert.Throws<InvalidOperationException>(() => job.Fail("error", Now));
        Assert.Throws<InvalidOperationException>(() => job.Expire());
        Assert.Throws<InvalidOperationException>(() => job.RecordDelivery(Now));
        Assert.Throws<InvalidOperationException>(() => job.RecordDeliveryError("error"));

        job.FailAbandoned("abandoned", Now);
        Assert.Equal(ReportStatus.Failed, job.Status);
        Assert.Equal("abandoned", job.Error);
        Assert.Throws<InvalidOperationException>(() => job.FailAbandoned("again", Now));
        Assert.Throws<InvalidOperationException>(() => job.Start(Now));
    }

    [Fact]
    public void Complete_RejectsNegativeSize()
    {
        var job = ReportJob.Create("summary", null, From, To, null, null, Now, workspaceId: WorkspaceId);
        job.Start(Now);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => job.Complete("key", "file.xlsx", -1, Now, Now));
    }
}
