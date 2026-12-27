using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace MpAnalytics.IntegrationTests.Bot;

[Collection(ApiTestGroup.Name)]
public sealed class TelegramLoggingTests(ApiFactory factory)
{
    [Fact]
    public async Task WebhookCommands_LogsDoNotContainSecretsMessageTextOrTelegramIds()
    {
        const string rejectedSecret = "rejected-webhook-secret-value";
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        var capture = new CapturingLoggerProvider();
        using var loggingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureLogging(logging => logging.AddProvider(capture)));
        using var client = loggingFactory.CreateClient();
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);

        using (var rejected = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/start"),
            secret: rejectedSecret))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }

        using (var startResponse = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/start")))
        {
            Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        }

        using (var summaryResponse = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/summary")))
        {
            Assert.Equal(HttpStatusCode.OK, summaryResponse.StatusCode);
        }

        await BotTestApi.WaitUntilAsync(
            () => capture.Messages.Any(message =>
                    message.Contains("Bot command handled: command=start", StringComparison.Ordinal))
                && capture.Messages.Any(message =>
                    message.Contains("Bot command handled: command=summary", StringComparison.Ordinal)),
            "Bot commands were not handled in time.");

        var messages = capture.Messages.ToArray();
        Assert.Contains(messages, message =>
            message.Contains("Telegram webhook update queued", StringComparison.Ordinal));
        Assert.Contains(messages, message =>
            message.Contains("Telegram webhook request rejected: invalid secret", StringComparison.Ordinal));
        Assert.DoesNotContain(messages, message => ContainsSecret(message, userId, chatId));
        Assert.DoesNotContain(messages, message => message.Contains(rejectedSecret, StringComparison.Ordinal));
        Assert.DoesNotContain(messages, message =>
            message.Contains("/start", StringComparison.Ordinal)
            || message.Contains("/summary", StringComparison.Ordinal)
            || message.Contains("Сводка за", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BotApiServerError_IsLoggedSafelyAfterRetries()
    {
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        var capture = new CapturingLoggerProvider();
        using var loggingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureLogging(logging => logging.AddProvider(capture)));
        using var client = loggingFactory.CreateClient();
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        BotTestApi.MapFailure(factory.TelegramApi, "sendMessage", 500);

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/summary"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await BotTestApi.WaitUntilAsync(
            () => capture.Messages.Any(message =>
                message.Contains("Bot update processing failed", StringComparison.Ordinal)),
            "Bot failure was not logged in time.");
        var messages = capture.Messages.ToArray();
        Assert.Contains(messages, message =>
            message.Contains("command=summary", StringComparison.Ordinal)
            && message.Contains("error=Telegram API request failed.", StringComparison.Ordinal)
            && message.Contains("exception=TelegramApiException", StringComparison.Ordinal));
        Assert.DoesNotContain(messages, message => ContainsSecret(message, userId, chatId));
        Assert.Equal(
            3,
            factory.TelegramApi.LogEntries.Count(entry =>
                entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage")));
    }

    private static bool ContainsSecret(string message, long userId, long chatId)
        => message.Contains(TestConfiguration.BotToken, StringComparison.Ordinal)
            || message.Contains(TestConfiguration.WebhookSecret, StringComparison.Ordinal)
            || message.Contains(userId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || message.Contains(chatId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || message.Contains("api.telegram.org", StringComparison.OrdinalIgnoreCase);

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
                => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
                => messages.Enqueue(formatter(state, exception));
        }
    }
}
