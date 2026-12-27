using Microsoft.Extensions.Options;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;

namespace MpAnalytics.Infrastructure.Telegram;

public sealed class TelegramBotMessenger : ITelegramMessenger
{
    public const int MaxAttempts = 3;
    public const string SafeErrorMessage = "Telegram API request failed.";

    private readonly TelegramBotClient client;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;

    public TelegramBotMessenger(IOptions<TelegramOptions> options)
        : this(CreateClient(options.Value), delay: null)
    {
    }

    internal TelegramBotMessenger(
        TelegramBotClient client,
        Func<TimeSpan, CancellationToken, Task>? delay)
    {
        this.client = client;
        this.delay = delay ?? ((span, cancellationToken) => Task.Delay(span, cancellationToken));
    }

    public async Task SendMessageAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken)
    {
        foreach (var chunk in TelegramMessageSplitter.Split(text))
        {
            await SendWithRetryAsync(
                ct => client.SendMessage(chatId, chunk, cancellationToken: ct),
                cancellationToken);
        }
    }

    public Task SendDocumentAsync(
        long chatId,
        string fileName,
        byte[] content,
        string? caption,
        CancellationToken cancellationToken)
        => SendWithRetryAsync(
            async ct =>
            {
                using var stream = new MemoryStream(content, writable: false);
                await client.SendDocument(
                    chatId,
                    InputFile.FromStream(stream, fileName),
                    caption: caption,
                    cancellationToken: ct);
            },
            cancellationToken);

    private async Task SendWithRetryAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await operation(cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                if (attempt >= MaxAttempts || !IsRetryable(exception, out var retryAfter))
                {
                    throw new TelegramApiException(SafeErrorMessage, GetStatusCode(exception));
                }

                var wait = retryAfter ?? TimeSpan.FromMilliseconds(100 * attempt);
                await delay(wait, cancellationToken);
            }
        }
    }

    private static TelegramBotClient CreateClient(TelegramOptions options)
    {
        var baseUrl = string.IsNullOrWhiteSpace(options.ApiBaseUrl)
            ? null
            : options.ApiBaseUrl.Trim();
        return new TelegramBotClient(new TelegramBotClientOptions(options.BotToken, baseUrl));
    }

    private static bool IsRetryable(Exception exception, out TimeSpan? retryAfter)
    {
        retryAfter = null;
        switch (exception)
        {
            case ApiRequestException apiException:
                if (apiException.Parameters?.RetryAfter is { } retryAfterSeconds)
                {
                    retryAfter = TimeSpan.FromSeconds(Math.Min((double)retryAfterSeconds, 30d));
                }

                return apiException.ErrorCode == 429 || apiException.ErrorCode >= 500;
            case RequestException requestException:
                if (requestException.HttpStatusCode is { } requestStatus)
                {
                    var statusCode = (int)requestStatus;
                    return statusCode == 429 || statusCode >= 500;
                }

                return true;
            case HttpRequestException:
            case TaskCanceledException:
                return true;
            default:
                return false;
        }
    }

    private static int? GetStatusCode(Exception exception)
        => exception switch
        {
            ApiRequestException apiException => apiException.ErrorCode,
            RequestException { HttpStatusCode: { } requestStatus } => (int)requestStatus,
            HttpRequestException { StatusCode: { } httpStatus } => (int)httpStatus,
            _ => null,
        };
}
