using System.Globalization;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Core.Bot;

public sealed class TelegramDigestService(
    IAllowlistRepository allowlistRepository,
    SummaryMetricsService metricsService,
    ReportService reportService,
    IWeeklyInsightsGenerator weeklyInsightsGenerator,
    ITelegramMessenger messenger,
    IWorkspaceContext workspaceContext,
    TimeProvider timeProvider)
{
    public async Task<int> SendDailyDigestAsync(CancellationToken cancellationToken)
    {
        var workspaceId = RequireWorkspaceId();
        var recipients = await allowlistRepository.ListActiveTelegramRecipientsAsync(
            workspaceId,
            cancellationToken);
        if (recipients.Count == 0)
        {
            return 0;
        }

        var yesterday = MoscowTime.Today(timeProvider.GetUtcNow()).AddDays(-1);
        var summary = await metricsService.GetSummaryAsync(
            new MetricsQuery(yesterday, yesterday, Marketplace: null),
            cancellationToken);
        var date = yesterday.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        var text = $"Дайджест за {date}\n\n{SummaryTextFormatter.Format(summary)}";
        var sent = 0;
        foreach (var user in recipients)
        {
            if (user.TelegramUserId is not { } chatId)
            {
                continue;
            }

            try
            {
                await messenger.SendMessageAsync(chatId, text, cancellationToken);
                sent++;
            }
            catch (TelegramApiException)
            {
                // One failed recipient must not stop the digest for others.
            }
        }

        return sent;
    }

    public async Task<int> ScheduleWeeklyReportsAsync(CancellationToken cancellationToken)
    {
        var workspaceId = RequireWorkspaceId();
        var recipients = await allowlistRepository.ListActiveTelegramRecipientsAsync(
            workspaceId,
            cancellationToken);
        if (recipients.Count == 0)
        {
            return 0;
        }

        var today = MoscowTime.Today(timeProvider.GetUtcNow());
        var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        var thisMonday = today.AddDays(-daysSinceMonday);
        var from = thisMonday.AddDays(-7);
        var to = thisMonday.AddDays(-1);
        var created = 0;
        foreach (var user in recipients)
        {
            if (user.TelegramUserId is not { } chatId)
            {
                continue;
            }

            try
            {
                var result = await reportService.CreateAsync(
                    new ReportCreateRequest(
                        ReportJob.SummaryType,
                        Marketplace: null,
                        from,
                        to,
                        user.Id,
                        NotifyChatId: chatId,
                        AuditSource: "digest",
                        WorkspaceId: workspaceId),
                    cancellationToken);
                if (result.Status == ReportCreateStatus.Created)
                {
                    created++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Skip a recipient whose report job could not be created.
            }
        }

        await SendWeeklyDigestAsync(workspaceId, recipients, from, to, cancellationToken);
        return created;
    }

    private async Task SendWeeklyDigestAsync(
        Guid workspaceId,
        IReadOnlyList<AllowedUser> recipients,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        string baseText;
        try
        {
            var summary = await metricsService.GetSummaryAsync(
                new MetricsQuery(from, to, Marketplace: null),
                cancellationToken);
            baseText = $"Недельный дайджест за {FormatDate(from)} – {FormatDate(to)}"
                + $"\n\n{SummaryTextFormatter.Format(summary)}";
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        string? insightText = null;
        try
        {
            var insight = await weeklyInsightsGenerator.GenerateWeeklyInsightsAsync(
                workspaceId,
                from,
                to,
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(insight.Text))
            {
                insightText = insight.Text.Trim();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The digest is still useful without the AI commentary.
        }

        var text = insightText is null
            ? baseText
            : $"{baseText}\n\nИИ-комментарий:\n{insightText}";
        foreach (var user in recipients)
        {
            if (user.TelegramUserId is not { } chatId)
            {
                continue;
            }

            try
            {
                await messenger.SendMessageAsync(chatId, text, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One failed recipient must not stop the digest for others.
            }
        }
    }

    private Guid RequireWorkspaceId()
    {
        if (!workspaceContext.IsScoped
            || workspaceContext.WorkspaceId is not { } workspaceId
            || workspaceId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "Workspace context is required for Telegram digest operations.");
        }

        return workspaceId;
    }

    private static string FormatDate(DateOnly date)
        => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
