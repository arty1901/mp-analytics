namespace MpAnalytics.Core.Bot;

public interface ITelegramMessenger
{
    Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken);

    Task SendDocumentAsync(
        long chatId,
        string fileName,
        byte[] content,
        string? caption,
        CancellationToken cancellationToken);
}
