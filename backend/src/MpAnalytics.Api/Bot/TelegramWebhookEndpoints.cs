using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MpAnalytics.Api.Startup;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.Api.Bot;

public static partial class TelegramWebhookEndpoints
{
    public const string SecretHeaderName = "X-Telegram-Bot-Api-Secret-Token";

    public static IEndpointRouteBuilder MapTelegramWebhook(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/telegram/webhook", HandleWebhookAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingPolicies.Webhook)
            .WithName("TelegramWebhook")
            .WithTags("Bot");

        return routes;
    }

    private static async Task<IResult> HandleWebhookAsync(
        HttpContext httpContext,
        TelegramUpdateDispatcher dispatcher,
        TelegramUpdateDeduplicator deduplicator,
        IOptions<TelegramOptions> telegramOptions,
        ILogger<TelegramWebhookLogCategory> logger,
        CancellationToken cancellationToken)
    {
        var secret = telegramOptions.Value.WebhookSecret;
        var provided = httpContext.Request.Headers[SecretHeaderName].ToString();
        if (string.IsNullOrEmpty(secret) || !SecretsEqual(secret, provided))
        {
            LogSecretRejected(logger);
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Неверный секрет вебхука");
        }

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(
                httpContext.Request.Body,
                cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректный JSON");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Некорректный JSON");
            }

            if (TryParseUpdate(root, out var update))
            {
                if (!deduplicator.TryBegin(update.UpdateId))
                {
                    LogDuplicateUpdate(logger);
                    return Results.Ok();
                }

                if (!dispatcher.TryEnqueue(update))
                {
                    deduplicator.Forget(update.UpdateId);
                    LogQueueUnavailable(logger);
                    return Results.Problem(
                        statusCode: StatusCodes.Status503ServiceUnavailable,
                        title: "Очередь обновлений недоступна");
                }

                LogUpdateQueued(logger);
            }
        }

        return Results.Ok();
    }

    private static bool TryParseUpdate(JsonElement root, out TelegramIncomingUpdate update)
    {
        update = null!;
        if (!root.TryGetProperty("update_id", out var updateIdElement)
            || !TryGetInt64(updateIdElement, out var updateId)
            || !root.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("chat", out var chat)
            || chat.ValueKind != JsonValueKind.Object
            || !chat.TryGetProperty("type", out var chatTypeElement)
            || chatTypeElement.ValueKind != JsonValueKind.String
            || !string.Equals(chatTypeElement.GetString(), "private", StringComparison.Ordinal)
            || !chat.TryGetProperty("id", out var chatIdElement)
            || !TryGetInt64(chatIdElement, out var chatId)
            || chatId <= 0
            || !message.TryGetProperty("from", out var from)
            || from.ValueKind != JsonValueKind.Object
            || !from.TryGetProperty("id", out var userIdElement)
            || !TryGetInt64(userIdElement, out var userId))
        {
            return false;
        }

        string? text = null;
        if (message.TryGetProperty("text", out var textElement)
            && textElement.ValueKind == JsonValueKind.String)
        {
            text = textElement.GetString();
        }

        update = new TelegramIncomingUpdate(updateId, chatId, userId, text);
        return true;
    }

    private static bool TryGetInt64(JsonElement element, out long value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value);
    }

    private static bool SecretsEqual(string expected, string provided)
    {
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        return CryptographicOperations.FixedTimeEquals(expectedHash, providedHash);
    }

    [LoggerMessage(EventId = 2110, Level = LogLevel.Information,
        Message = "Telegram webhook update queued")]
    private static partial void LogUpdateQueued(ILogger logger);

    [LoggerMessage(EventId = 2115, Level = LogLevel.Warning,
        Message = "Telegram webhook request rejected: invalid secret")]
    private static partial void LogSecretRejected(ILogger logger);

    [LoggerMessage(EventId = 2117, Level = LogLevel.Error,
        Message = "Telegram webhook update rejected: queue is unavailable")]
    private static partial void LogQueueUnavailable(ILogger logger);

    [LoggerMessage(EventId = 2118, Level = LogLevel.Information,
        Message = "Telegram webhook duplicate update ignored")]
    private static partial void LogDuplicateUpdate(ILogger logger);
}

internal sealed class TelegramWebhookLogCategory;
