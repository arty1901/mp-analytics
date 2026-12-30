using MpAnalytics.Core.Sync;

namespace MpAnalytics.UnitTests.Sync;

public sealed class SyncRunTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);
    private static readonly Guid AccountId = Guid.CreateVersion7();

    [Fact]
    public void Start_CreatesRunningRunWithZeroCounts()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.Full, SyncTrigger.Manual, Now);

        Assert.NotEqual(Guid.Empty, run.Id);
        Assert.Equal(7, run.Id.Version);
        Assert.Equal(AccountId, run.AccountId);
        Assert.Equal(SyncRunType.Full, run.Type);
        Assert.Equal(SyncTrigger.Manual, run.Trigger);
        Assert.Equal(SyncRunStatus.Running, run.Status);
        Assert.Equal(Now, run.StartedAt);
        Assert.Null(run.FinishedAt);
        Assert.Null(run.ErrorMessage);
        Assert.Equal(SyncCounts.Zero, run.Counts);
    }

    [Fact]
    public void Complete_FromRunning_SetsSucceededAndCounts()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.Full, SyncTrigger.Manual, Now);
        var counts = new SyncCounts(12, 12, 36, 100, 80);
        var finishedAt = Now.AddSeconds(42);

        run.Complete(counts, finishedAt);

        Assert.Equal(SyncRunStatus.Succeeded, run.Status);
        Assert.Equal(finishedAt, run.FinishedAt);
        Assert.Equal(counts, run.Counts);
        Assert.Null(run.ErrorMessage);
    }

    [Fact]
    public void Fail_FromRunning_SetsFailedAndKeepsCounts()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.Full, SyncTrigger.Manual, Now);
        var counts = new SyncCounts(12, 0, 0, 0, 0);
        var finishedAt = Now.AddSeconds(5);

        run.Fail("WB API unavailable", counts, finishedAt);

        Assert.Equal(SyncRunStatus.Failed, run.Status);
        Assert.Equal(finishedAt, run.FinishedAt);
        Assert.Equal("WB API unavailable", run.ErrorMessage);
        Assert.Equal(counts, run.Counts);
    }

    [Fact]
    public void Fail_TruncatesLongErrorMessage()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.Full, SyncTrigger.Manual, Now);

        run.Fail(new string('x', SyncRun.MaxErrorMessageLength + 50), SyncCounts.Zero, Now);

        Assert.Equal(SyncRun.MaxErrorMessageLength, run.ErrorMessage!.Length);
    }

    [Fact]
    public void Complete_WhenNotRunning_Throws()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.Full, SyncTrigger.Manual, Now);
        run.Complete(SyncCounts.Zero, Now.AddSeconds(1));

        Assert.Throws<InvalidOperationException>(
            () => run.Complete(SyncCounts.Zero, Now.AddSeconds(2)));
    }

    [Fact]
    public void Fail_WhenNotRunning_Throws()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.Full, SyncTrigger.Manual, Now);
        run.Fail("boom", SyncCounts.Zero, Now.AddSeconds(1));

        Assert.Throws<InvalidOperationException>(
            () => run.Fail("again", SyncCounts.Zero, Now.AddSeconds(2)));
    }

    [Fact]
    public void FailAbandoned_MarksRunningRunFailed()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.OrdersStocks, SyncTrigger.Scheduled, Now);

        run.FailAbandoned(Now.AddMinutes(30));

        Assert.Equal(SyncRunStatus.Failed, run.Status);
        Assert.Equal(Now.AddMinutes(30), run.FinishedAt);
        Assert.False(string.IsNullOrWhiteSpace(run.ErrorMessage));
        Assert.Equal(SyncCounts.Zero, run.Counts);
        Assert.Throws<InvalidOperationException>(() => run.FailAbandoned(Now.AddMinutes(31)));
    }

    [Fact]
    public void StartSelected_CreatesSelectedRunWithBlocksAndNoIssues()
    {
        var run = SyncRun.StartSelected(
            AccountId,
            ["prices", "cards"],
            SyncTrigger.Manual,
            Now);

        Assert.Equal(SyncRunType.Selected, run.Type);
        Assert.Equal(["prices", "cards"], run.Blocks);
        Assert.Empty(run.Issues);
        Assert.Equal(SyncRunStatus.Running, run.Status);
    }

    [Fact]
    public void StartSelected_WithoutBlocks_Throws()
    {
        Assert.Throws<ArgumentException>(() => SyncRun.StartSelected(
            AccountId,
            [],
            SyncTrigger.Manual,
            Now));
    }

    [Fact]
    public void Start_WithSelectedType_UsesSelectedFactory()
    {
        Assert.Throws<ArgumentException>(() => SyncRun.Start(
            AccountId,
            SyncRunType.Selected,
            SyncTrigger.Manual,
            Now));
    }

    [Fact]
    public void Start_NonSelectedTypeWithBlocks_Throws()
    {
        Assert.Throws<ArgumentException>(() => SyncRun.Start(
            AccountId,
            SyncRunType.Full,
            SyncTrigger.Manual,
            Now,
            ["cards"]));
    }

    [Fact]
    public void AddIssue_DeduplicatesAndSurvivesCompletion()
    {
        var run = SyncRun.StartSelected(AccountId, ["orders"], SyncTrigger.Manual, Now);
        var issue = new SyncIssue(
            "orders",
            "Заказы",
            "warning",
            "Не более 80 000 строк за один ответ.");

        run.AddIssue(issue);
        run.AddIssue(issue);
        run.Complete(SyncCounts.Zero, Now.AddMinutes(1));

        var stored = Assert.Single(run.Issues);
        Assert.Equal(issue, stored);
    }

    [Fact]
    public void AddIssue_AfterCompletion_Throws()
    {
        var run = SyncRun.Start(AccountId, SyncRunType.Full, SyncTrigger.Manual, Now);
        run.Complete(SyncCounts.Zero, Now.AddMinutes(1));

        Assert.Throws<InvalidOperationException>(() => run.AddIssue(new SyncIssue(
            "cards",
            "Карточки товаров",
            "warning",
            "test")));
    }
}
