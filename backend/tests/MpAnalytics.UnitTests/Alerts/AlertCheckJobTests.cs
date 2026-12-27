using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Jobs.Alerts;

namespace MpAnalytics.UnitTests.Alerts;

public sealed class AlertCheckJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExecuteAsync_RunsCheckAndSecondRunRespectsCooldown()
    {
        var harness = AlertServiceTests.AlertHarness.Create(Now, Guid.CreateVersion7());
        await harness.SeedAllTypesAsync();
        using var gate = new AlertCheckGate();
        var runner = new AlertCheckRunner(harness.Service, gate, harness.Time);
        var services = new ServiceCollection();
        services.AddScoped(_ => runner);
        await using var provider = services.BuildServiceProvider();
        var job = new AlertCheckJob(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AlertCheckJob>.Instance);

        await job.ExecuteAsync(CancellationToken.None);

        Assert.Equal(9, harness.Repository.Events.Count);
        Assert.All(harness.Repository.Events, alertEvent => Assert.NotNull(alertEvent.RuleId));

        await job.ExecuteAsync(CancellationToken.None);

        Assert.Equal(9, harness.Repository.Events.Count);
    }

    [Fact]
    public async Task ExecuteAsync_WhenGateIsHeld_SkipsWithoutCreatingEvents()
    {
        var harness = AlertServiceTests.AlertHarness.Create(Now, Guid.CreateVersion7());
        await harness.SeedAllTypesAsync();
        using var gate = new AlertCheckGate();
        var runner = new AlertCheckRunner(harness.Service, gate, harness.Time);
        var services = new ServiceCollection();
        services.AddScoped(_ => runner);
        await using var provider = services.BuildServiceProvider();
        var job = new AlertCheckJob(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AlertCheckJob>.Instance);
        Assert.True(gate.TryEnter());

        try
        {
            await job.ExecuteAsync(CancellationToken.None);
        }
        finally
        {
            gate.Exit();
        }

        Assert.Empty(harness.Repository.Events);
    }
}
