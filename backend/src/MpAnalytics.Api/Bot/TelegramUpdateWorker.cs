using System.Globalization;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.Api.Bot;

public sealed partial class TelegramUpdateWorker(
    TelegramUpdateDispatcher dispatcher,
    IServiceScopeFactory scopeFactory,
    ILogger<TelegramUpdateWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var update in dispatcher.ReadAllAsync(stoppingToken))
            {
                await ProcessAsync(update, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            var dropped = 0;
            while (dispatcher.TryDequeue(out _))
            {
                dropped++;
            }

            if (dropped > 0)
            {
                LogDroppedOnShutdown(logger, dropped);
            }
        }
    }

    private async Task ProcessAsync(
        TelegramIncomingUpdate update,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var botService = scope.ServiceProvider.GetRequiredService<TelegramBotService>();
            var result = await botService.HandleAsync(update, cancellationToken);
            switch (result.Outcome)
            {
                case TelegramBotOutcome.Handled:
                    var allowedUserId = result.AllowedUserId?.ToString("N", CultureInfo.InvariantCulture)
                        ?? "none";
                    LogHandled(logger, result.Command ?? "unknown", allowedUserId);
                    break;
                case TelegramBotOutcome.Unauthorized:
                    LogUnauthorized(logger);
                    break;
                case TelegramBotOutcome.Ignored:
                    LogIgnored(logger);
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (TelegramApiException exception)
        {
            LogFailed(
                logger,
                TryGetCommandName(update.Text) ?? "unknown",
                exception.Message,
                exception.GetType().Name);
        }
        catch (Exception exception)
        {
            LogFailed(
                logger,
                TryGetCommandName(update.Text) ?? "unknown",
                "unexpected error",
                exception.GetType().Name);
        }
    }

    private static string? TryGetCommandName(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('/'))
        {
            return null;
        }

        var token = text.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0];
        var command = token[1..];
        var mentionIndex = command.IndexOf('@', StringComparison.Ordinal);
        if (mentionIndex >= 0)
        {
            command = command[..mentionIndex];
        }

        return command.ToLowerInvariant();
    }

    [LoggerMessage(EventId = 2111, Level = LogLevel.Information,
        Message = "Bot command handled: command={Command}, allowedUserId={AllowedUserId}")]
    private static partial void LogHandled(
        ILogger logger,
        string command,
        string allowedUserId);

    [LoggerMessage(EventId = 2112, Level = LogLevel.Warning,
        Message = "Bot command rejected: user is not in the allowlist")]
    private static partial void LogUnauthorized(ILogger logger);

    [LoggerMessage(EventId = 2113, Level = LogLevel.Debug,
        Message = "Bot update ignored")]
    private static partial void LogIgnored(ILogger logger);

    [LoggerMessage(EventId = 2114, Level = LogLevel.Error,
        Message = "Bot update processing failed: command={Command}, error={Error}, exception={ExceptionType}")]
    private static partial void LogFailed(
        ILogger logger,
        string command,
        string error,
        string exceptionType);

    [LoggerMessage(EventId = 2116, Level = LogLevel.Warning,
        Message = "Dropped {Count} unprocessed Telegram updates on shutdown")]
    private static partial void LogDroppedOnShutdown(ILogger logger, int count);
}
