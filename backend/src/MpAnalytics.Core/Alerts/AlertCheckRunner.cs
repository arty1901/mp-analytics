namespace MpAnalytics.Core.Alerts;

public sealed class AlertCheckGate : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public bool TryEnter() => gate.Wait(0);

    public void Exit() => gate.Release();

    public void Dispose()
    {
        gate.Dispose();
        GC.SuppressFinalize(this);
    }
}

public sealed record AlertCheckOutcome(
    bool Started,
    AlertCheckSummary? Summary,
    DateTimeOffset CheckedAt);

public sealed class AlertCheckRunner(
    AlertService alertService,
    AlertCheckGate gate,
    TimeProvider timeProvider)
{
    public async Task<AlertCheckOutcome> TryCheckAsync(CancellationToken cancellationToken)
    {
        if (!gate.TryEnter())
        {
            return new AlertCheckOutcome(false, null, timeProvider.GetUtcNow());
        }

        try
        {
            var summary = await alertService.CheckAsync(cancellationToken);
            return new AlertCheckOutcome(true, summary, timeProvider.GetUtcNow());
        }
        finally
        {
            gate.Exit();
        }
    }
}
