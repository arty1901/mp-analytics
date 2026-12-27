using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Jobs.Alerts;
using MpAnalytics.Jobs.Sync;

namespace MpAnalytics.UnitTests.Alerts;

public sealed class AlertsSchedulingTests
{
    [Fact]
    public void Validate_DefaultOptions_AreValid()
        => AlertsScheduling.Validate(new AlertsSchedulingOptions(), "Europe/Moscow");

    [Theory]
    [InlineData("not a cron")]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_InvalidCron_Throws(string cron)
    {
        var options = new AlertsSchedulingOptions { Cron = cron };

        var exception = Assert.Throws<InvalidOperationException>(
            () => AlertsScheduling.Validate(options, "Europe/Moscow"));
        Assert.Contains("Alerts:Scheduling:Cron", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_UnknownTimeZone_Throws()
        => Assert.Throws<InvalidOperationException>(
            () => AlertsScheduling.Validate(new AlertsSchedulingOptions(), "Mars/Olympus"));

    [Fact]
    public void CreateCronExpression_Default_FiresEvery15Minutes()
    {
        var expression = AlertsScheduling.CreateCronExpression(
            new AlertsSchedulingOptions().Cron,
            new SyncSchedulingOptions().TimeZone);

        var first = expression.GetNextValidTimeAfter(
            new DateTimeOffset(2026, 12, 27, 9, 7, 0, TimeSpan.Zero));
        var second = expression.GetNextValidTimeAfter(first!.Value);

        Assert.Equal(new DateTimeOffset(2026, 12, 27, 9, 15, 0, TimeSpan.Zero), first);
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 9, 30, 0, TimeSpan.Zero), second);
    }

    [Fact]
    public async Task SchedulerHostedService_WithInvalidAlertCron_ThrowsOnStart()
    {
        var alertsOptions = new AlertsOptions
        {
            Scheduling = new AlertsSchedulingOptions { Cron = "broken" },
        };
        var service = new SyncSchedulerHostedService(
            new ThrowingServiceProvider(),
            Options.Create(new SyncOptions()),
            Options.Create(new ReportOptions()),
            Options.Create(alertsOptions),
            NullLogger<SyncSchedulerHostedService>.Instance);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.StartAsync(CancellationToken.None));
        Assert.Contains("Alerts:Scheduling:Cron", exception.Message, StringComparison.Ordinal);
    }

    private sealed class ThrowingServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType)
            => throw new InvalidOperationException("Quartz must not be resolved.");
    }
}
