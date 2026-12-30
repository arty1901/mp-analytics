using System.Globalization;
using System.Text;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Core.Bot;

public sealed class TelegramBotService(
    IAllowlistRepository allowlistRepository,
    IWorkspaceRepository workspaceRepository,
    IWorkspaceContext workspaceContext,
    TelegramWorkspaceSelectionStore workspaceSelection,
    SummaryMetricsService metricsService,
    ReportService reportService,
    IAlertRepository alertRepository,
    ISyncStatusService syncStatusService,
    CostHistoryService costHistoryService,
    IAiAssistant aiAssistant,
    ITelegramMessenger messenger,
    TimeProvider timeProvider)
{
    public const int DefaultSummaryDays = 7;
    public const int DefaultReportDays = 30;
    public const int MaxDays = 90;
    public const string EmptyTextHint =
        "Доступны команды: /start, /summary, /report, /ask, /alerts, /sync, /settings, /costs, /help.";
    public const string EmptyAskHint = "Напишите вопрос после команды /ask, например: /ask Почему упала выручка?";
    public const string LimitExceededText = "Дневной лимит вопросов ИИ исчерпан. Попробуйте завтра.";
    public const string InvalidQuestionText = "Не удалось обработать вопрос. Уточните формулировку и попробуйте снова.";

    private const string HelpText =
        "MP Analytics — аналитика WB и Ozon.\n"
        + "/summary [дней] — сводка P&L за период (по умолчанию 7 дней)\n"
        + "/report [дней] — XLSX-отчёт файлом в чат (по умолчанию 30 дней)\n"
        + "/report <id> — получить новую ссылку на готовый отчёт\n"
        + "/workspace — выбрать рабочее пространство\n"
        + "/ask <вопрос> — спросить ИИ-ассистента по данным (или просто напишите вопрос)\n"
        + "/alerts — последние срабатывания и активные правила алертов\n"
        + "/sync — статус и свежесть синхронизаций WB и Ozon\n"
        + "/settings — статус аккаунтов и подсказка по настройкам\n"
        + "/costs — сводка по себестоимости и где загрузить файл\n"
        + "/help — список команд";

    public async Task<BotCommandResult> HandleAsync(
        TelegramIncomingUpdate update,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        if (update.ChatId <= 0)
        {
            return new BotCommandResult(TelegramBotOutcome.Ignored, null);
        }

        var user = await allowlistRepository.FindByTelegramUserIdAsync(
            update.UserId,
            cancellationToken);
        if (user is null || !user.IsActive)
        {
            return new BotCommandResult(TelegramBotOutcome.Unauthorized, null);
        }

        var text = update.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            await messenger.SendMessageAsync(update.ChatId, EmptyTextHint, cancellationToken);
            return new BotCommandResult(TelegramBotOutcome.Handled, "text", user.Id);
        }

        string[]? parts = null;
        string? command = null;
        if (text.StartsWith('/'))
        {
            parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            command = parts[0][1..];
            var mentionIndex = command.IndexOf('@', StringComparison.Ordinal);
            if (mentionIndex >= 0)
            {
                command = command[..mentionIndex];
            }

            command = command.ToLowerInvariant();
        }

        var memberships = await workspaceRepository.ListMembershipsAsync(user.Id, cancellationToken);
        if (command == "workspace")
        {
            await HandleWorkspaceCommandAsync(update, parts!, memberships, cancellationToken);
            return new BotCommandResult(TelegramBotOutcome.Handled, "workspace", user.Id);
        }

        if (memberships.Count == 0)
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                "Вы пока не состоите ни в одном рабочем пространстве. Создайте его в Mini App.",
                cancellationToken);
            return new BotCommandResult(TelegramBotOutcome.Handled, command ?? "text", user.Id);
        }

        var membership = ResolveMembership(update.UserId, memberships);
        if (membership is null)
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                BuildWorkspaceChoiceMessage(memberships, currentWorkspaceId: null),
                cancellationToken);
            return new BotCommandResult(TelegramBotOutcome.Handled, "workspace", user.Id);
        }

        workspaceContext.EnterSystem(membership.WorkspaceId);
        if (!text.StartsWith('/'))
        {
            if (!WorkspaceRoles.CanContribute(membership.Role))
            {
                await messenger.SendMessageAsync(
                    update.ChatId,
                    "Недостаточно прав для вопроса ИИ. Нужна роль Editor или выше.",
                    cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "text", user.Id);
            }

            await HandleAskAsync(update, user, text, membership.WorkspaceId, cancellationToken);
            return new BotCommandResult(TelegramBotOutcome.Handled, "text", user.Id);
        }

        switch (command)
        {
            case "start":
            case "help":
                await messenger.SendMessageAsync(update.ChatId, HelpText, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, command!, user.Id);
            case "summary":
                await HandleSummaryAsync(update, parts!, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "summary", user.Id);
            case "report":
                await HandleReportAsync(
                    update,
                    user,
                    parts!,
                    membership.WorkspaceId,
                    membership.Role,
                    cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "report", user.Id);
            case "ask":
                if (!WorkspaceRoles.CanContribute(membership.Role))
                {
                    await messenger.SendMessageAsync(
                        update.ChatId,
                        "Недостаточно прав для вопроса ИИ. Нужна роль Editor или выше.",
                        cancellationToken);
                    return new BotCommandResult(TelegramBotOutcome.Handled, "ask", user.Id);
                }

                await HandleAskCommandAsync(
                    update,
                    user,
                    text,
                    membership.WorkspaceId,
                    cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "ask", user.Id);
            case "alerts":
                await HandleAlertsAsync(update, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "alerts", user.Id);
            case "sync":
                await HandleSyncAsync(update, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "sync", user.Id);
            case "settings":
                await HandleSettingsAsync(update, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "settings", user.Id);
            case "costs":
                await HandleCostsAsync(update, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "costs", user.Id);
            default:
                await messenger.SendMessageAsync(
                    update.ChatId,
                    $"Неизвестная команда. {HelpText}",
                    cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "unknown", user.Id);
        }
    }

    private WorkspaceMembershipInfo? ResolveMembership(
        long telegramUserId,
        IReadOnlyList<WorkspaceMembershipInfo> memberships)
    {
        if (memberships.Count == 1)
        {
            return memberships[0];
        }

        var selected = workspaceSelection.Get(telegramUserId);
        return selected is null
            ? null
            : memberships.FirstOrDefault(membership => membership.WorkspaceId == selected.Value);
    }

    private async Task HandleWorkspaceCommandAsync(
        TelegramIncomingUpdate update,
        string[] parts,
        IReadOnlyList<WorkspaceMembershipInfo> memberships,
        CancellationToken cancellationToken)
    {
        if (memberships.Count == 0)
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                "Вы пока не состоите ни в одном рабочем пространстве. Создайте его в Mini App.",
                cancellationToken);
            return;
        }

        if (parts.Length >= 2)
        {
            WorkspaceMembershipInfo? chosen = null;
            if (int.TryParse(
                    parts[1],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var index)
                && index >= 1
                && index <= memberships.Count)
            {
                chosen = memberships[index - 1];
            }
            else if (Guid.TryParse(parts[1], out var workspaceId))
            {
                chosen = memberships.FirstOrDefault(item => item.WorkspaceId == workspaceId);
            }
            else
            {
                chosen = memberships.FirstOrDefault(item =>
                    string.Equals(item.WorkspaceName, parts[1], StringComparison.OrdinalIgnoreCase));
            }

            if (chosen is null)
            {
                await messenger.SendMessageAsync(
                    update.ChatId,
                    $"Рабочее пространство не найдено. {BuildWorkspaceChoiceMessage(memberships, workspaceSelection.Get(update.UserId))}",
                    cancellationToken);
                return;
            }

            workspaceSelection.Set(update.UserId, chosen.WorkspaceId);
            await messenger.SendMessageAsync(
                update.ChatId,
                $"Выбрано рабочее пространство «{chosen.WorkspaceName}».",
                cancellationToken);
            return;
        }

        await messenger.SendMessageAsync(
            update.ChatId,
            BuildWorkspaceChoiceMessage(memberships, workspaceSelection.Get(update.UserId)),
            cancellationToken);
    }

    private static string BuildWorkspaceChoiceMessage(
        IReadOnlyList<WorkspaceMembershipInfo> memberships,
        Guid? currentWorkspaceId)
    {
        var builder = new StringBuilder("Выберите рабочее пространство:");
        for (var index = 0; index < memberships.Count; index++)
        {
            var membership = memberships[index];
            builder.AppendLine()
                .Append(index + 1)
                .Append(". ")
                .Append(membership.WorkspaceName)
                .Append(" (")
                .Append(WorkspaceRoles.ToDbString(membership.Role))
                .Append(')');
            if (membership.WorkspaceId == currentWorkspaceId)
            {
                builder.Append(" — выбрано");
            }
        }

        builder.AppendLine()
            .Append("Отправьте /workspace <номер>, чтобы выбрать пространство.");
        return builder.ToString();
    }

    private async Task HandleSummaryAsync(
        TelegramIncomingUpdate update,
        string[] parts,
        CancellationToken cancellationToken)
    {
        if (!TryParseDays(parts, DefaultSummaryDays, out var days))
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                $"Укажите количество дней от 1 до {MaxDays}, например: /summary 14",
                cancellationToken);
            return;
        }

        var (from, to) = ResolvePeriod(days);
        var summary = await metricsService.GetSummaryAsync(
            new MetricsQuery(from, to, Marketplace: null),
            cancellationToken);
        await messenger.SendMessageAsync(
            update.ChatId,
            SummaryTextFormatter.Format(summary),
            cancellationToken);
    }

    private async Task HandleReportAsync(
        TelegramIncomingUpdate update,
        AllowedUser user,
        string[] parts,
        Guid workspaceId,
        WorkspaceRole role,
        CancellationToken cancellationToken)
    {
        if (parts.Length == 2 && Guid.TryParse(parts[1], out var existingReportId))
        {
            var existing = await reportService.GetAsync(existingReportId, cancellationToken);
            if (existing is null)
            {
                await messenger.SendMessageAsync(update.ChatId, "Отчёт не найден.", cancellationToken);
                return;
            }

            var downloadUrl = reportService.GetDownloadUrl(existing);
            if (downloadUrl is null)
            {
                await messenger.SendMessageAsync(
                    update.ChatId,
                    "Отчёт ещё не готов или ссылка недоступна.",
                    cancellationToken);
                return;
            }

            await messenger.SendMessageAsync(
                update.ChatId,
                $"Свежая ссылка на отчёт (действует несколько минут):\n{downloadUrl}",
                cancellationToken);
            return;
        }

        if (!WorkspaceRoles.CanContribute(role))
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                "Недостаточно прав для создания отчёта. Нужна роль Editor или выше.",
                cancellationToken);
            return;
        }

        if (!TryParseDays(parts, DefaultReportDays, out var days))
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                $"Укажите количество дней от 1 до {MaxDays}, например: /report 14",
                cancellationToken);
            return;
        }

        var (from, to) = ResolvePeriod(days);
        var result = await reportService.CreateAsync(
            new ReportCreateRequest(
                ReportJob.SummaryType,
                Marketplace: null,
                from,
                to,
                user.Id,
                NotifyChatId: update.ChatId,
                AuditSource: "telegram_bot",
                WorkspaceId: workspaceId),
            cancellationToken);
        if (result.Status == ReportCreateStatus.QueueUnavailable)
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                "Очередь отчётов переполнена. Попробуйте позже.",
                cancellationToken);
            return;
        }

        if (result.Status != ReportCreateStatus.Created)
        {
            await messenger.SendMessageAsync(
                update.ChatId,
                "Не удалось создать отчёт. Укажите период от 1 до 90 дней.",
                cancellationToken);
            return;
        }

        await messenger.SendMessageAsync(
            update.ChatId,
            $"Формирую XLSX-отчёт за {FormatDate(from)} – {FormatDate(to)}. Файл придёт в этот чат.",
            cancellationToken);
    }

    private async Task HandleAlertsAsync(
        TelegramIncomingUpdate update,
        CancellationToken cancellationToken)
    {
        var rules = await alertRepository.ListRulesAsync(cancellationToken);
        var events = await alertRepository.ListEventsAsync(5, cancellationToken);
        var activeRules = rules
            .Where(rule => rule.IsEnabled)
            .OrderBy(rule => rule.CreatedAt)
            .ThenBy(rule => rule.Id)
            .ToList();
        var builder = new StringBuilder("Алерты: активно ")
            .Append(activeRules.Count)
            .Append(" из ")
            .Append(rules.Count)
            .Append('.');
        if (rules.Count == 0)
        {
            builder.AppendLine()
                .Append("Правил пока нет. Настройте алерты в Mini App → Настройки → Алерты.");
        }
        else if (activeRules.Count == 0)
        {
            builder.AppendLine()
                .Append("Все правила отключены. Включите или создайте правила в Mini App → Настройки → Алерты.");
        }
        else
        {
            builder.AppendLine();
            foreach (var rule in activeRules.Take(5))
            {
                builder.Append("• ")
                    .Append(rule.Name)
                    .Append(" — ")
                    .Append(AlertRuleTypes.Label(rule.Type))
                    .Append(", порог ")
                    .Append(FormatThreshold(rule.Threshold));
                if (rule.Marketplace is { } marketplace)
                {
                    builder.Append(" (").Append(MarketplaceLabel(marketplace)).Append(')');
                }

                builder.Append(", окно ")
                    .Append(rule.WindowDays)
                    .Append(" дн.")
                    .AppendLine();
            }

            if (activeRules.Count > 5)
            {
                builder.Append("… и ещё ")
                    .Append(activeRules.Count - 5)
                    .Append(" правил.")
                    .AppendLine();
            }
        }

        builder.Append("Последние срабатывания:");
        if (events.Count == 0)
        {
            builder.AppendLine().Append("• пока нет");
        }
        else
        {
            foreach (var alertEvent in events)
            {
                builder.AppendLine()
                    .Append("• ")
                    .Append(FormatShortTimestamp(alertEvent.TriggeredAt))
                    .Append(" — ")
                    .Append(alertEvent.Title)
                    .Append(": ")
                    .Append(TruncateForBot(alertEvent.Message, 160))
                    .Append(alertEvent.DeliveredAt is null ? " (не доставлено)" : string.Empty);
            }
        }

        await messenger.SendMessageAsync(update.ChatId, builder.ToString(), cancellationToken);
    }

    private async Task HandleSyncAsync(
        TelegramIncomingUpdate update,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder("Синхронизация:");
        foreach (var marketplace in new[] { Marketplace.Wb, Marketplace.Ozon })
        {
            var status = await syncStatusService.GetAsync(marketplace, cancellationToken);
            builder.AppendLine();
            AppendSyncStatus(builder, marketplace, status);
        }

        await messenger.SendMessageAsync(update.ChatId, builder.ToString(), cancellationToken);
    }

    private async Task HandleSettingsAsync(
        TelegramIncomingUpdate update,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder("Настройки аккаунтов:");
        foreach (var marketplace in new[] { Marketplace.Wb, Marketplace.Ozon })
        {
            var status = await syncStatusService.GetAsync(marketplace, cancellationToken);
            builder.AppendLine();
            var label = MarketplaceLabel(marketplace);
            if (status.Account is not { } account)
            {
                builder.Append(label).Append(": не настроен.");
                continue;
            }

            builder.Append(label)
                .Append(": ключи ")
                .Append(account.HasCredentials ? "настроены" : "не настроены")
                .Append(", аккаунт ")
                .Append(account.IsActive ? "активен" : "неактивен")
                .Append(", последняя успешная полная синхронизация ")
                .Append(FormatShortTimestamp(
                    status.LastSuccessfulFull?.FinishedAt ?? status.LastSuccessfulFull?.StartedAt))
                .Append('.');
        }

        builder.AppendLine()
            .AppendLine()
            .Append("Управление токенами, алертами и себестоимостью — в Mini App → Настройки.");
        await messenger.SendMessageAsync(update.ChatId, builder.ToString(), cancellationToken);
    }

    private async Task HandleCostsAsync(
        TelegramIncomingUpdate update,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.Today(timeProvider.GetUtcNow());
        var costs = await costHistoryService.GetCurrentAsync(today, cancellationToken);
        var date = today.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        var text = costs.Count == 0
            ? $"Себестоимость: актуальных записей на {date} нет. "
                + "Загрузите XLSX/CSV-файл или скачайте шаблон в Mini App → Себестоимость (/costs)."
            : $"Себестоимость: {costs.Count} SKU с актуальной себестоимостью на {date}. "
                + "Загрузить XLSX/CSV, скачать шаблон или изменить вручную — Mini App → Себестоимость (/costs).";
        await messenger.SendMessageAsync(update.ChatId, text, cancellationToken);
    }

    private static void AppendSyncStatus(
        StringBuilder builder,
        Marketplace marketplace,
        SyncStatus status)
    {
        var label = MarketplaceLabel(marketplace);
        if (status.Account is null || !status.Account.HasCredentials)
        {
            builder.Append(label).Append(": не настроен.");
            return;
        }

        if (status.ActiveRun is { } active)
        {
            builder.Append(label)
                .Append(": выполняется ")
                .Append(SyncRunLabel(marketplace, active))
                .Append(" с ")
                .Append(FormatShortTimestamp(active.StartedAt));
        }
        else if (status.LatestRun is { } latest)
        {
            builder.Append(label)
                .Append(": последний запуск ")
                .Append(FormatShortTimestamp(latest.StartedAt))
                .Append(" — ")
                .Append(latest.Status switch
                {
                    SyncRunStatus.Running => "выполняется",
                    SyncRunStatus.Succeeded => "успешно",
                    SyncRunStatus.Failed => "ошибка",
                    _ => latest.Status.ToString(),
                });
            if (latest.Type == SyncRunType.Selected)
            {
                builder.Append(" (").Append(SyncRunLabel(marketplace, latest)).Append(')');
            }
        }
        else
        {
            builder.Append(label).Append(": запусков ещё не было");
        }

        var freshness = status.Freshness;
        builder.Append(". Свежесть: товары ")
            .Append(FormatShortFreshness(freshness.ProductsUpdatedAt))
            .Append(", заказы ")
            .Append(FormatShortFreshness(freshness.OrdersSyncedAt))
            .Append(", воронка ")
            .Append(FormatShortFreshness(freshness.FunnelSyncedAt))
            .Append(", отзывы ")
            .Append(FormatShortFreshness(freshness.ReviewsSyncedAt))
            .Append(", финансы ")
            .Append(FormatShortFreshness(freshness.FinanceSyncedAt))
            .Append(", поставки ")
            .Append(FormatShortFreshness(freshness.SuppliesSyncedAt))
            .Append('.');
        if (freshness.CompetitorPricesSyncedAt is { } competitorPricesAt)
        {
            builder.Append(" Конкуренты ")
                .Append(FormatShortFreshness(competitorPricesAt))
                .Append('.');
        }

        var runWithIssues = status.ActiveRun ?? status.LatestRun;
        if (runWithIssues is { Issues.Count: > 0 })
        {
            builder.Append(" Предупреждения: ")
                .Append(TruncateForBot(
                    string.Join("; ", runWithIssues.Issues.Select(issue => issue.Message)),
                    300))
                .Append('.');
        }
    }

    private static string SyncRunLabel(Marketplace marketplace, SyncRun run)
        => run.Type switch
        {
            SyncRunType.Full => "полная синхронизация",
            SyncRunType.OrdersStocks => "синхронизация заказов и остатков",
            SyncRunType.Selected => "выборочная синхронизация: " + string.Join(
                ", ",
                run.Blocks.Select(key => SyncBlockCatalog.TryGet(marketplace, key, out var block)
                    ? $"«{block.Title}»"
                    : key)),
            _ => "синхронизация",
        };

    private static string MarketplaceLabel(Marketplace marketplace)
        => marketplace == Marketplace.Wb ? "WB" : "Ozon";

    private static string FormatThreshold(decimal value)
        => value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

    private static string FormatShortTimestamp(DateTimeOffset? value)
        => value is { } timestamp
            ? timestamp.ToOffset(MoscowTime.Offset).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)
            : "—";

    private static string FormatShortFreshness(DateTimeOffset? value)
        => value is { } timestamp
            ? timestamp.ToOffset(MoscowTime.Offset).ToString("dd.MM HH:mm", CultureInfo.InvariantCulture)
            : "—";

    private static string TruncateForBot(string value, int maxLength)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength
            ? trimmed
            : string.Concat(trimmed.AsSpan(0, maxLength - 1).TrimEnd(), "…");
    }

    private async Task HandleAskCommandAsync(
        TelegramIncomingUpdate update,
        AllowedUser user,
        string text,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var question = ExtractCommandArgument(text);
        if (string.IsNullOrEmpty(question))
        {
            await messenger.SendMessageAsync(update.ChatId, EmptyAskHint, cancellationToken);
            return;
        }

        await HandleAskAsync(update, user, question, workspaceId, cancellationToken);
    }

    private async Task HandleAskAsync(
        TelegramIncomingUpdate update,
        AllowedUser user,
        string question,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(DefaultSummaryDays);
        var result = await aiAssistant.AskAsync(
            new AiAskCommand(
                workspaceId,
                user.Id,
                question,
                Context: "telegram",
                from,
                to,
                Marketplace: null,
                NotifyChatId: update.ChatId),
            cancellationToken);
        switch (result.Status)
        {
            case AiAskStatus.Answered:
                await messenger.SendMessageAsync(
                    update.ChatId,
                    AiTextFormatter.Format(result.Answer!),
                    cancellationToken);
                break;
            case AiAskStatus.LimitExceeded:
                await messenger.SendMessageAsync(update.ChatId, LimitExceededText, cancellationToken);
                break;
            default:
                await messenger.SendMessageAsync(update.ChatId, InvalidQuestionText, cancellationToken);
                break;
        }
    }

    private (DateOnly From, DateOnly To) ResolvePeriod(int days)
    {
        var to = MoscowTime.Today(timeProvider.GetUtcNow());
        return (to.AddDays(-(days - 1)), to);
    }

    private static string? ExtractCommandArgument(string text)
    {
        var index = 0;
        while (index < text.Length && !char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        if (index >= text.Length)
        {
            return null;
        }

        var argument = text[index..].Trim();
        return argument.Length == 0 ? null : argument;
    }

    private static bool TryParseDays(string[] parts, int defaultDays, out int days)
    {
        days = defaultDays;
        if (parts.Length <= 1)
        {
            return true;
        }

        if (parts.Length > 2)
        {
            return false;
        }

        return int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out days)
            && days is >= 1 and <= MaxDays;
    }

    private static string FormatDate(DateOnly date)
        => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
