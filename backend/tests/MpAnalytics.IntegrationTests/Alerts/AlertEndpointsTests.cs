using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Api.Startup;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;

namespace MpAnalytics.IntegrationTests.Alerts;

[Collection(ApiTestGroup.Name)]
public sealed class AlertEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task AlertEndpoints_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();
        var id = Guid.NewGuid();

        using var listRules = await client.GetAsync("/api/v1/alerts/rules");
        using var createRule = await client.PostAsJsonAsync("/api/v1/alerts/rules", new { type = "oos" });
        using var updateRule = await client.PutAsJsonAsync($"/api/v1/alerts/rules/{id}", new { type = "oos" });
        using var deleteRule = await client.DeleteAsync($"/api/v1/alerts/rules/{id}");
        using var check = await client.PostAsync("/api/v1/alerts/check", content: null);
        using var listEvents = await client.GetAsync("/api/v1/alerts/events");

        foreach (var response in new[] { listRules, createRule, updateRule, deleteRule, check, listEvents })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task AlertRules_Crud_ValidatesAndPersistsRules()
    {
        var recipient = await Bot.BotTestApi.AddAllowedUserAsync(factory, 123456789L);
        await TestWorkspaces.AddAllowedUserToDevWorkspaceAsync(factory, recipient.Id);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var devUserId = await GetDevUserIdAsync(client);

        using var invalidType = await client.PostAsJsonAsync(
            "/api/v1/alerts/rules",
            new
            {
                type = "unknown",
                name = "Bad",
                isEnabled = true,
                threshold = 1m,
                windowDays = 7,
                cooldownMinutes = 60,
            });
        await AssertProblemAsync(invalidType, HttpStatusCode.BadRequest, "Неизвестный тип алерта");

        using var invalidMarketplace = await client.PostAsJsonAsync(
            "/api/v1/alerts/rules",
            new
            {
                type = "oos",
                name = "Bad MP",
                marketplace = "ym",
                isEnabled = true,
                threshold = 1m,
                windowDays = 7,
                cooldownMinutes = 60,
            });
        await AssertProblemAsync(invalidMarketplace, HttpStatusCode.BadRequest, "Неизвестный маркетплейс");

        using var invalidWindow = await client.PostAsJsonAsync(
            "/api/v1/alerts/rules",
            new
            {
                type = "oos",
                name = "Bad window",
                isEnabled = true,
                threshold = 1m,
                windowDays = 0,
                cooldownMinutes = 60,
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidWindow.StatusCode);
        Assert.Equal("application/problem+json", invalidWindow.Content.Headers.ContentType?.MediaType);

        using var unknownRecipient = await client.PostAsJsonAsync(
            "/api/v1/alerts/rules",
            new
            {
                type = "oos",
                name = "Unknown recipient",
                isEnabled = true,
                threshold = 2m,
                windowDays = 7,
                cooldownMinutes = 60,
                chatId = 987654321L,
            });
        await AssertProblemAsync(
            unknownRecipient,
            HttpStatusCode.BadRequest,
            "Получатель не найден среди активных участников рабочего пространства");

        using var createResponse = await client.PostAsJsonAsync(
            "/api/v1/alerts/rules",
            new
            {
                type = "oos",
                name = "  OOS контроль  ",
                marketplace = "wb",
                isEnabled = true,
                threshold = 2m,
                windowDays = 7,
                cooldownMinutes = 60,
                chatId = 123456789L,
            });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var createDocument = JsonDocument.Parse(
            await createResponse.Content.ReadAsStringAsync());
        var created = createDocument.RootElement.Clone();
        var ruleId = created.GetProperty("id").GetGuid();
        Assert.Equal($"/api/v1/alerts/rules/{ruleId}", createResponse.Headers.Location?.ToString());
        Assert.Equal("oos", created.GetProperty("type").GetString());
        Assert.Equal("OOS (нет в наличии)", created.GetProperty("typeLabel").GetString());
        Assert.Equal("OOS контроль", created.GetProperty("name").GetString());
        Assert.Equal("wb", created.GetProperty("marketplace").GetString());
        Assert.True(created.GetProperty("isEnabled").GetBoolean());
        Assert.Equal(2m, created.GetProperty("threshold").GetDecimal());
        Assert.Equal(7, created.GetProperty("windowDays").GetInt32());
        Assert.Equal(60, created.GetProperty("cooldownMinutes").GetInt32());
        Assert.Equal(123456789L, created.GetProperty("chatId").GetInt64());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("lastTriggeredAt").ValueKind);
        Assert.Equal(devUserId, created.GetProperty("createdBy").GetGuid());

        try
        {
            using var listResponse = await client.GetAsync("/api/v1/alerts/rules");
            Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
            using var listDocument = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
            Assert.Contains(
                listDocument.RootElement.EnumerateArray(),
                rule => rule.GetProperty("id").GetGuid() == ruleId);

            using var invalidUpdate = await client.PutAsJsonAsync(
                $"/api/v1/alerts/rules/{ruleId}",
                new
                {
                    type = "oos",
                    name = "OOS контроль",
                    isEnabled = true,
                    threshold = 0m,
                    windowDays = 7,
                    cooldownMinutes = 60,
                });
            await AssertProblemAsync(
                invalidUpdate,
                HttpStatusCode.BadRequest,
                "Порог OOS-дней должен быть от 1 до 366");

            using var updateResponse = await client.PutAsJsonAsync(
                $"/api/v1/alerts/rules/{ruleId}",
                new
                {
                    name = "OOS Ozon",
                    marketplace = "ozon",
                    isEnabled = false,
                    threshold = 3.5m,
                    windowDays = 14,
                    cooldownMinutes = 0,
                });
            Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
            using var updateDocument = JsonDocument.Parse(
                await updateResponse.Content.ReadAsStringAsync());
            var updated = updateDocument.RootElement.Clone();
            Assert.Equal(ruleId, updated.GetProperty("id").GetGuid());
            Assert.Equal("oos", updated.GetProperty("type").GetString());
            Assert.Equal("OOS Ozon", updated.GetProperty("name").GetString());
            Assert.Equal("ozon", updated.GetProperty("marketplace").GetString());
            Assert.False(updated.GetProperty("isEnabled").GetBoolean());
            Assert.Equal(3.5m, updated.GetProperty("threshold").GetDecimal());
            Assert.Equal(14, updated.GetProperty("windowDays").GetInt32());
            Assert.Equal(0, updated.GetProperty("cooldownMinutes").GetInt32());
            Assert.Equal(JsonValueKind.Null, updated.GetProperty("chatId").ValueKind);
            Assert.Equal(devUserId, updated.GetProperty("createdBy").GetGuid());

            using var missingUpdate = await client.PutAsJsonAsync(
                $"/api/v1/alerts/rules/{Guid.NewGuid()}",
                new
                {
                    type = "oos",
                    isEnabled = true,
                    threshold = 1m,
                    windowDays = 7,
                    cooldownMinutes = 60,
                });
            await AssertProblemAsync(
                missingUpdate,
                HttpStatusCode.NotFound,
                "Правило алертов не найдено");

            using var deleteResponse = await client.DeleteAsync($"/api/v1/alerts/rules/{ruleId}");
            Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
            using var secondDelete = await client.DeleteAsync($"/api/v1/alerts/rules/{ruleId}");
            await AssertProblemAsync(
                secondDelete,
                HttpStatusCode.NotFound,
                "Правило алертов не найдено");

            using var listAfterDelete = await client.GetAsync("/api/v1/alerts/rules");
            using var listAfterDeleteDocument = JsonDocument.Parse(
                await listAfterDelete.Content.ReadAsStringAsync());
            Assert.DoesNotContain(
                listAfterDeleteDocument.RootElement.EnumerateArray(),
                rule => rule.GetProperty("id").GetGuid() == ruleId);
        }
        finally
        {
            using var cleanup = await client.DeleteAsync($"/api/v1/alerts/rules/{ruleId}");
        }
    }

    [Fact]
    public async Task AlertCheck_TriggersLogsCooldownAndRejectsConcurrentRun()
    {
        var suffix = Guid.NewGuid().ToString("N");
        await SeedLowPriceAsync(suffix);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var createResponse = await client.PostAsJsonAsync(
            "/api/v1/alerts/rules",
            new
            {
                type = "price_low",
                name = $"Price low {suffix}",
                marketplace = "ozon",
                isEnabled = true,
                threshold = 2m,
                windowDays = 1,
                cooldownMinutes = 1440,
            });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var createDocument = JsonDocument.Parse(
            await createResponse.Content.ReadAsStringAsync());
        var ruleId = createDocument.RootElement.GetProperty("id").GetGuid();

        try
        {
            using var checkResponse = await client.PostAsync("/api/v1/alerts/check", content: null);
            Assert.Equal(HttpStatusCode.OK, checkResponse.StatusCode);
            using var checkDocument = JsonDocument.Parse(
                await checkResponse.Content.ReadAsStringAsync());
            var check = checkDocument.RootElement.Clone();
            Assert.True(check.GetProperty("rulesChecked").GetInt32() >= 1);
            Assert.True(check.GetProperty("triggered").GetInt32() >= 1);
            Assert.True(check.GetProperty("skipped").GetInt32() >= 0);
            Assert.True(check.GetProperty("errors").GetInt32() >= 0);
            Assert.Equal(JsonValueKind.String, check.GetProperty("checkedAt").ValueKind);
            var triggered = check.GetProperty("events").EnumerateArray().ToList();
            var alertEvent = triggered.Single(item => item.GetProperty("ruleId").GetGuid() == ruleId);
            Assert.Equal("price_low", alertEvent.GetProperty("type").GetString());
            Assert.Equal("Цена ниже порога", alertEvent.GetProperty("typeLabel").GetString());
            Assert.Equal("warning", alertEvent.GetProperty("severity").GetString());
            Assert.Equal("ozon", alertEvent.GetProperty("marketplace").GetString());
            Assert.Equal("Цена ниже порога", alertEvent.GetProperty("title").GetString());
            Assert.Contains("₽", alertEvent.GetProperty("message").GetString(), StringComparison.Ordinal);
            Assert.Equal(1m, alertEvent.GetProperty("triggerValue").GetDecimal());
            Assert.Equal(2m, alertEvent.GetProperty("thresholdValue").GetDecimal());
            Assert.Equal(JsonValueKind.String, alertEvent.GetProperty("triggeredAt").ValueKind);

            using var eventsResponse = await client.GetAsync("/api/v1/alerts/events?limit=100");
            Assert.Equal(HttpStatusCode.OK, eventsResponse.StatusCode);
            using var eventsDocument = JsonDocument.Parse(
                await eventsResponse.Content.ReadAsStringAsync());
            Assert.Contains(
                eventsDocument.RootElement.EnumerateArray(),
                item => item.GetProperty("id").GetGuid() == alertEvent.GetProperty("id").GetGuid());

            using var rulesResponse = await client.GetAsync("/api/v1/alerts/rules");
            using var rulesDocument = JsonDocument.Parse(await rulesResponse.Content.ReadAsStringAsync());
            var updatedRule = rulesDocument.RootElement.EnumerateArray()
                .Single(item => item.GetProperty("id").GetGuid() == ruleId);
            Assert.Equal(JsonValueKind.String, updatedRule.GetProperty("lastTriggeredAt").ValueKind);

            using var secondCheckResponse = await client.PostAsync(
                "/api/v1/alerts/check",
                content: null);
            Assert.Equal(HttpStatusCode.OK, secondCheckResponse.StatusCode);
            using var secondCheckDocument = JsonDocument.Parse(
                await secondCheckResponse.Content.ReadAsStringAsync());
            var secondCheck = secondCheckDocument.RootElement.Clone();
            Assert.True(secondCheck.GetProperty("skipped").GetInt32() >= 1);
            Assert.DoesNotContain(
                secondCheck.GetProperty("events").EnumerateArray(),
                item => item.GetProperty("ruleId").GetGuid() == ruleId);

            var gate = factory.Services.GetRequiredService<AlertCheckGate>();
            Assert.True(gate.TryEnter());
            try
            {
                using var conflictResponse = await client.PostAsync(
                    "/api/v1/alerts/check",
                    content: null);
                await AssertProblemAsync(
                    conflictResponse,
                    HttpStatusCode.Conflict,
                    "Проверка алертов уже выполняется");
            }
            finally
            {
                gate.Exit();
            }

            using var limitedEvents = await client.GetAsync("/api/v1/alerts/events?limit=1");
            Assert.Equal(HttpStatusCode.OK, limitedEvents.StatusCode);
            using var limitedDocument = JsonDocument.Parse(
                await limitedEvents.Content.ReadAsStringAsync());
            Assert.Single(limitedDocument.RootElement.EnumerateArray());
        }
        finally
        {
            using var cleanup = await client.DeleteAsync($"/api/v1/alerts/rules/{ruleId}");
        }
    }

    [Fact]
    public async Task DevelopmentSeed_CreatesDemoAlertRulesIdempotently()
    {
        await DevelopmentDataInitializer.InitializeDevelopmentDataAsync(factory.Services);
        await DevelopmentDataInitializer.InitializeDevelopmentDataAsync(factory.Services);
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.GetAsync("/api/v1/alerts/rules");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var rules = document.RootElement.EnumerateArray().ToList();

        foreach (var type in new[]
                 {
                     AlertRuleTypes.Oos,
                     AlertRuleTypes.RevenueDrop,
                     AlertRuleTypes.DrrHigh,
                 })
        {
            var rule = Assert.Single(rules, item => item.GetProperty("type").GetString() == type);
            Assert.True(rule.GetProperty("isEnabled").GetBoolean());
            Assert.Equal(JsonValueKind.Null, rule.GetProperty("marketplace").ValueKind);
        }
    }

    private async Task SeedLowPriceAsync(string suffix)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var account = Account.Create(
            Marketplace.Ozon,
            $"alert-ozon-{suffix}",
            now,
            workspaceId: await TestWorkspaces.GetDevWorkspaceIdAsync(factory));
        db.Accounts.Add(account);
        var product = Product.Create(
            account.Id,
            Marketplace.Ozon,
            $"alert-product-{suffix}",
            $"ALERT-{suffix}",
            [],
            "Товар",
            "Test",
            "Алерты",
            now);
        db.Products.Add(product);
        db.PriceSnapshots.Add(PriceSnapshot.Create(
            account.Id,
            product.Id,
            1m,
            0m,
            1m,
            "RUB",
            now));
        await db.SaveChangesAsync();
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode statusCode,
        string title)
    {
        Assert.Equal(statusCode, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(title, document.RootElement.GetProperty("title").GetString());
    }

    private static async Task<Guid> GetDevUserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/me");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }
}
