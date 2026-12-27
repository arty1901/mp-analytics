using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.UnitTests.Reports;

namespace MpAnalytics.UnitTests.Bot;

public sealed class TelegramBotServiceTests
{
    private const long TelegramUserId = 501L;
    private const long ChatId = 9001L;

    // 22:30 UTC is already the next day in Moscow time (UTC+3).
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 22, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly MoscowToday = new(2026, 12, 28);

    [Fact]
    public async Task HandleAsync_UnknownOrInactiveUser_ReturnsUnauthorizedWithoutReply()
    {
        var missing = new BotContext();
        missing.Allowlist.User = null;
        var missingResult = await missing.Service.HandleAsync(
            Update("/start"),
            CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Unauthorized, missingResult.Outcome);
        Assert.Null(missingResult.Command);
        Assert.Null(missingResult.AllowedUserId);
        Assert.Equal(TelegramUserId, missing.Allowlist.LastTelegramUserId);
        Assert.Empty(missing.Messenger.Messages);
        Assert.Null(missing.Metrics.LastFrom);

        var inactive = new BotContext(isActive: false);
        var inactiveResult = await inactive.Service.HandleAsync(
            Update("/summary"),
            CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Unauthorized, inactiveResult.Outcome);
        Assert.Null(inactiveResult.Command);
        Assert.Empty(inactive.Messenger.Messages);
        Assert.Null(inactive.Metrics.LastFrom);
        Assert.Empty(inactive.Reports.Jobs);
    }

