using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Jobs.Alerts;
using MpAnalytics.UnitTests.Bot;

namespace MpAnalytics.UnitTests.Alerts;

public sealed class AlertCheckJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");

    [Fact]
    public async Task ExecuteAsync_RunsCheckAndSecondRunRespectsCooldown()
    {
        var harness = AlertServiceTests.AlertHarness.Create(Now, Guid.CreateVersion7());
        await harness.SeedAllTypesAsync();
        using var gate = new AlertCheckGate();
        var runner = new AlertCheckRunner(harness.Service, gate, harness.Time);
        var services = new ServiceCollection();
        services.AddScoped(_ => runner);
        services.AddSingleton<IWorkspaceRepository>(CreateWorkspaceRepository());
        services.AddScoped<IWorkspaceContext, WorkspaceContext>();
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
        services.AddSingleton<IWorkspaceRepository>(CreateWorkspaceRepository());
        services.AddScoped<IWorkspaceContext, WorkspaceContext>();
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

    private static FakeWorkspaceRepository CreateWorkspaceRepository()
    {
        var repository = new FakeWorkspaceRepository();
        repository.ActiveWorkspaceIds.Add(WorkspaceId);
        return repository;
    }
}
