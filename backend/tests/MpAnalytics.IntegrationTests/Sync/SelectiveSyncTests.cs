using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SelectiveSyncTests(ApiFactory factory)
{
    private static readonly string[] WbPricingBlocks = ["prices", "cards", "prices"];
    private static readonly string[] OzonAdsBlocks = ["ads"];
    private static readonly string[] OzonPriceBlocks = ["prices"];

    [Fact]
    public async Task PostWbSync_SelectedBlocks_RunsOnlyRequestedBlocksAndReturnsCatalog()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { blocks = WbPricingBlocks });

        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        Assert.Equal("selected", startBody.RootElement.GetProperty("type").GetString());
        Assert.Equal(
            ["cards", "prices"],
            startBody.RootElement.GetProperty("blocks")
                .EnumerateArray()
                .Select(element => element.GetString()));
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await WbTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        Assert.Equal("selected", run.GetProperty("type").GetString());
        Assert.Equal(
            ["cards", "prices"],
            run.GetProperty("blocks").EnumerateArray().Select(element => element.GetString()));
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("products").GetInt32());
        Assert.Equal(12, counts.GetProperty("prices").GetInt32());
        Assert.Equal(0, counts.GetProperty("stocks").GetInt32());
        Assert.Equal(0, counts.GetProperty("orders").GetInt32());
        Assert.Equal(0, counts.GetProperty("ads").GetInt32());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var endpoints = await db.RawPayloads
            .Where(payload => payload.SyncRunId == runId)
            .Select(payload => payload.Endpoint)
            .Distinct()
            .ToListAsync();
        Assert.Equal(["wb.cards", "wb.prices"], endpoints.Order(StringComparer.Ordinal));

        using var statusResponse = await client.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        using var statusBody = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        var status = statusBody.RootElement;
        var blocks = status.GetProperty("blocks").EnumerateArray().ToList();
        Assert.Equal(12, blocks.Count);
        var cards = blocks.Single(block => block.GetProperty("key").GetString() == "cards");
        Assert.Equal("Карточки товаров", cards.GetProperty("title").GetString());
        Assert.True(cards.GetProperty("available").GetBoolean());
        Assert.True(cards.GetProperty("requirements").GetArrayLength() > 0);
        Assert.True(cards.GetProperty("restrictions").GetArrayLength() > 0);
        Assert.Equal(JsonValueKind.String, cards.GetProperty("freshnessAt").ValueKind);
        var ads = blocks.Single(block => block.GetProperty("key").GetString() == "ads");
        Assert.Contains(
            ads.GetProperty("restrictions").EnumerateArray(),
            restriction => restriction.GetProperty("description").GetString()!.Contains("31", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PostSync_InvalidBlockRequests_ReturnBadRequest()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);

        foreach (var payload in new object[]
        {
            new { blocks = new[] { "unknown_block" } },
            new { blocks = Array.Empty<string>() },
            new { type = "full", blocks = new[] { "cards" } },
            new { type = "selected" },
            new { blocks = new[] { "fbo_postings" } },
        })
        {
            using var response = await client.PostAsJsonAsync("/api/v1/sync", payload);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("invalid_blocks", body.RootElement.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task PostOzonSync_SelectedAdsWithoutPerformanceKey_IsRejectedAndCatalogMarksUnavailable()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client, performanceApiKey: null);
        await OzonTestApi.WaitForIdleAsync(client);

        using var response = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { marketplace = "ozon", blocks = OzonAdsBlocks });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains("Performance", body.RootElement.GetProperty("title").GetString(), StringComparison.Ordinal);

        using var statusResponse = await client.GetAsync("/api/v1/sync/status?marketplace=ozon");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        using var statusBody = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        var status = statusBody.RootElement;
        Assert.False(status.GetProperty("account").GetProperty("hasPerformanceKey").GetBoolean());
        var blocks = status.GetProperty("blocks").EnumerateArray().ToList();
        var ads = blocks.Single(block => block.GetProperty("key").GetString() == "ads");
        Assert.False(ads.GetProperty("available").GetBoolean());
        Assert.Contains("Performance", ads.GetProperty("unavailableReason").GetString(), StringComparison.Ordinal);
        var products = blocks.Single(block => block.GetProperty("key").GetString() == "products");
        Assert.True(products.GetProperty("available").GetBoolean());
        Assert.Contains(
            products.GetProperty("restrictions").EnumerateArray(),
            restriction => restriction.GetProperty("description").GetString()!.Contains("1000", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PostOzonSync_SelectedPricesWithoutPerformanceKey_RunsOnlyPrices()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client, performanceApiKey: null);
        await OzonTestApi.WaitForIdleAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);

        using var response = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { marketplace = "ozon", blocks = OzonPriceBlocks });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using var startBody = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        Assert.Equal("selected", run.GetProperty("type").GetString());
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("prices").GetInt32());
        Assert.Equal(0, counts.GetProperty("products").GetInt32());
        Assert.Equal(0, counts.GetProperty("stocks").GetInt32());
        Assert.Equal(0, counts.GetProperty("orders").GetInt32());
        Assert.Equal(0, counts.GetProperty("ads").GetInt32());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var endpoints = await db.RawPayloads
            .Where(payload => payload.SyncRunId == runId)
            .Select(payload => payload.Endpoint)
            .Distinct()
            .ToListAsync();
        Assert.Equal(["ozon.prices"], endpoints);
    }

    [Fact]
    public async Task PostOzonSync_FullWithoutPerformanceKey_RecordsAdsWarning()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client, performanceApiKey: null);
        await OzonTestApi.WaitForIdleAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);

        using var response = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { marketplace = "ozon", type = "full" });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using var startBody = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        Assert.Equal(0, run.GetProperty("counts").GetProperty("ads").GetInt32());
        var issues = run.GetProperty("issues").EnumerateArray().ToList();
        var adsIssue = Assert.Single(issues, issue => issue.GetProperty("blockKey").GetString() == "ads");
        Assert.Equal("ads", adsIssue.GetProperty("blockKey").GetString());
        Assert.Equal("warning", adsIssue.GetProperty("severity").GetString());
        Assert.Contains("Performance", adsIssue.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetLastSuccessfulFinishedAt_SelectedNonOrderRun_DoesNotAdvanceOrdersWindow()
    {
        var now = DateTimeOffset.UtcNow;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var account = Account.Create(
            Marketplace.Wb,
            $"selective-window-{Guid.NewGuid():N}",
            now,
            workspaceId: workspaceId);
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        try
        {
            var full = SyncRun.Start(account.Id, SyncRunType.Full, SyncTrigger.Scheduled, now.AddHours(-3));
            full.Complete(SyncCounts.Zero, now.AddHours(-2));
            var cards = SyncRun.StartSelected(account.Id, ["cards"], SyncTrigger.Manual, now.AddMinutes(-30));
            cards.Complete(SyncCounts.Zero, now.AddMinutes(-20));
            db.SyncRuns.AddRange(full, cards);
            await db.SaveChangesAsync();

            var repository = new SyncRunRepository(db);
            var ordersWindow = await repository.GetLastSuccessfulFinishedAtAsync(
                account.Id,
                ["orders"],
                CancellationToken.None);
            var cardsWindow = await repository.GetLastSuccessfulFinishedAtAsync(
                account.Id,
                ["cards"],
                CancellationToken.None);

            Assert.Equal(full.FinishedAt, ordersWindow);
            Assert.Equal(cards.FinishedAt, cardsWindow);

            var orders = SyncRun.StartSelected(account.Id, ["orders"], SyncTrigger.Manual, now.AddMinutes(-15));
            orders.Complete(SyncCounts.Zero, now.AddMinutes(-10));
            db.SyncRuns.Add(orders);
            await db.SaveChangesAsync();

            var updatedOrdersWindow = await repository.GetLastSuccessfulFinishedAtAsync(
                account.Id,
                ["orders"],
                CancellationToken.None);
            Assert.Equal(orders.FinishedAt, updatedOrdersWindow);
        }
        finally
        {
            await db.SyncRuns.Where(run => run.AccountId == account.Id).ExecuteDeleteAsync();
            await db.Accounts.Where(candidate => candidate.Id == account.Id).ExecuteDeleteAsync();
        }
    }
}
