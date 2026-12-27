using System.Globalization;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Core.Bot;

public sealed class TelegramBotService(
    IAllowlistRepository allowlistRepository,
    SummaryMetricsService metricsService,
    ReportService reportService,
    IAiAssistant aiAssistant,
    ITelegramMessenger messenger,
    TimeProvider timeProvider)
{
    public const int DefaultSummaryDays = 7;
    public const int DefaultReportDays = 30;
    public const int MaxDays = 90;
    public const string EmptyTextHint = "Доступны команды: /start, /summary, /report, /ask, /help.";
    public const string EmptyAskHint = "Напишите вопрос после команды /ask, например: /ask Почему упала выручка?";
    public const string LimitExceededText = "Дневной лимит вопросов ИИ исчерпан. Попробуйте завтра.";
    public const string InvalidQuestionText = "Не удалось обработать вопрос. Уточните формулировку и попробуйте снова.";

    private const string HelpText =
        "MP Analytics — аналитика WB и Ozon.\n"
        + "/summary [дней] — сводка P&L за период (по умолчанию 7 дней)\n"
        + "/report [дней] — XLSX-отчёт файлом в чат (по умолчанию 30 дней)\n"
        + "/ask <вопрос> — спросить ИИ-ассистента по данным (или просто напишите вопрос)\n"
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

        if (!text.StartsWith('/'))
        {
            await HandleAskAsync(update, user, text, cancellationToken);
            return new BotCommandResult(TelegramBotOutcome.Handled, "text", user.Id);
        }

        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var command = parts[0][1..];
        var mentionIndex = command.IndexOf('@', StringComparison.Ordinal);
        if (mentionIndex >= 0)
        {
            command = command[..mentionIndex];
        }

        command = command.ToLowerInvariant();
        switch (command)
        {
            case "start":
            case "help":
                await messenger.SendMessageAsync(update.ChatId, HelpText, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, command, user.Id);
            case "summary":
                await HandleSummaryAsync(update, parts, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "summary", user.Id);
            case "report":
                await HandleReportAsync(update, user, parts, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "report", user.Id);
            case "ask":
                await HandleAskCommandAsync(update, user, text, cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "ask", user.Id);
            default:
                await messenger.SendMessageAsync(
                    update.ChatId,
                    $"Неизвестная команда. {HelpText}",
                    cancellationToken);
                return new BotCommandResult(TelegramBotOutcome.Handled, "unknown", user.Id);
        }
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
        CancellationToken cancellationToken)
    {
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
                NotifyChatId: update.ChatId),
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

    private async Task HandleAskCommandAsync(
        TelegramIncomingUpdate update,
        AllowedUser user,
        string text,
        CancellationToken cancellationToken)
    {
        var question = ExtractCommandArgument(text);
        if (string.IsNullOrEmpty(question))
        {
            await messenger.SendMessageAsync(update.ChatId, EmptyAskHint, cancellationToken);
            return;
        }

        await HandleAskAsync(update, user, question, cancellationToken);
    }

    private async Task HandleAskAsync(
        TelegramIncomingUpdate update,
        AllowedUser user,
        string question,
        CancellationToken cancellationToken)
    {
        var (from, to) = ResolvePeriod(DefaultSummaryDays);
        var result = await aiAssistant.AskAsync(
            new AiAskCommand(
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
