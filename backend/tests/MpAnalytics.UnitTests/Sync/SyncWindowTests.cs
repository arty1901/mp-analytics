using MpAnalytics.Core.Sync;

namespace MpAnalytics.UnitTests.Sync;

public sealed class SyncWindowTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly SyncOptions Options = new()
    {
        InitialBackfillDays = 30,
        OverlapMinutes = 10,
    };

    [Fact]
    public void ComputeOrdersFrom_FirstRun_ReturnsBackfillWindow()
    {
        var from = WbSyncWindow.ComputeOrdersFrom(Now, lastSuccessfulFinishedAt: null, Options);

        Assert.Equal(Now.AddDays(-30), from);
    }

    [Fact]
    public void ComputeOrdersFrom_AfterSuccessfulRun_ReturnsLastFinishedMinusOverlap()
    {
        var lastFinished = Now.AddHours(-1);

        var from = WbSyncWindow.ComputeOrdersFrom(Now, lastFinished, Options);

        Assert.Equal(lastFinished.AddMinutes(-10), from);
    }

    [Fact]
    public void ComputeOrdersFrom_OldSuccessfulRun_ClampsToBackfillWindow()
    {
        var from = WbSyncWindow.ComputeOrdersFrom(Now, Now.AddDays(-60), Options);

        Assert.Equal(Now.AddDays(-30), from);
    }

    [Fact]
    public void ComputeOrdersFrom_FutureSuccessfulRun_ClampsToNow()
    {
        var from = WbSyncWindow.ComputeOrdersFrom(Now, Now.AddHours(1), Options);

        Assert.Equal(Now, from);
    }
}
