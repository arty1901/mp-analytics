using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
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
        Assert.Contains("/ask <вопрос>", message.Text);
        Assert.Contains("/alerts", message.Text);
        Assert.Contains("/sync", message.Text);
        Assert.Contains("/settings", message.Text);
        Assert.Contains("/costs", message.Text);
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
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task HandleAsync_EmptyText_SendsShortHintWithoutCallingAi(string? text)
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update(text), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("text", result.Command);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(TelegramBotService.EmptyTextHint, message.Text);
        Assert.Contains("/alerts", message.Text);
        Assert.Contains("/costs", message.Text);
        Assert.Empty(context.Ai.Commands);
        Assert.Empty(context.Reports.Jobs);
        Assert.Null(context.Metrics.LastFrom);
    }

    [Fact]
    public async Task HandleAsync_AskCommand_CallsAiWithContextPeriodAndChat()
    {
        var context = new BotContext();
        var table = new AiTable(
            "Ключевые KPI за 22.12.2026 – 28.12.2026",
            [
                new("metric", "Показатель", AiColumnFormat.Text),
                new("current", "Значение", AiColumnFormat.Money),
            ],
            [
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["metric"] = "GMV выкупленный",
                    ["current"] = "1 500,00 ₽",
                },
            ]);
        context.Ai.AskHandler = _ => AiAskResult.Answered(FakeAiAssistant.Answer(
            "GMV выкупленный 1 500,00 ₽",
            table));

        var result = await context.Service.HandleAsync(
            Update("/ask@vladawbbot Почему упала выручка?"),
            CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("ask", result.Command);
        Assert.Equal(context.User.Id, result.AllowedUserId);
        var command = Assert.Single(context.Ai.Commands);
        Assert.Equal(context.User.Id, command.UserId);
        Assert.Equal("Почему упала выручка?", command.Question);
        Assert.Equal("telegram", command.Context);
        Assert.Equal(MoscowToday.AddDays(-6), command.From);
        Assert.Equal(MoscowToday, command.To);
        Assert.Null(command.Marketplace);
        Assert.Equal(ChatId, command.NotifyChatId);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(ChatId, message.ChatId);
        Assert.Equal(
            "GMV выкупленный 1 500,00 ₽\n\n"
            + "Ключевые KPI за 22.12.2026 – 28.12.2026\n"
            + "Показатель | Значение\n"
            + "GMV выкупленный | 1 500,00 ₽",
            message.Text);
    }

    [Theory]
    [InlineData("/ask")]
    [InlineData("/ask   ")]
    [InlineData("/ASK@vladawbbot")]
    public async Task HandleAsync_AskWithoutQuestion_SendsHintWithoutCallingAi(string text)
    {
        var context = new BotContext();

        var result = await context.Service.HandleAsync(Update(text), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("ask", result.Command);
        Assert.Empty(context.Ai.Commands);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(TelegramBotService.EmptyAskHint, message.Text);
    }

    [Fact]
    public async Task HandleAsync_FreeText_CallsAiAssistantWithQuestion()
    {
        var context = new BotContext();
        context.Ai.AskHandler = command => AiAskResult.Answered(
            FakeAiAssistant.Answer($"Ответ на: {command.Question}"));

        var result = await context.Service.HandleAsync(
            Update("  Что с OOS?  "),
            CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("text", result.Command);
        Assert.Equal(context.User.Id, result.AllowedUserId);
        var command = Assert.Single(context.Ai.Commands);
        Assert.Equal("Что с OOS?", command.Question);
        Assert.Equal("telegram", command.Context);
        Assert.Equal(ChatId, command.NotifyChatId);
        Assert.Equal("Ответ на: Что с OOS?", Assert.Single(context.Messenger.Messages).Text);
    }

    [Fact]
    public async Task HandleAsync_AskLimitExceededAndInvalidQuestion_SendFriendlyMessages()
    {
        var context = new BotContext();
        context.Ai.AskHandler = _ => AiAskResult.LimitExceeded();

        await context.Service.HandleAsync(Update("/ask Какой GMV?"), CancellationToken.None);
        context.Ai.AskHandler = _ => AiAskResult.InvalidQuestion();
        await context.Service.HandleAsync(Update("/ask ?"), CancellationToken.None);

        Assert.Equal(2, context.Ai.Commands.Count);
        Assert.Equal(2, context.Messenger.Messages.Count);
        Assert.Equal(TelegramBotService.LimitExceededText, context.Messenger.Messages[0].Text);
        Assert.Equal(TelegramBotService.InvalidQuestionText, context.Messenger.Messages[1].Text);
    }

    [Fact]
    public async Task HandleAsync_Alerts_ShowsRulesAndRecentEvents()
    {
        var context = new BotContext();
        var active = AlertRule.Create(
            AlertRuleTypes.Oos,
            "OOS контроль",
            Marketplace.Wb,
            isEnabled: true,
            threshold: 2m,
            windowDays: 7,
            cooldownMinutes: 60,
            chatId: null,
            createdBy: context.User.Id,
            now: Now);
        var disabled = AlertRule.Create(
            AlertRuleTypes.DrrHigh,
            "Высокий ДРР",
            null,
            isEnabled: false,
            threshold: 25m,
            windowDays: 14,
            cooldownMinutes: 60,
            chatId: null,
            createdBy: context.User.Id,
            now: Now);
        var alertEvent = AlertEvent.Create(
            active.Id,
            AlertRuleTypes.Oos,
            Marketplace.Wb,
            "OOS: товары без остатка",
            new string('м', 200),
            3m,
            2m,
            "SKU-1",
            Now);
        alertEvent.MarkDelivered(Now);
        var failedEvent = AlertEvent.Create(
            active.Id,
            AlertRuleTypes.SyncFailure,
            null,
            "Ошибка синхронизации",
            "2 неуспешных запуска",
            2m,
            1m,
            null,
            Now.AddMinutes(1));
        context.Alerts.Rules.AddRange(active, disabled);
        context.Alerts.Events.AddRange(alertEvent, failedEvent);

        var result = await context.Service.HandleAsync(Update("/alerts"), CancellationToken.None);

        Assert.Equal(TelegramBotOutcome.Handled, result.Outcome);
        Assert.Equal("alerts", result.Command);
        Assert.Equal(5, context.Alerts.LastEventsLimit);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Contains("Алерты: активно 1 из 2.", message.Text);
        Assert.Contains("OOS контроль — OOS (нет в наличии), порог 2 (WB), окно 7 дн.", message.Text);
        Assert.DoesNotContain("Высокий ДРР —", message.Text);
        Assert.Contains("28.12.2026 01:30 — OOS: товары без остатка:", message.Text);
        Assert.Contains("Ошибка синхронизации: 2 неуспешных запуска (не доставлено)", message.Text);
        Assert.DoesNotContain(new string('м', 170), message.Text, StringComparison.Ordinal);
        Assert.Contains("…", message.Text, StringComparison.Ordinal);

        var empty = new BotContext();
        await empty.Service.HandleAsync(Update("/alerts"), CancellationToken.None);
        var emptyText = Assert.Single(empty.Messenger.Messages).Text;
        Assert.Contains("Правил пока нет", emptyText);
        Assert.Contains("Последние срабатывания:", emptyText);
        Assert.Contains("• пока нет", emptyText);
    }

    [Fact]
    public async Task HandleAsync_Sync_ShowsLatestRunAndFreshnessForBothMarketplaces()
    {
        var context = new BotContext();
        var account = new SyncAccount(Guid.NewGuid(), Marketplace.Wb, IsActive: true, HasCredentials: true);
        var run = SyncRun.Start(
            account.Id,
            SyncRunType.Full,
            SyncTrigger.Scheduled,
            Now.AddMinutes(-30));
        run.Complete(new SyncCounts(1, 1, 1, 1, 1, 1), Now.AddMinutes(-25));
        context.SyncStatus.Statuses[Marketplace.Wb] = new SyncStatus(
            account,
            ActiveRun: null,
            LatestRun: run,
            LastSuccessfulFull: run,
            LastSuccessfulOrdersStocks: null,
            RecentRuns: [run],
            Freshness: new DataFreshness(
                Now.AddHours(-1),
                Now.AddHours(-1),
                Now.AddHours(-1),
                Now.AddHours(-1),
                Now.AddHours(-1),
                FunnelSyncedAt: Now.AddMinutes(-45),
                ReviewsSyncedAt: Now.AddMinutes(-44),
                FinanceSyncedAt: Now.AddMinutes(-43),
                SuppliesSyncedAt: Now.AddMinutes(-42)));
        var ozonAccount = new SyncAccount(Guid.NewGuid(), Marketplace.Ozon, IsActive: true, HasCredentials: true);
        var activeRun = SyncRun.Start(
            ozonAccount.Id,
            SyncRunType.Full,
            SyncTrigger.Manual,
            Now.AddMinutes(-5));
        context.SyncStatus.Statuses[Marketplace.Ozon] = new SyncStatus(
            ozonAccount,
            ActiveRun: activeRun,
            LatestRun: activeRun,
            LastSuccessfulFull: null,
            LastSuccessfulOrdersStocks: null,
            RecentRuns: [activeRun],
            Freshness: new DataFreshness(null, null, null, null, null));

        var result = await context.Service.HandleAsync(Update("/sync"), CancellationToken.None);

        Assert.Equal("sync", result.Command);
        var text = Assert.Single(context.Messenger.Messages).Text;
        Assert.Contains("WB: последний запуск 28.12.2026 01:00 — успешно.", text);
        Assert.Contains("воронка 28.12 00:45", text);
        Assert.Contains("отзывы 28.12 00:46", text);
        Assert.Contains("финансы 28.12 00:47", text);
        Assert.Contains("поставки 28.12 00:48", text);
        Assert.Contains("Ozon: выполняется полная синхронизация с 28.12.2026 01:25.", text);
        Assert.DoesNotContain("Конкуренты", text);
    }

    [Fact]
    public async Task HandleAsync_Sync_SelectedRunShowsBlockTitlesAndWarnings()
    {
        var context = new BotContext();
        var account = new SyncAccount(Guid.NewGuid(), Marketplace.Wb, IsActive: true, HasCredentials: true);
        var run = SyncRun.StartSelected(
            account.Id,
            ["orders"],
            SyncTrigger.Manual,
            Now.AddMinutes(-10));
        run.AddIssue(new SyncIssue(
            "orders",
            "Заказы",
            "warning",
            "WB вернул 80 000 строк, данные могут быть неполными."));
        run.Complete(new SyncCounts(0, 0, 0, 80_000, 0), Now.AddMinutes(-9));
        context.SyncStatus.Statuses[Marketplace.Wb] = new SyncStatus(
            account,
            ActiveRun: null,
            LatestRun: run,
            LastSuccessfulFull: null,
            LastSuccessfulOrdersStocks: null,
            RecentRuns: [run],
            Freshness: new DataFreshness(null, null, null, null, null));

        await context.Service.HandleAsync(Update("/sync"), CancellationToken.None);

        var text = Assert.Single(context.Messenger.Messages).Text;
        Assert.Contains("выборочная синхронизация: «Заказы»", text);
        Assert.Contains("WB вернул 80 000 строк", text);
        Assert.Contains("Предупреждения:", text);
    }

    [Fact]
    public async Task HandleAsync_SettingsAndCosts_ShowAccountAndCostStatus()
    {
        var context = new BotContext();
        var wbAccount = new SyncAccount(Guid.NewGuid(), Marketplace.Wb, IsActive: true, HasCredentials: true);
        var run = SyncRun.Start(wbAccount.Id, SyncRunType.Full, SyncTrigger.Scheduled, Now.AddHours(-2));
        run.Complete(new SyncCounts(1, 1, 1, 1, 1, 1), Now.AddHours(-1));
        context.SyncStatus.Statuses[Marketplace.Wb] = new SyncStatus(
            wbAccount,
            ActiveRun: null,
            LatestRun: run,
            LastSuccessfulFull: run,
            LastSuccessfulOrdersStocks: null,
            RecentRuns: [run],
            Freshness: new DataFreshness(null, null, null, null, null));
        var ozonAccount = new SyncAccount(Guid.NewGuid(), Marketplace.Ozon, IsActive: false, HasCredentials: false);
        context.SyncStatus.Statuses[Marketplace.Ozon] = new SyncStatus(
            ozonAccount,
            ActiveRun: null,
            LatestRun: null,
            LastSuccessfulFull: null,
            LastSuccessfulOrdersStocks: null,
            RecentRuns: [],
            Freshness: new DataFreshness(null, null, null, null, null));

        await context.Service.HandleAsync(Update("/settings"), CancellationToken.None);
        var settings = context.Messenger.Messages[^1].Text;
        Assert.Contains("WB: ключи настроены, аккаунт активен", settings);
        Assert.Contains("последняя успешная полная синхронизация 28.12.2026 00:30.", settings);
        Assert.Contains("Ozon: ключи не настроены, аккаунт неактивен", settings);
        Assert.Contains("Mini App → Настройки", settings);

        await context.Service.HandleAsync(Update("/costs"), CancellationToken.None);
        var emptyCosts = context.Messenger.Messages[^1].Text;
        Assert.Contains("актуальных записей на 28.12.2026 нет", emptyCosts);
        Assert.Contains("Mini App → Себестоимость (/costs)", emptyCosts);

        context.Costs.Costs.Add(CostHistory.Create(
            "SKU-1",
            100m,
            10m,
            0m,
            MoscowToday,
            null,
            null,
            Now));
        await context.Service.HandleAsync(Update("/costs"), CancellationToken.None);
        var filledCosts = context.Messenger.Messages[^1].Text;
        Assert.Contains("1 SKU с актуальной себестоимостью на 28.12.2026", filledCosts);
        Assert.Contains("скачать шаблон", filledCosts);
    }

    private static TelegramIncomingUpdate Update(string? text)
        => new(1, ChatId, TelegramUserId, text);

    private sealed class BotContext
    {
        public static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");

        public BotContext(bool isActive = true, WorkspaceRole role = WorkspaceRole.Owner)
        {
            User = AllowedUser.Create("bot_user", TelegramUserId, Now, isActive);
            Allowlist.User = User;
            Workspaces.Memberships.Add(new WorkspaceMembershipInfo(
                WorkspaceId,
                "Моё пространство",
                role));
        }

        public AllowedUser User { get; }

        public FakeWorkspaceRepository Workspaces { get; } = new();

        public WorkspaceContext WorkspaceContext { get; } = new();

        public TelegramWorkspaceSelectionStore WorkspaceSelection { get; } = new();

        public FakeAllowlistRepository Allowlist { get; } = new();

        public FakeMetricsRepository Metrics { get; } = new();

        public FakeReportJobRepository Reports { get; } = new();

        public FakeReportJobEnqueuer Queue { get; } = new();

        public FakeAlertRepository Alerts { get; } = new();

        public FakeSyncStatusService SyncStatus { get; } = new();

        public FakeCostHistoryRepository Costs { get; } = new();

        public FakeTelegramMessenger Messenger { get; } = new();

        public FakeAiAssistant Ai { get; } = new();

        public TelegramBotService Service => new(
            Allowlist,
            Workspaces,
            WorkspaceContext,
            WorkspaceSelection,
            new SummaryMetricsService(Metrics),
            new ReportService(
                Reports,
                new FakeFileStorage(),
                Queue,
                new ReportOptions(),
                new FixedTimeProvider(Now)),
            Alerts,
            SyncStatus,
            new CostHistoryService(Costs, new FixedTimeProvider(Now)),
            Ai,
            Messenger,
            new FixedTimeProvider(Now));
    }
}
