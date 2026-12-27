using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Jobs.Reports;
using MpAnalytics.Jobs.Sync;

namespace MpAnalytics.UnitTests.Sync;

public sealed class ReportsSchedulingTests
{
    [Fact]
    public void Validate_DefaultOptions_AreValid()
        => ReportsScheduling.Validate(
            new ReportSchedulingOptions(),
            new SyncSchedulingOptions().TimeZone);

    [Theory]
    [InlineData("not a cron", "0 0 9 ? * 2", "0 45 3 * * ?")]
    [InlineData("0 0 9 * * ?", "invalid", "0 45 3 * * ?")]
    [InlineData("0 0 9 * * ?", "0 0 9 ? * 2", "")]
    public void Validate_InvalidCron_Throws(string daily, string weekly, string cleanup)
    {
        var options = new ReportSchedulingOptions
        {
            DailyDigestCron = daily,
            WeeklyReportCron = weekly,
            ReportCleanupCron = cleanup,
        };

        Assert.Throws<InvalidOperationException>(
            () => ReportsScheduling.Validate(options, "Europe/Moscow"));
    }

    [Fact]
    public void Validate_UnknownTimeZone_Throws()
        => Assert.Throws<InvalidOperationException>(
            () => ReportsScheduling.Validate(new ReportSchedulingOptions(), "Mars/Olympus"));

    [Fact]
    public void CreateCronExpression_DailyDigest_FiresAt0900MskEveryDay()
    {
        var options = new ReportSchedulingOptions();
        var expression = ReportsScheduling.CreateCronExpression(
            options.DailyDigestCron,
            new SyncSchedulingOptions().TimeZone);

        var first = expression.GetNextValidTimeAfter(
            new DateTimeOffset(2026, 12, 27, 0, 0, 1, TimeSpan.Zero));
        var second = expression.GetNextValidTimeAfter(first!.Value);

        Assert.Equal(new DateTimeOffset(2026, 12, 27, 6, 0, 0, TimeSpan.Zero), first);
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 6, 0, 0, TimeSpan.Zero), second);
    }

    [Fact]
    public void CreateCronExpression_WeeklyReport_FiresOnMondayAt0900Msk()
    {
        var options = new ReportSchedulingOptions();
        var expression = ReportsScheduling.CreateCronExpression(
            options.WeeklyReportCron,
            new SyncSchedulingOptions().TimeZone);

        var next = expression.GetNextValidTimeAfter(
            new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero));
        var following = expression.GetNextValidTimeAfter(next!.Value);

        Assert.Equal(new DateTimeOffset(2026, 12, 28, 6, 0, 0, TimeSpan.Zero), next);
        Assert.Equal(new DateTimeOffset(2027, 1, 4, 6, 0, 0, TimeSpan.Zero), following);
    }

    [Fact]
    public void CreateCronExpression_UsesTimeZoneFromSyncOptions()
    {
        var syncOptions = new SyncSchedulingOptions { TimeZone = "Asia/Yekaterinburg" };
        var expression = ReportsScheduling.CreateCronExpression(
            new ReportSchedulingOptions().DailyDigestCron,
            syncOptions.TimeZone);

        var next = expression.GetNextValidTimeAfter(
            new DateTimeOffset(2026, 12, 27, 0, 0, 1, TimeSpan.Zero));

        Assert.Equal(new DateTimeOffset(2026, 12, 27, 4, 0, 0, TimeSpan.Zero), next);
    }

    [Fact]
    public async Task SchedulerHostedService_WithInvalidReportCron_ThrowsOnStart()
    {
        var reportOptions = new ReportOptions
        {
            Scheduling = new ReportSchedulingOptions { DailyDigestCron = "broken" },
        };
        var service = new SyncSchedulerHostedService(
            new ThrowingServiceProvider(),
            Options.Create(new SyncOptions()),
            Options.Create(reportOptions),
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
