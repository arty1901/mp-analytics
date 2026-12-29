using System.Globalization;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.Core.Bot;

public enum ReportDeliveryOutcome
{
    Skipped,
    DeliveredFile,
    DeliveredLink,
    Failed,
}

public sealed class ReportDeliveryService(
    IReportJobRepository repository,
    IFileStorage storage,
    ITelegramMessenger messenger,
    ReportOptions options,
    TimeProvider timeProvider)
{
    public const string DeliveryFailureMessage = "Не удалось доставить отчёт в чат.";

    public async Task<ReportDeliveryOutcome> DeliverAsync(
        ReportJob job,
        byte[] content,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(content);

        if (job.Status != ReportStatus.Succeeded
            || job.NotifyChatId is not { } chatId
            || job.DeliveredAt is not null)
        {
            return ReportDeliveryOutcome.Skipped;
        }

        var now = timeProvider.GetUtcNow();
        var caption = $"Отчёт за {FormatDate(job.PeriodFrom)} – {FormatDate(job.PeriodTo)}";
        if (content.LongLength <= options.BotMaxFileBytes)
        {
            try
            {
                await messenger.SendDocumentAsync(
                    chatId,
                    job.FileName ?? $"report-{job.Id}.xlsx",
                    content,
                    caption,
                    cancellationToken);
                job.RecordDelivery(now);
                await repository.SaveChangesAsync(cancellationToken);
                return ReportDeliveryOutcome.DeliveredFile;
            }
            catch (TelegramApiException)
            {
                // Fall back to a presigned link below.
            }
        }

        try
        {
            var objectKey = job.ObjectKey
                ?? throw new StorageException("Report file is missing.");
            var url = storage.GetPresignedDownloadUrl(
                objectKey,
                TimeSpan.FromMinutes(options.DownloadUrlTtlMinutes));
            await messenger.SendMessageAsync(
                chatId,
                $"{caption}: {url}\nСсылка действует {options.DownloadUrlTtlMinutes} мин. "
                + $"Чтобы получить новую, отправьте /report {job.Id}.",
                cancellationToken);
            job.RecordDelivery(now);
            await repository.SaveChangesAsync(cancellationToken);
            return ReportDeliveryOutcome.DeliveredLink;
        }
        catch (Exception exception) when (exception is TelegramApiException or StorageException)
        {
            job.RecordDeliveryError(DeliveryFailureMessage);
            await repository.SaveChangesAsync(CancellationToken.None);
            return ReportDeliveryOutcome.Failed;
        }
    }

    private static string FormatDate(DateOnly date)
        => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
