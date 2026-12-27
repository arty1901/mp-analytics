using System.Net;
using System.Text.Json;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.IntegrationTests.Bot;

[Collection(ApiTestGroup.Name)]
public sealed class TelegramAiBotTests(ApiFactory factory)
{
    [Fact]
    public async Task Webhook_AskCommand_RepliesWithAiAnswerAndDeterministicTable()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/ask Какой GMV по WB?"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await WaitForSendMessageTextAsync("sendMessage for /ask.");
        Assert.Contains("Сводка за", text, StringComparison.Ordinal);
        Assert.Contains("Показатель | Текущий период | Прошлый период", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Webhook_FreeText_IsAnsweredByAiAssistant()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "Какой GMV по WB?"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await WaitForSendMessageTextAsync("sendMessage for free text.");
        Assert.Contains("Сводка за", text, StringComparison.Ordinal);
        Assert.Contains("Показатель | Текущий период | Прошлый период", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Webhook_AskWithoutQuestion_RepliesWithHint()
    {
        BotTestApi.ResetTelegramApi(factory.TelegramApi);
        var userId = BotTestApi.NextUserId();
        var chatId = BotTestApi.NextChatId();
        await BotTestApi.AddAllowedUserAsync(factory, userId);
        BotTestApi.MapSuccess(factory.TelegramApi, chatId);
        using var client = factory.CreateClient();

        using var response = await BotTestApi.PostUpdateAsync(
            client,
            BotTestApi.MessageUpdate(chatId, userId, "/ask"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await WaitForSendMessageTextAsync("sendMessage for empty /ask.");
        Assert.Equal(TelegramBotService.EmptyAskHint, text);
    }

    private async Task<string> WaitForSendMessageTextAsync(string failureMessage)
    {
        await BotTestApi.WaitUntilAsync(
            () => factory.TelegramApi.LogEntries.Any(entry =>
                entry.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage")),
            "Bot API did not receive " + failureMessage);
        var entry = factory.TelegramApi.LogEntries.First(candidate =>
            candidate.RequestMessage?.Path == BotTestApi.MethodPath("sendMessage"));
        using var body = JsonDocument.Parse(entry.RequestMessage?.Body ?? string.Empty);
        var text = body.RootElement.GetProperty("text").GetString();
        Assert.NotNull(text);
        return text!;
    }
}
