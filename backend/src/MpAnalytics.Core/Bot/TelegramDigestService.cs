using System.Globalization;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.Core.Bot;

public sealed class TelegramDigestService(
    IAllowlistRepository allowlistRepository,
    SummaryMetricsService metricsService,
    ReportService reportService,
    ITelegramMessenger messenger,
    TimeProvider timeProvider)
{
    public async Task<int> SendDailyDigestAsync(CancellationToken cancellationToken)
    {
        var recipients = await allowlistRepository.ListActiveWithTelegramUserIdAsync(cancellationToken);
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
        var recipients = await allowlistRepository.ListActiveWithTelegramUserIdAsync(cancellationToken);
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
                        NotifyChatId: chatId),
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

        return created;
    }
}
