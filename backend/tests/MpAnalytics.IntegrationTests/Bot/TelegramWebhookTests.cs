using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Api.Bot;
using MpAnalytics.Core.Reports;

namespace MpAnalytics.IntegrationTests.Bot;

[Collection(ApiTestGroup.Name)]
public sealed class TelegramWebhookTests(ApiFactory factory)
{
    [Fact]
    public async Task Webhook_MissingOrInvalidSecret_Returns401WithoutBotApiCalls()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        using var client = factory.CreateClient();

        using var missing = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/start"),
            secret: null);
        using var wrong = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/start"),
            secret: "wrong-webhook-secret");

        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Неверный секрет вебхука", await ReadTitleAsync(missing));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal("application/problem+json", wrong.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Неверный секрет вебхука", await ReadTitleAsync(wrong));
        Assert.Empty(factory.TelegramApi.LogEntries);
    }

    [Fact]
    public async Task Webhook_InvalidJson_Returns400()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        using var client = factory.CreateClient();

        using var invalid = await PostRawAsync(client, "{invalid");
        using var notObject = await PostRawAsync(client, "[]");

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Некорректный JSON", await ReadTitleAsync(invalid));
        Assert.Equal(HttpStatusCode.BadRequest, notObject.StatusCode);
        Assert.Equal("Некорректный JSON", await ReadTitleAsync(notObject));
        Assert.Empty(factory.TelegramApi.LogEntries);
    }

    [Fact]
    public async Task Webhook_UpdateWithoutMessage_Returns200AndIsIgnored()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();
        var payload = new
        {
            update_id = BotTestApi.NextUpdateId(),
            callback_query = new
            {
                id = "callback-1",
                from = new { id = BotTestApi.NextUserId() },
                data = "noop",
            },
        };

        using var response = await BotTestApi.PostUpdateAsync(client, payload);
        using var sentinel = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/start"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sentinel.StatusCode);
        await WaitForSendMessageToAsync(chatId, "Sentinel /start was not processed.");
        Assert.Single(factory.TelegramApi.LogEntries);
    }

    [Fact]
    public async Task Webhook_StartCommand_SendsHelpMessage()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/start"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await BotTestApi.WaitUntilAsync(
            () => factory.TelegramApi.LogEntries.Any(entry =>
                entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage")),
            "Bot API did not receive sendMessage for /start.");
        using var body = ParseJsonBody(GetSingleBotRequest("sendMessage"));
        var text = body.RootElement.GetProperty("text").GetString();
        Assert.NotNull(text);
        Assert.Contains("/summary [дней]", text);
        Assert.Contains("/report [дней]", text);
        Assert.Contains("/ask", text);
        Assert.Equal(chatId, body.RootElement.GetProperty("chat_id").GetInt64());
    }

    [Fact]
    public async Task Webhook_SummaryCommand_SendsSummaryText()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/summary"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await BotTestApi.WaitUntilAsync(
            () => factory.TelegramApi.LogEntries.Any(entry =>
                entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage")),
            "Bot API did not receive sendMessage for /summary.");
        using var body = ParseJsonBody(GetSingleBotRequest("sendMessage"));
        var text = body.RootElement.GetProperty("text").GetString();
        Assert.NotNull(text);
        Assert.StartsWith("Сводка за ", text);
        Assert.Contains("GMV заказанный: ", text);
        Assert.Contains("Валовая прибыль: ", text);
        Assert.Contains("дашборде «Финансы»", text);
        Assert.Equal(chatId, body.RootElement.GetProperty("chat_id").GetInt64());
    }

    [Fact]
    public async Task Webhook_ReportCommand_GeneratesAndDeliversXlsx()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        var user = await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/report 7"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var job = await BotTestApi.WaitForReportAsync(
            factory,
            chatId,
            candidate => candidate.Status == ReportStatus.Failed
                || (candidate.Status == ReportStatus.Succeeded
                    && (candidate.DeliveredAt is not null || candidate.DeliveryError is not null)),
            "Report was not processed in time.");

        Assert.Equal(ReportStatus.Succeeded, job.Status);
        Assert.Equal(ReportJob.SummaryType, job.Type);
        Assert.Equal(user.Id, job.RequestedBy);
        Assert.Equal(chatId, job.NotifyChatId);
        Assert.Equal(6, job.PeriodTo.DayNumber - job.PeriodFrom.DayNumber);
        Assert.StartsWith($"workspaces/{job.WorkspaceId:D}/reports/", job.ObjectKey, StringComparison.Ordinal);
        Assert.NotNull(job.DeliveredAt);
        Assert.Null(job.DeliveryError);

        await BotTestApi.WaitUntilAsync(
            () => factory.TelegramApi.LogEntries.Any(entry =>
                entry.RequestMessage?.Path == BotTestApi.MethodPath("sendDocument")),
            "Bot API did not receive sendDocument.");
        var documentBody = GetSingleBotRequest("sendDocument");
        Assert.Contains("report-summary-", documentBody, StringComparison.Ordinal);
        Assert.Contains(".xlsx", documentBody, StringComparison.Ordinal);

        var sendMessageEntry = factory.TelegramApi.LogEntries.FirstOrDefault(entry =>
            entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage"));
        Assert.NotNull(sendMessageEntry);
        using var ackBody = ParseJsonBody(sendMessageEntry.RequestMessage?.Body ?? string.Empty);
        var ackText = ackBody.RootElement.GetProperty("text").GetString();
        Assert.NotNull(ackText);
        Assert.Contains("Формирую XLSX-отчёт", ackText);
    }

    [Fact]
    public async Task Webhook_UnknownSender_DoesNotCallBotApi()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var unknownUserId = BotTestApi.NextUserId();
        var unknownChatId = BotTestApi.NextChatId();
        var allowedUserId = BotTestApi.NextUserId();
        var allowedChatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, allowedUserId);
        BotTestApi.MapSuccess(factory.TelegramApi, allowedChatId);
        using var client = factory.CreateClient();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(unknownChatId, unknownUserId, "/start"));
        using var sentinel = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(allowedChatId, allowedUserId, "/start"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sentinel.StatusCode);
        await WaitForSendMessageToAsync(allowedChatId, "Sentinel /start was not processed.");
        var entries = factory.TelegramApi.LogEntries
            .Where(entry => entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage"))
            .ToList();
        var entry = Assert.Single(entries);
        Assert.Equal(allowedChatId, ReadChatId(entry.RequestMessage?.Body));
    }

    [Fact]
    public async Task Webhook_GroupChatMessage_IsIgnoredWithoutBotApiCalls()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var privateChatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, privateChatId);
        using var client = factory.CreateClient();
        var groupUpdate = new
        {
            update_id = BotTestApi.NextUpdateId(),
            message = new
            {
                message_id = 1,
                date = 1_700_000_000,
                chat = new { id = -1_001_234_567_890L, type = "group" },
                from = new { id = userId, is_bot = false, first_name = "Test" },
                text = "/summary",
            },
        };

        using var groupResponse = await BotTestApi.PostUpdateAsync(client, groupUpdate);
        using var startResponse = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(privateChatId, userId, "/start"));

        Assert.Equal(HttpStatusCode.OK, groupResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        await BotTestApi.WaitUntilAsync(
            () => factory.TelegramApi.LogEntries.Any(entry =>
                entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage")),
            "Bot API did not receive sendMessage for /start.");
        var sendMessageEntries = factory.TelegramApi.LogEntries
            .Where(entry => entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage"))
            .ToList();
        var entry = Assert.Single(sendMessageEntries);
        Assert.Contains("sendMessage", entry.RequestMessage?.Path);
        using var body = ParseJsonBody(GetSingleBotRequest("sendMessage"));
        Assert.Equal(privateChatId, body.RootElement.GetProperty("chat_id").GetInt64());
    }

    [Fact]
    public async Task Webhook_DuplicateUpdateId_IsProcessedOnce()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        var sentinelChatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();
        var payload = BotTestApi.MessageUpdate(
            chatId,
            userId,
            "/start",
            updateId: BotTestApi.NextUpdateId());

        using var first = await BotTestApi.PostUpdateAsync(client, payload);
        using var second = await BotTestApi.PostUpdateAsync(client, payload);
        using var sentinel = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(sentinelChatId, userId, "/start"));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sentinel.StatusCode);
        await WaitForSendMessageToAsync(sentinelChatId, "Sentinel /start was not processed.");
        var sendMessageChatIds = factory.TelegramApi.LogEntries
            .Where(entry => entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage"))
            .Select(entry => ReadChatId(entry.RequestMessage?.Body))
            .ToList();
        Assert.Equal(2, sendMessageChatIds.Count);
        Assert.Equal(1, sendMessageChatIds.Count(id => id == chatId));
        Assert.Equal(1, sendMessageChatIds.Count(id => id == sentinelChatId));
    }

    [Fact]
    public async Task Webhook_WhenQueueUnavailable_Returns503()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        using var rejectingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var dispatcher = new TelegramUpdateDispatcher(capacity: 1);
                dispatcher.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                services.RemoveAll<TelegramUpdateDispatcher>();
                services.AddSingleton(dispatcher);
            }));
        using var client = rejectingFactory.CreateClient();
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/start"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Очередь обновлений недоступна", await ReadTitleAsync(response));
        Assert.Empty(factory.TelegramApi.LogEntries);
    }

    private static async Task<HttpResponseMessage> PostRawAsync(HttpClient client, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/telegram/webhook")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(BotTestApi.SecretHeaderName, TestConfiguration.WebhookSecret);
        return await client.SendAsync(request);
    }

    private Task WaitForSendMessageToAsync(long chatId, string failureMessage)
        => BotTestApi.WaitUntilAsync(
            () => factory.TelegramApi.LogEntries.Any(entry =>
                entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage")
                && ReadChatId(entry.RequestMessage.Body) == chatId),
            failureMessage);

    private static long ReadChatId(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return 0;
        }

        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("chat_id", out var chatId)
            && chatId.TryGetInt64(out var value)
                ? value
                : 0;
    }

    private string GetSingleBotRequest(string method)
    {
        var path = BotTestApi.MethodPath(method);
        var request = factory.TelegramApi.LogEntries
            .Where(entry => entry.RequestMessage?.Path == path)
            .Select(entry => entry.RequestMessage)
            .Single();
        var body = request?.Body;
        if (string.IsNullOrEmpty(body) && request?.BodyAsBytes is { Length: > 0 } bytes)
        {
            body = Encoding.UTF8.GetString(bytes);
        }

        return body ?? string.Empty;
    }

    private static JsonDocument ParseJsonBody(string body)
        => JsonDocument.Parse(body);

    private static async Task<string?> ReadTitleAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("title").GetString();
    }
}
