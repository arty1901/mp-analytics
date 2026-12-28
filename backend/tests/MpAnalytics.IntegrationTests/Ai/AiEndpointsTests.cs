using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Wb;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace MpAnalytics.IntegrationTests.Ai;

[Collection(ApiTestGroup.Name)]
public sealed class AiEndpointsTests(ApiFactory factory)
{
    private const string DeepSeekApiKey = "test-deepseek-key";

    [Fact]
    public async Task Ask_WithoutToken_ReturnsUnauthorizedProblem()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = "Какой GMV?" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Ask_InvalidPayload_ReturnsValidationProblems()
    {
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory);

        await AssertBadRequestAsync(authorized.Client, new { }, "Вопрос не должен быть пустым");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = "   " },
            "Вопрос не должен быть пустым");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = new string('а', 1001) },
            "Слишком длинный вопрос");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = "Какой GMV?", context = new string('x', 65) },
            "Слишком длинный контекст");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = "Какой GMV?", from = "bad" },
            "Некорректная дата");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = "Какой GMV?", to = "2026-13-01" },
            "Некорректная дата");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = "Какой GMV?", from = "2026-12-02", to = "2026-12-01" },
            "Некорректный период");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = "Какой GMV?", from = "2025-01-01", to = "2026-01-02" },
            "Слишком большой период");
        await AssertBadRequestAsync(
            authorized.Client,
            new { question = "Какой GMV?", marketplace = "ym" },
            "Неизвестный маркетплейс");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.AiMessages.AnyAsync(message => message.UserId == authorized.UserId));
        Assert.False(await db.AiUsage.AnyAsync(usage => usage.UserId == authorized.UserId));
    }

    [Fact]
    public async Task Ask_MockMode_ReturnsDeterministicAnswerTableJournalAndUsage()
    {
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory);
        var question = $"Какой GMV? {Guid.NewGuid():N}";
        var expectedToday = AiTestApi.MoscowToday();

        using var response = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question, context = "summary", marketplace = "wb" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement.Clone();
        var answer = root.GetProperty("answer").GetString();
        Assert.False(string.IsNullOrWhiteSpace(answer));
        Assert.Equal("wb", root.GetProperty("marketplace").GetString());
        Assert.Equal(expectedToday.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), root.GetProperty("from").GetString());
        Assert.Equal(expectedToday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), root.GetProperty("to").GetString());
        Assert.False(root.GetProperty("cached").GetBoolean());
        Assert.False(root.GetProperty("fallback").GetBoolean());

        var table = root.GetProperty("table");
        Assert.StartsWith("Ключевые KPI за", table.GetProperty("title").GetString(), StringComparison.Ordinal);
        var columns = table.GetProperty("columns").EnumerateArray().ToList();
        Assert.Equal(3, columns.Count);
        Assert.Equal("metric", columns[0].GetProperty("key").GetString());
        Assert.Equal("text", columns[0].GetProperty("format").GetString());
        Assert.Equal(10, table.GetProperty("rows").GetArrayLength());
        Assert.Equal("GMV заказанный", table.GetProperty("rows")[0].GetProperty("metric").GetString());

        var tools = root.GetProperty("tools").EnumerateArray().Select(item => item.GetString()).ToList();
        Assert.Equal(["get_kpi"], tools);
        var usage = root.GetProperty("usage");
        var promptTokens = usage.GetProperty("promptTokens").GetInt32();
        var completionTokens = usage.GetProperty("completionTokens").GetInt32();
        var totalTokens = usage.GetProperty("totalTokens").GetInt32();
        Assert.True(promptTokens > 0);
        Assert.True(completionTokens > 0);
        Assert.Equal(promptTokens + completionTokens, totalTokens);
        Assert.Equal(1, usage.GetProperty("questionsToday").GetInt32());
        Assert.Equal(50, usage.GetProperty("dailyLimit").GetInt32());
        Assert.True(root.GetProperty("generatedAt").GetDateTimeOffset() <= DateTimeOffset.UtcNow.AddSeconds(5));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.AiMessages
            .AsNoTracking()
            .SingleAsync(row => row.UserId == authorized.UserId && row.Question == question);
        Assert.Equal("summary", message.Context);
        Assert.Equal("get_kpi", message.Tools);
        Assert.Equal("deepseek-flash", message.Model);
        Assert.Equal(promptTokens, message.PromptTokens);
        Assert.Equal(completionTokens, message.CompletionTokens);
        Assert.Equal(totalTokens, message.TotalTokens);
        Assert.False(message.Cached);
        Assert.False(message.Fallback);
        Assert.Equal(expectedToday.AddDays(-6), message.PeriodFrom);
        Assert.Equal(expectedToday, message.PeriodTo);
        Assert.Equal(Marketplace.Wb, message.Marketplace);
        Assert.True(message.DurationMs >= 0);
        var usageRow = await db.AiUsage
            .AsNoTracking()
            .SingleAsync(row => row.UserId == authorized.UserId && row.UsageDate == expectedToday);
        Assert.Equal(1, usageRow.QuestionCount);
        Assert.Equal(promptTokens, usageRow.PromptTokens);
        Assert.Equal(completionTokens, usageRow.CompletionTokens);
        Assert.Equal(totalTokens, usageRow.TotalTokens);
    }

    [Fact]
    public async Task Ask_DefaultPeriodAndMarketplace_UsesLastSevenMoscowDaysAndAllMarketplaces()
    {
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory);
        var expectedToday = AiTestApi.MoscowToday();

        using var response = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = "Покажи сводку за период" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("marketplace").ValueKind);
        Assert.Equal(expectedToday.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), root.GetProperty("from").GetString());
        Assert.Equal(expectedToday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), root.GetProperty("to").GetString());
        Assert.Equal(["get_kpi"], root.GetProperty("tools").EnumerateArray().Select(item => item.GetString()).ToList());
    }

    [Fact]
    public async Task Ask_RepeatedQuestion_ReturnsCachedZeroTokenAnswerAndConsumesQuestion()
    {
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory);
        var question = $"Какой GMV? cache {Guid.NewGuid():N}";
        var payload = new { question, context = "summary" };

        using var firstResponse = await authorized.Client.PostAsJsonAsync("/api/v1/ai/ask", payload);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        using var firstDocument = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        var first = firstDocument.RootElement.Clone();
        Assert.False(first.GetProperty("cached").GetBoolean());
        var firstAnswer = first.GetProperty("answer").GetString();
        var firstTable = first.GetProperty("table").GetRawText();
        var firstUsage = first.GetProperty("usage");
        var firstPrompt = firstUsage.GetProperty("promptTokens").GetInt32();
        var firstCompletion = firstUsage.GetProperty("completionTokens").GetInt32();
        var firstTotal = firstUsage.GetProperty("totalTokens").GetInt32();
        Assert.True(firstTotal > 0);

        using var secondResponse = await authorized.Client.PostAsJsonAsync("/api/v1/ai/ask", payload);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        using var secondDocument = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync());
        var second = secondDocument.RootElement.Clone();
        Assert.True(second.GetProperty("cached").GetBoolean());
        Assert.False(second.GetProperty("fallback").GetBoolean());
        Assert.Equal(firstAnswer, second.GetProperty("answer").GetString());
        Assert.Equal(firstTable, second.GetProperty("table").GetRawText());
        var secondUsage = second.GetProperty("usage");
        Assert.Equal(0, secondUsage.GetProperty("promptTokens").GetInt32());
        Assert.Equal(0, secondUsage.GetProperty("completionTokens").GetInt32());
        Assert.Equal(0, secondUsage.GetProperty("totalTokens").GetInt32());
        Assert.Equal(2, secondUsage.GetProperty("questionsToday").GetInt32());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var messages = await db.AiMessages
            .AsNoTracking()
            .Where(row => row.UserId == authorized.UserId && row.Question == question)
            .OrderBy(row => row.Id)
            .ToListAsync();
        Assert.Equal(2, messages.Count);
        Assert.False(messages[0].Cached);
        Assert.True(messages[1].Cached);
        Assert.Equal(0, messages[1].TotalTokens);
        Assert.Equal(0, messages[1].PromptTokens);
        Assert.Equal(0, messages[1].CompletionTokens);
        var usage = await db.AiUsage
            .AsNoTracking()
            .SingleAsync(row => row.UserId == authorized.UserId);
        Assert.Equal(2, usage.QuestionCount);
        Assert.Equal(firstPrompt, usage.PromptTokens);
        Assert.Equal(firstCompletion, usage.CompletionTokens);
        Assert.Equal(firstTotal, usage.TotalTokens);
    }

    [Fact]
    public async Task Ask_DailyLimitExceeded_Returns429ProblemDetails()
    {
        using var limitedHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Ai:DailyQuestionLimit"] = "2",
                    ["Ai:Mode"] = "Mock",
                })));
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory, limitedHost);

        using var first = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = $"Какой GMV? first {Guid.NewGuid():N}" });
        using var second = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = $"Какой GMV? second {Guid.NewGuid():N}" });
        using var third = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = $"Какой GMV? third {Guid.NewGuid():N}" });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal("application/problem+json", third.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await third.Content.ReadAsStringAsync());
        Assert.Equal(
            "Дневной лимит вопросов ИИ исчерпан",
            problem.RootElement.GetProperty("title").GetString());
        Assert.Contains(
            "2",
            problem.RootElement.GetProperty("detail").GetString(),
            StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(2, await db.AiMessages.CountAsync(row => row.UserId == authorized.UserId));
        var usage = await db.AiUsage.AsNoTracking().SingleAsync(row => row.UserId == authorized.UserId);
        Assert.Equal(2, usage.QuestionCount);
    }

    [Fact]
    public async Task Ask_WhenAiDisabled_ReturnsFallbackWithoutConsumingLimit()
    {
        using var disabledHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Ai:Enabled"] = "false",
                    ["Ai:Mode"] = "Mock",
                })));
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory, disabledHost);

        using var response = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = "Какой GMV?" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.True(root.GetProperty("fallback").GetBoolean());
        Assert.False(root.GetProperty("cached").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("answer").GetString()));
        Assert.Equal(10, root.GetProperty("table").GetProperty("rows").GetArrayLength());
        Assert.Equal(["get_kpi"], root.GetProperty("tools").EnumerateArray().Select(item => item.GetString()).ToList());
        var usage = root.GetProperty("usage");
        Assert.Equal(0, usage.GetProperty("totalTokens").GetInt32());
        Assert.Equal(0, usage.GetProperty("questionsToday").GetInt32());
        Assert.Equal(50, usage.GetProperty("dailyLimit").GetInt32());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.AiMessages
            .AsNoTracking()
            .SingleAsync(row => row.UserId == authorized.UserId);
        Assert.True(message.Fallback);
        Assert.Equal(0, message.TotalTokens);
        Assert.False(await db.AiUsage.AnyAsync(row => row.UserId == authorized.UserId));
    }

    [Fact]
    public async Task Ask_LiveDeepSeekContract_ExecutesToolLoopAndAccountsTokens()
    {
        using var wireMock = WireMockServer.Start();
        var toolCallBody = BuildToolCallResponse();
        var finalBody = BuildFinalResponse("GMV выкупленный 500,00 ₽");
        wireMock
            .Given(Request.Create()
                .WithPath("/v1/chat/completions")
                .UsingPost()
                .WithHeader("Authorization", "Bearer " + DeepSeekApiKey))
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(
                    request => request.Body?.Contains("\"role\":\"tool\"", StringComparison.Ordinal) == true
                        ? finalBody
                        : toolCallBody,
                    "application/json",
                    Encoding.UTF8));
        using var liveHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Ai:Mode"] = "Live",
                    ["Ai:ApiKey"] = DeepSeekApiKey,
                    ["Ai:BaseUrl"] = wireMock.Url + "/v1",
                })));
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory, liveHost);
        var question = $"Какой GMV по WB? {Guid.NewGuid():N}";

        using var response = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question, context = "summary", marketplace = "wb" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rawBody = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(DeepSeekApiKey, rawBody, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(rawBody);
        var root = document.RootElement.Clone();
        Assert.Equal("GMV выкупленный 500,00 ₽", root.GetProperty("answer").GetString());
        Assert.False(root.GetProperty("fallback").GetBoolean());
        Assert.False(root.GetProperty("cached").GetBoolean());
        Assert.Equal(["get_kpi"], root.GetProperty("tools").EnumerateArray().Select(item => item.GetString()).ToList());
        Assert.Equal(10, root.GetProperty("table").GetProperty("rows").GetArrayLength());
        var usage = root.GetProperty("usage");
        Assert.Equal(200, usage.GetProperty("promptTokens").GetInt32());
        Assert.Equal(50, usage.GetProperty("completionTokens").GetInt32());
        Assert.Equal(250, usage.GetProperty("totalTokens").GetInt32());
        Assert.Equal(1, usage.GetProperty("questionsToday").GetInt32());

        var requests = wireMock.LogEntries
            .Select(entry => entry.RequestMessage
                ?? throw new InvalidOperationException("WireMock log entry has no request."))
            .ToList();
        Assert.Equal(2, requests.Count);
        Assert.All(requests, request =>
        {
            Assert.Equal("/v1/chat/completions", request.Path ?? string.Empty);
            Assert.NotNull(request.Headers);
            Assert.True(request.Headers!.TryGetValue("Authorization", out var header));
            Assert.NotNull(header);
            Assert.Contains("Bearer " + DeepSeekApiKey, header!);
        });
        var firstBody = requests[0].Body;
        Assert.NotNull(firstBody);
        using var firstRequest = JsonDocument.Parse(firstBody!);
        var tools = firstRequest.RootElement.GetProperty("tools").EnumerateArray().ToList();
        Assert.Contains(tools, tool =>
            tool.GetProperty("function").GetProperty("name").GetString() == "get_kpi");
        var firstMessages = firstRequest.RootElement.GetProperty("messages").EnumerateArray().ToList();
        Assert.Contains(firstMessages, message =>
            message.GetProperty("role").GetString() == "system"
            && message.GetProperty("content").GetString()!.Contains("Никогда не вычисляй", StringComparison.Ordinal));
        Assert.Contains(firstMessages, message =>
            message.GetProperty("role").GetString() == "user"
            && message.GetProperty("content").GetString() == question);

        var secondBody = requests[1].Body;
        Assert.NotNull(secondBody);
        using var secondRequest = JsonDocument.Parse(secondBody!);
        var toolMessages = secondRequest.RootElement
            .GetProperty("messages")
            .EnumerateArray()
            .Where(message => message.GetProperty("role").GetString() == "tool")
            .ToList();
        var toolMessage = Assert.Single(toolMessages);
        Assert.Equal("call_abc", toolMessage.GetProperty("tool_call_id").GetString());
        var toolContent = toolMessage.GetProperty("content").GetString();
        Assert.NotNull(toolContent);
        using var toolPayload = JsonDocument.Parse(toolContent);
        Assert.True(toolPayload.RootElement.GetProperty("available").GetBoolean());
        Assert.Equal(
            "wb",
            toolPayload.RootElement.GetProperty("data").GetProperty("marketplace").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.AiMessages
            .AsNoTracking()
            .SingleAsync(row => row.UserId == authorized.UserId && row.Question == question);
        Assert.Equal("get_kpi", message.Tools);
        Assert.Equal(200, message.PromptTokens);
        Assert.Equal(50, message.CompletionTokens);
        Assert.Equal(250, message.TotalTokens);
        Assert.False(message.Fallback);
        Assert.Equal(Marketplace.Wb, message.Marketplace);
    }

    [Fact]
    public async Task Ask_LiveProviderFailure_ReturnsFallbackInsteadOf5xx()
    {
        using var wireMock = WireMockServer.Start();
        wireMock
            .Given(Request.Create().WithPath("/v1/chat/completions").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(500)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""{"error":{"message":"provider unavailable"}}"""));
        using var liveHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Ai:Mode"] = "Live",
                    ["Ai:ApiKey"] = DeepSeekApiKey,
                    ["Ai:BaseUrl"] = wireMock.Url + "/v1",
                })));
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory, liveHost);
        var question = $"Почему упала выручка? fallback {Guid.NewGuid():N}";

        using var response = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question, marketplace = "wb" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rawBody = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(DeepSeekApiKey, rawBody, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(rawBody);
        var root = document.RootElement.Clone();
        Assert.True(root.GetProperty("fallback").GetBoolean());
        Assert.False(root.GetProperty("cached").GetBoolean());
        Assert.Contains("Сводка за", root.GetProperty("answer").GetString(), StringComparison.Ordinal);
        Assert.Equal(["get_kpi"], root.GetProperty("tools").EnumerateArray().Select(item => item.GetString()).ToList());
        Assert.Equal(10, root.GetProperty("table").GetProperty("rows").GetArrayLength());
        var usage = root.GetProperty("usage");
        Assert.Equal(0, usage.GetProperty("totalTokens").GetInt32());
        Assert.Equal(1, usage.GetProperty("questionsToday").GetInt32());
        Assert.NotEmpty(wireMock.LogEntries);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.AiMessages
            .AsNoTracking()
            .SingleAsync(row => row.UserId == authorized.UserId && row.Question == question);
        Assert.True(message.Fallback);
        Assert.Equal(0, message.TotalTokens);
        Assert.Equal("get_kpi", message.Tools);
    }

    [Fact]
    public async Task Ask_FunnelAndReviewsAfterSync_UsesRealAnalyticsData()
    {
        using var syncClient = await WbTestApi.CreateAuthorizedClientAsync(factory);
        var run = await WbTestApi.RunFullSyncAsync(syncClient);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        using var authorized = await AiTestApi.CreateAuthorizedClientAsync(factory);
        var suffix = Guid.NewGuid().ToString("N");

        using var funnelResponse = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = $"Покажи воронку продаж {suffix}", context = "dashboards" });
        Assert.Equal(HttpStatusCode.OK, funnelResponse.StatusCode);
        using var funnelDocument = JsonDocument.Parse(
            await funnelResponse.Content.ReadAsStringAsync());
        var funnel = funnelDocument.RootElement.Clone();
        Assert.False(funnel.GetProperty("fallback").GetBoolean());
        Assert.Contains("Воронка за", funnel.GetProperty("answer").GetString(), StringComparison.Ordinal);
        Assert.Equal(
            ["get_funnel"],
            funnel.GetProperty("tools").EnumerateArray().Select(item => item.GetString()).ToList());
        var funnelTable = funnel.GetProperty("table");
        Assert.StartsWith(
            "Воронка продаж за",
            funnelTable.GetProperty("title").GetString(),
            StringComparison.Ordinal);
        Assert.True(funnelTable.GetProperty("rows").GetArrayLength() > 0);

        using var reviewsResponse = await authorized.Client.PostAsJsonAsync(
            "/api/v1/ai/ask",
            new { question = $"Что пишут в отзывах? {suffix}", context = "dashboards/reviews" });
        Assert.Equal(HttpStatusCode.OK, reviewsResponse.StatusCode);
        using var reviewsDocument = JsonDocument.Parse(
            await reviewsResponse.Content.ReadAsStringAsync());
        var reviews = reviewsDocument.RootElement.Clone();
        Assert.False(reviews.GetProperty("fallback").GetBoolean());
        Assert.Contains("Отзывы за", reviews.GetProperty("answer").GetString(), StringComparison.Ordinal);
        Assert.Equal(
            ["get_reviews_summary"],
            reviews.GetProperty("tools").EnumerateArray().Select(item => item.GetString()).ToList());
        var reviewsTable = reviews.GetProperty("table");
        Assert.Equal("Примеры отзывов", reviewsTable.GetProperty("title").GetString());
        var samples = reviewsTable.GetProperty("rows").EnumerateArray().ToList();
        Assert.NotEmpty(samples);
        Assert.All(samples, sample =>
        {
            var snippet = sample.GetProperty("snippet").GetString() ?? string.Empty;
            Assert.False(string.IsNullOrWhiteSpace(snippet));
            Assert.DoesNotContain("@", snippet, StringComparison.Ordinal);
        });
        Assert.All(samples, sample =>
        {
            var sku = sample.GetProperty("sku").GetString() ?? string.Empty;
            Assert.False(string.IsNullOrWhiteSpace(sku));
            Assert.DoesNotContain("WB-", sku, StringComparison.Ordinal);
        });
    }

    private static async Task AssertBadRequestAsync(
        HttpClient client,
        object payload,
        string expectedTitle)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/ai/ask", payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedTitle, document.RootElement.GetProperty("title").GetString());
    }

    private static string BuildToolCallResponse()
        => """
            {
              "id": "chatcmpl-tool",
              "object": "chat.completion",
              "created": 1765360000,
              "model": "deepseek-flash",
              "choices": [
                {
                  "index": 0,
                  "message": {
                    "role": "assistant",
                    "content": null,
                    "tool_calls": [
                      {
                        "id": "call_abc",
                        "type": "function",
                        "function": {
                          "name": "get_kpi",
                          "arguments": "{\"marketplace\":\"wb\"}"
                        }
                      }
                    ]
                  },
                  "finish_reason": "tool_calls"
                }
              ],
              "usage": {
                "prompt_tokens": 120,
                "completion_tokens": 30,
                "total_tokens": 150
              }
            }
            """;

    private static string BuildFinalResponse(string content)
        => $$"""
            {
              "id": "chatcmpl-final",
              "object": "chat.completion",
              "created": 1765360001,
              "model": "deepseek-flash",
              "choices": [
                {
                  "index": 0,
                  "message": {
                    "role": "assistant",
                    "content": "{{content}}"
                  },
                  "finish_reason": "stop"
                }
              ],
              "usage": {
                "prompt_tokens": 80,
                "completion_tokens": 20,
                "total_tokens": 100
              }
            }
            """;
}
