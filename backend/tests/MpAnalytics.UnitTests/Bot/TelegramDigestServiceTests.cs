using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.UnitTests.Reports;

namespace MpAnalytics.UnitTests.Bot;

public sealed class TelegramDigestServiceTests
{
    // 22:30 UTC is already the next day in Moscow time (UTC+3).
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 22, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly MoscowToday = new(2026, 12, 28);
    private static readonly DateOnly Yesterday = MoscowToday.AddDays(-1);

    [Fact]
    public async Task SendDailyDigestAsync_SendsPreviousMoscowDayToAllRecipients()
    {
        var context = new DigestContext();
        var alice = AllowedUser.Create("alice", 1001, Now);
        var bob = AllowedUser.Create("bob", 1002, Now);
        context.Allowlist.ActiveRecipients.AddRange([alice, bob]);

        var sent = await context.Service.SendDailyDigestAsync(CancellationToken.None);

        Assert.Equal(2, sent);
        Assert.Equal(Yesterday.AddDays(-1), context.Metrics.LastFrom);
        Assert.Equal(Yesterday, context.Metrics.LastTo);
        Assert.Null(context.Metrics.LastMarketplace);
        Assert.Equal(2, context.Messenger.Messages.Count);
        var aliceMessage = Assert.Single(context.Messenger.Messages, message => message.ChatId == 1001);
        Assert.StartsWith("Дайджест за 27.12.2026", aliceMessage.Text);
        Assert.Contains("Сводка за 27.12.2026 – 27.12.2026", aliceMessage.Text);
        Assert.Contains("GMV заказанный: 0,00 ₽", aliceMessage.Text);
        Assert.Single(context.Messenger.Messages, message => message.ChatId == 1002);
        Assert.Empty(context.Reports.Jobs);
        Assert.Equal(0, context.Ai.InsightCalls);
    }

