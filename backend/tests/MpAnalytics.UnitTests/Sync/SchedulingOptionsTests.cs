using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Jobs.Alerts;
using MpAnalytics.Jobs.Sync;

namespace MpAnalytics.UnitTests.Sync;

public sealed class SchedulingOptionsTests
{
    [Fact]
    public void Validate_DefaultOptions_AreValid()
    {
        SyncScheduling.Validate(new SyncSchedulingOptions());
    }

    [Theory]
    [InlineData("not a cron", "0 0/30 9-21 * * ?", "0 30 3 * * ?")]
    [InlineData("0 0 3 * * ?", "invalid", "0 30 3 * * ?")]
    [InlineData("0 0 3 * * ?", "0 0/30 9-21 * * ?", "")]
    public void Validate_InvalidCron_Throws(string fullCron, string ordersStocksCron, string rawCleanupCron)
    {
        var options = new SyncSchedulingOptions
        {
            FullSyncCron = fullCron,
            OrdersStocksCron = ordersStocksCron,
            RawCleanupCron = rawCleanupCron,
        };

        Assert.Throws<InvalidOperationException>(() => SyncScheduling.Validate(options));
    }

    [Fact]
    public void Validate_UnknownTimeZone_Throws()
    {
        var options = new SyncSchedulingOptions { TimeZone = "Mars/Olympus" };

        Assert.Throws<InvalidOperationException>(() => SyncScheduling.Validate(options));
    }

    [Fact]
    public void CreateCronExpression_FullSync_FiresAt0300Msk()
    {
        var options = new SyncSchedulingOptions();
        var expression = SyncScheduling.CreateCronExpression(
            options.FullSyncCron,
            options.TimeZone);

        var next = expression.GetNextValidTimeAfter(
            new DateTimeOffset(2026, 12, 27, 0, 0, 1, TimeSpan.Zero));

        Assert.Equal(
            new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero),
            next);
    }

    [Fact]
    public void CreateCronExpression_OrdersStocks_FiresEvery30MinutesInWorkHoursMsk()
    {
        var options = new SyncSchedulingOptions();
        var expression = SyncScheduling.CreateCronExpression(
            options.OrdersStocksCron,
            options.TimeZone);

        var first = expression.GetNextValidTimeAfter(
            new DateTimeOffset(2026, 12, 27, 5, 59, 0, TimeSpan.Zero));
        var afterEvening = expression.GetNextValidTimeAfter(
            new DateTimeOffset(2026, 12, 27, 18, 31, 0, TimeSpan.Zero));

        Assert.Equal(new DateTimeOffset(2026, 12, 27, 6, 0, 0, TimeSpan.Zero), first);
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 6, 0, 0, TimeSpan.Zero), afterEvening);
    }

    [Fact]
    public void AddSyncJobs_RegistersSchedulerHostedService()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        services.AddSyncJobs(configuration);

        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IHostedService)
            && descriptor.ImplementationType == typeof(SyncSchedulerHostedService));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(AlertCheckJob));
    }

    [Fact]
    public void AddSyncJobs_BindsAlertsSchedulingOptions()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Alerts:Scheduling:Enabled"] = "false",
                ["Alerts:Scheduling:Cron"] = "0 0 * * * ?",
            })
            .Build();

        services.AddSyncJobs(configuration);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AlertsOptions>>().Value;

        Assert.False(options.Scheduling.Enabled);
        Assert.Equal("0 0 * * * ?", options.Scheduling.Cron);
    }

    [Fact]
    public async Task SchedulerHostedService_WhenDisabled_DoesNotResolveQuartz()
    {
        var options = new SyncOptions
        {
            Scheduling = new SyncSchedulingOptions { Enabled = false },
        };
        var service = new SyncSchedulerHostedService(
            new ThrowingServiceProvider(),
            Options.Create(options),
            Options.Create(new ReportOptions()),
            Options.Create(new AlertsOptions()),
            NullLogger<SyncSchedulerHostedService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task SchedulerHostedService_WithInvalidCron_ThrowsOnStart()
    {
        var options = new SyncOptions
        {
            Scheduling = new SyncSchedulingOptions
            {
                Enabled = true,
                FullSyncCron = "broken",
            },
        };
        var service = new SyncSchedulerHostedService(
            new ThrowingServiceProvider(),
            Options.Create(options),
            Options.Create(new ReportOptions()),
            Options.Create(new AlertsOptions()),
            NullLogger<SyncSchedulerHostedService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.StartAsync(CancellationToken.None));
    }

    private sealed class ThrowingServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType)
            => throw new InvalidOperationException("Quartz must not be resolved.");
    }
}