    [Theory]
    [InlineData("/start", "start")]
    [InlineData("/help", "help")]
    public async Task HandleAsync_StartAndHelp_SendHelpText(string text, string expectedCommand)
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update(text), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal(expectedCommand, result.Command);
        Assert.Equal(context.User.Id, result.AllowedUserId);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(ChatId, message.ChatId);
        Assert.Contains("/summary [дней]", message.Text);
        Assert.Contains("/report [дней]", message.Text);
        Assert.Empty(context.Reports.Jobs);
    }

    [Fact]
    public async Task HandleAsync_SummaryDefault_UsesLastSevenMoscowDays()
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update("/summary"), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("summary", result.Command);
        Assert.Equal(context.User.Id, result.AllowedUserId);
        Assert.Equal(MoscowToday.AddDays(-13), context.Metrics.LastFrom);
        Assert.Equal(MoscowToday, context.Metrics.LastTo);
        Assert.Null(context.Metrics.LastMarketplace);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(ChatId, message.ChatId);
        Assert.StartsWith($"Сводка за {MoscowToday.AddDays(-6):dd.MM.yyyy} – {MoscowToday:dd.MM.yyyy}", message.Text);
        Assert.Contains("GMV заказанный: 0,00 ₽", message.Text);
    }

    [Fact]
    public async Task HandleAsync_SummaryWithDaysAndBotMention_ResolvesPeriods()
    {
        var context = new BotContext();

        await context.Service.HandleAsync(Update("/summary 14"), CancellationToken.None);
        Assert.Equal(MoscowToday.AddDays(-27), context.Metrics.LastFrom);
        Assert.Equal(MoscowToday, context.Metrics.LastTo);
        Assert.StartsWith(
            "Сводка за 15.12.2026 – 28.12.2026",
            context.Messenger.Messages[^1].Text);

        await context.Service.HandleAsync(Update("/summary@vladawbbot"), CancellationToken.None);
        Assert.Equal(MoscowToday.AddDays(-13), context.Metrics.LastFrom);
        Assert.Equal(MoscowToday, context.Metrics.LastTo);
        Assert.StartsWith(
            "Сводка за 22.12.2026 – 28.12.2026",
            context.Messenger.Messages[^1].Text);

        await context.Service.HandleAsync(Update("/SUMMARY@vladawbbot 30"), CancellationToken.None);
        Assert.Equal(MoscowToday.AddDays(-59), context.Metrics.LastFrom);
        Assert.Equal(MoscowToday, context.Metrics.LastTo);
        Assert.StartsWith(
            "Сводка за 29.11.2026 – 28.12.2026",
            context.Messenger.Messages[^1].Text);
        Assert.Equal(3, context.Messenger.Messages.Count);
    }

    [Theory]
    [InlineData("/summary 0")]
    [InlineData("/summary 91")]
    [InlineData("/summary abc")]
    [InlineData("/summary 5 6")]
    public async Task HandleAsync_SummaryInvalidDays_SendsHintWithoutQuery(string text)
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update(text), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("summary", result.Command);
        Assert.Null(context.Metrics.LastFrom);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Contains("от 1 до 90", message.Text);
        Assert.Contains("/summary 14", message.Text);
    }

    [Fact]
    public async Task HandleAsync_ReportDefault_CreatesThirtyDayJobWithChatAndUser()
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update("/report"), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("report", result.Command);
        Assert.Equal(context.User.Id, result.AllowedUserId);
        var job = Assert.Single(context.Reports.Jobs);
        Assert.Equal(ReportJob.SummaryType, job.Type);
        Assert.Null(job.Marketplace);
        Assert.Equal(MoscowToday.AddDays(-29), job.PeriodFrom);
        Assert.Equal(MoscowToday, job.PeriodTo);
        Assert.Equal(context.User.Id, job.RequestedBy);
        Assert.Equal(ChatId, job.NotifyChatId);
        Assert.Equal(ReportStatus.Queued, job.Status);
        Assert.Equal([job.Id], context.Queue.Enqueued);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Contains(
            $"Формирую XLSX-отчёт за {MoscowToday.AddDays(-29):dd.MM.yyyy} – {MoscowToday:dd.MM.yyyy}",
            message.Text);
        Assert.Contains("Файл придёт в этот чат.", message.Text);
    }

    [Fact]
    public async Task HandleAsync_ReportWithDays_CreatesRequestedPeriodJob()
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(
            Update("/report@vladawbbot 14"),
            CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("report", result.Command);
        var job = Assert.Single(context.Reports.Jobs);
        Assert.Equal(MoscowToday.AddDays(-13), job.PeriodFrom);
        Assert.Equal(MoscowToday, job.PeriodTo);
        Assert.Equal(context.User.Id, job.RequestedBy);
        Assert.Equal(ChatId, job.NotifyChatId);
        Assert.Equal([job.Id], context.Queue.Enqueued);
    }

    [Theory]
    [InlineData("/report 0")]
    [InlineData("/report 91")]
    [InlineData("/report abc")]
    [InlineData("/report 5 6")]
    public async Task HandleAsync_ReportInvalidDays_SendsHintWithoutCreatingJob(string text)
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update(text), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("report", result.Command);
        Assert.Empty(context.Reports.Jobs);
        Assert.Empty(context.Queue.Enqueued);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Contains("от 1 до 90", message.Text);
        Assert.Contains("/report 14", message.Text);
    }

    [Fact]
    public async Task HandleAsync_NonPositiveChatId_IsIgnoredWithoutReply()
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(
            new TelegramIncomingUpdate(1, -1_001_234_567_890L, TelegramUserId, "/summary"),
            CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Ignored, result.Outcome);
        Assert.Null(result.Command);
        Assert.Null(result.AllowedUserId);
        Assert.Null(context.Allowlist.LastTelegramUserId);
        Assert.Empty(context.Messenger.Messages);
        Assert.Null(context.Metrics.LastFrom);
        Assert.Empty(context.Reports.Jobs);
    }

    [Fact]
    public async Task HandleAsync_UnknownCommand_SendsHint()
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update("/export"), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("unknown", result.Command);
        Assert.Equal(context.User.Id, result.AllowedUserId);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Contains("Неизвестная команда", message.Text);
        Assert.Contains("/summary [дней]", message.Text);
    }

    [Theory]
    [InlineData("привет")]
    [InlineData(null)]
    public async Task HandleAsync_FreeTextOrEmptyText_SendsShortHint(string? text)
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update(text), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("text", result.Command);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal("Доступны команды: /start, /summary, /report, /help.", message.Text);
        Assert.Empty(context.Reports.Jobs);
        Assert.Null(context.Metrics.LastFrom);
    }

    private static TelegramIncomingUpdate Update(string? text)
        => new(1, ChatId, TelegramUserId, text);

    private sealed class BotContext
    {
        public BotContext(bool isActive = true)
        {
            User = AllowedUser.Create("bot_user", TelegramUserId, Now, isActive);
            Allowlist.User = User;
        }

        public AllowedUser User { get; }

        public FakeAllowlistRepository Allowlist { get; } = new();

        public FakeMetricsRepository Metrics { get; } = new();

        public FakeReportJobRepository Reports { get; } = new();

        public FakeReportJobEnqueuer Queue { get; } = new();

        public FakeTelegramMessenger Messenger { get; } = new();

        public TelegramBotService Service => new(
            Allowlist,
            new SummaryMetricsService(Metrics),
            new ReportService(
                Reports,
                new FakeFileStorage(),
                Queue,
                new ReportOptions(),
                new FixedTimeProvider(Now)),
            Messenger,
            new FixedTimeProvider(Now));
    }
}