    [Fact]
    public async Task SendDailyDigestAsync_NoRecipients_ReturnsZeroWithoutSending()
    {
        var context = new DigestContext();

        var sent = await context.Service.SendDailyDigestAsync(CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Null(context.Metrics.LastFrom);
        Assert.Empty(context.Messenger.Messages);
    }

    [Fact]
    public async Task SendDailyDigestAsync_OneRecipientFails_ContinuesWithOthers()
    {
        var context = new DigestContext();
        var alice = AllowedUser.Create("alice", 1001, Now);
        var bob = AllowedUser.Create("bob", 1002, Now);
        context.Allowlist.ActiveRecipients.AddRange([alice, bob]);
        context.Messenger.FailingChatIds.Add(1001);

        var sent = await context.Service.SendDailyDigestAsync(CancellationToken.None);

        Assert.Equal(1, sent);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(1002, message.ChatId);
    }

    [Fact]
    public async Task ScheduleWeeklyReportsAsync_Thursday_CreatesJobsForPreviousMondayToSunday()
    {
        var thursday = new DateTimeOffset(2026, 12, 24, 7, 0, 0, TimeSpan.Zero);
        var context = new DigestContext(thursday);
        var alice = AllowedUser.Create("alice", 1001, thursday);
        var bob = AllowedUser.Create("bob", 1002, thursday);
        context.Allowlist.ActiveRecipients.AddRange([alice, bob]);

        var created = await context.Service.ScheduleWeeklyReportsAsync(CancellationToken.None);

        Assert.Equal(2, created);
        Assert.Equal(2, context.Reports.Jobs.Count);
        var aliceJob = Assert.Single(context.Reports.Jobs, job => job.RequestedBy == alice.Id);
        Assert.Equal(ReportJob.SummaryType, aliceJob.Type);
        Assert.Null(aliceJob.Marketplace);
        Assert.Equal(new DateOnly(2026, 12, 14), aliceJob.PeriodFrom);
        Assert.Equal(new DateOnly(2026, 12, 20), aliceJob.PeriodTo);
        Assert.Equal(1001, aliceJob.NotifyChatId);
        Assert.Equal(ReportStatus.Queued, aliceJob.Status);
        var bobJob = Assert.Single(context.Reports.Jobs, job => job.RequestedBy == bob.Id);
        Assert.Equal(new DateOnly(2026, 12, 14), bobJob.PeriodFrom);
        Assert.Equal(new DateOnly(2026, 12, 20), bobJob.PeriodTo);
        Assert.Equal(1002, bobJob.NotifyChatId);
        Assert.Equal(2, context.Queue.Enqueued.Count);

        Assert.Equal(1, context.Ai.InsightCalls);
        var period = Assert.Single(context.Ai.InsightPeriods);
        Assert.Equal(DigestContext.WorkspaceId, period.WorkspaceId);
        Assert.Equal(new DateOnly(2026, 12, 14), period.From);
        Assert.Equal(new DateOnly(2026, 12, 20), period.To);
        Assert.Equal(2, context.Messenger.Messages.Count);
        var aliceDigest = Assert.Single(context.Messenger.Messages, message => message.ChatId == 1001);
        Assert.StartsWith("Недельный дайджест за 14.12.2026 – 20.12.2026", aliceDigest.Text);
        Assert.Contains("Сводка за 14.12.2026 – 20.12.2026", aliceDigest.Text);
        Assert.Contains("GMV заказанный: 0,00 ₽", aliceDigest.Text);
        Assert.Contains("ИИ-комментарий:\nИнсайт ИИ", aliceDigest.Text);
        Assert.Single(context.Messenger.Messages, message => message.ChatId == 1002);
    }

    [Fact]
    public async Task ScheduleWeeklyReportsAsync_Monday_CreatesJobsForPreviousWeek()
    {
        var monday = new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero);
        var context = new DigestContext(monday);
        var alice = AllowedUser.Create("alice", 1001, monday);
        context.Allowlist.ActiveRecipients.Add(alice);

        var created = await context.Service.ScheduleWeeklyReportsAsync(CancellationToken.None);

        Assert.Equal(1, created);
        var job = Assert.Single(context.Reports.Jobs);
        Assert.Equal(new DateOnly(2026, 12, 21), job.PeriodFrom);
        Assert.Equal(new DateOnly(2026, 12, 27), job.PeriodTo);
        Assert.Equal(alice.Id, job.RequestedBy);
        Assert.Equal(1001, job.NotifyChatId);
        Assert.Equal([job.Id], context.Queue.Enqueued);
    }

    [Fact]
    public async Task ScheduleWeeklyReportsAsync_NoRecipients_ReturnsZero()
    {
        var context = new DigestContext();

        var created = await context.Service.ScheduleWeeklyReportsAsync(CancellationToken.None);

        Assert.Equal(0, created);
        Assert.Empty(context.Reports.Jobs);
        Assert.Empty(context.Queue.Enqueued);
        Assert.Empty(context.Messenger.Messages);
        Assert.Equal(0, context.Ai.InsightCalls);
        Assert.Null(context.Metrics.LastFrom);
    }

    [Fact]
    public async Task ScheduleWeeklyReportsAsync_OneRecipientThrows_ContinuesWithOthers()
    {
        var context = new DigestContext();
        var alice = AllowedUser.Create("alice", 1001, Now);
        var bob = AllowedUser.Create("bob", 1002, Now);
        context.Allowlist.ActiveRecipients.AddRange([alice, bob]);
        context.Reports.AddFailure = job => job.RequestedBy == alice.Id
            ? new InvalidOperationException("boom")
            : null;

        var created = await context.Service.ScheduleWeeklyReportsAsync(CancellationToken.None);

        Assert.Equal(1, created);
        var job = Assert.Single(context.Reports.Jobs);
        Assert.Equal(bob.Id, job.RequestedBy);
        Assert.Equal([job.Id], context.Queue.Enqueued);
        Assert.Equal(1, context.Ai.InsightCalls);
        Assert.Equal(2, context.Messenger.Messages.Count);
        Assert.Single(context.Messenger.Messages, message => message.ChatId == 1001);
        Assert.Single(context.Messenger.Messages, message => message.ChatId == 1002);
    }

    [Fact]
    public async Task ScheduleWeeklyReportsAsync_AiInsightFails_StillSendsStaticDigest()
    {
        var context = new DigestContext();
        var alice = AllowedUser.Create("alice", 1001, Now);
        var bob = AllowedUser.Create("bob", 1002, Now);
        context.Allowlist.ActiveRecipients.AddRange([alice, bob]);
        context.Ai.InsightFailure = new InvalidOperationException("ai down");

        var created = await context.Service.ScheduleWeeklyReportsAsync(CancellationToken.None);

        Assert.Equal(2, created);
        Assert.Equal(2, context.Reports.Jobs.Count);
        Assert.Equal(1, context.Ai.InsightCalls);
        Assert.Equal(2, context.Messenger.Messages.Count);
        Assert.All(context.Messenger.Messages, message =>
        {
            Assert.Contains("Недельный дайджест за", message.Text, StringComparison.Ordinal);
            Assert.Contains("Сводка за", message.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("ИИ-комментарий", message.Text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task ScheduleWeeklyReportsAsync_AiFallbackInsight_IsIncludedInDigest()
    {
        var context = new DigestContext();
        var alice = AllowedUser.Create("alice", 1001, Now);
        context.Allowlist.ActiveRecipients.Add(alice);
        context.Ai.Insight = new AiInsightResult(
            "Детерминированный инсайт",
            Fallback: true,
            new AiTokenUsage(0, 0, 0));

        var created = await context.Service.ScheduleWeeklyReportsAsync(CancellationToken.None);

        Assert.Equal(1, created);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Contains("ИИ-комментарий:\nДетерминированный инсайт", message.Text);
    }

    [Fact]
    public async Task ScheduleWeeklyReportsAsync_OneRecipientSendFails_ContinuesWithOthers()
    {
        var context = new DigestContext();
        var alice = AllowedUser.Create("alice", 1001, Now);
        var bob = AllowedUser.Create("bob", 1002, Now);
        context.Allowlist.ActiveRecipients.AddRange([alice, bob]);
        context.Messenger.FailingChatIds.Add(1001);

        var created = await context.Service.ScheduleWeeklyReportsAsync(CancellationToken.None);

        Assert.Equal(2, created);
        Assert.Equal(2, context.Reports.Jobs.Count);
        Assert.Equal(1, context.Ai.InsightCalls);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(1002, message.ChatId);
        Assert.Contains("Недельный дайджест за", message.Text, StringComparison.Ordinal);
    }

    private sealed class DigestContext
    {
        public static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");

        public DigestContext(DateTimeOffset? now = null)
        {
            Time = new FixedTimeProvider(now ?? Now);
            WorkspaceContext.EnterSystem(WorkspaceId);
        }

        public FixedTimeProvider Time { get; }

        public WorkspaceContext WorkspaceContext { get; } = new();

        public FakeAllowlistRepository Allowlist { get; } = new();

        public FakeMetricsRepository Metrics { get; } = new();

        public FakeReportJobRepository Reports { get; } = new();

        public FakeReportJobEnqueuer Queue { get; } = new();

        public FakeFileStorage Storage { get; } = new();

        public FakeTelegramMessenger Messenger { get; } = new();

        public FakeAiAssistant Ai { get; } = new();

        public TelegramDigestService Service => new(
            Allowlist,
            new SummaryMetricsService(Metrics),
            new ReportService(Reports, Storage, Queue, new ReportOptions(), Time),
            Ai,
            Messenger,
            WorkspaceContext,
            Time);
    }
}
