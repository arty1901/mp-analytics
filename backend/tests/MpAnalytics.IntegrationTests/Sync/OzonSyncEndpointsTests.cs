using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Integrations.Ozon;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class OzonSyncEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task PostOzonSync_Full_RunsInMockModeAndStores30DaysOfOzonData()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.RunFullSyncAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(
            client,
            performanceApiKey: OzonTestApi.ValidMockPerformanceApiKey);
        await OzonTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full", marketplace = "ozon" });

        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        Assert.Equal(
            "/api/v1/sync/status?marketplace=ozon",
            startResponse.Headers.Location?.OriginalString);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();
        Assert.Equal("full", startBody.RootElement.GetProperty("type").GetString());
        Assert.Equal("running", startBody.RootElement.GetProperty("status").GetString());

        var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        Assert.Equal("full", run.GetProperty("type").GetString());
        Assert.Equal("manual", run.GetProperty("trigger").GetString());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("error").ValueKind);
        Assert.True(run.GetProperty("durationMs").GetInt64() >= 0);
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("products").GetInt32());
        Assert.Equal(12, counts.GetProperty("prices").GetInt32());
        Assert.Equal(24, counts.GetProperty("stocks").GetInt32());
        Assert.Equal(180, counts.GetProperty("ads").GetInt32());
        var ordersSynced = counts.GetProperty("orders").GetInt32();
        var salesSynced = counts.GetProperty("sales").GetInt32();
        Assert.True(ordersSynced > 200, $"Orders synced: {ordersSynced}");
        Assert.True(salesSynced > 100, $"Sales synced: {salesSynced}");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var account = await db.Accounts.SingleAsync(candidate =>
            candidate.WorkspaceId == workspaceId
            && candidate.Marketplace == Marketplace.Ozon
            && candidate.Name == Account.DefaultName);
        Assert.Equal(12, await db.Products.CountAsync(product =>
            product.AccountId == account.Id && product.Marketplace == Marketplace.Ozon));

        var product = await db.Products.SingleAsync(candidate =>
            candidate.AccountId == account.Id && candidate.ExternalId == "300001");
        Assert.Equal("TSH-BASIC-01", product.VendorCode);
        Assert.Equal("Футболка Oversize Basic", product.Title);
        Assert.Equal("Vladawa", product.Brand);
        Assert.Equal("Футболки", product.Category);
        Assert.Contains("3000000000001", product.Barcodes);
        var lowercaseProduct = await db.Products.SingleAsync(candidate =>
            candidate.AccountId == account.Id && candidate.ExternalId == "300003");
        Assert.Equal("tsh-longsleeve-03", lowercaseProduct.VendorCode);

        var latestPriceAt = await db.PriceSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id)
            .MaxAsync(snapshot => snapshot.CapturedAt);
        var latestPrices = await db.PriceSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id && snapshot.CapturedAt == latestPriceAt)
            .ToListAsync();
        Assert.Equal(12, latestPrices.Count);
        var firstPrice = Assert.Single(latestPrices, snapshot => snapshot.ProductId == product.Id);
        Assert.Equal(1290m, firstPrice.Price);
        Assert.Equal(10m, firstPrice.DiscountPercent);
        Assert.Equal(1161m, firstPrice.FinalPrice);
        Assert.Equal("RUB", firstPrice.Currency);

        var latestStockAt = await db.StockSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id)
            .MaxAsync(snapshot => snapshot.CapturedAt);
        var latestStocks = await db.StockSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id && snapshot.CapturedAt == latestStockAt)
            .ToListAsync();
        Assert.Equal(24, latestStocks.Count);
        Assert.Equal(
            ["FBO", "FBS"],
            latestStocks.Select(snapshot => snapshot.WarehouseName).Distinct().Order(StringComparer.Ordinal));
        Assert.Contains(latestStocks, snapshot => snapshot.Quantity == 0);
        var stockCapturedAt = await db.StockSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id)
            .Select(snapshot => snapshot.CapturedAt)
            .Distinct()
            .ToListAsync();
        var observedStockDays = stockCapturedAt
            .Select(MpAnalytics.Core.Metrics.MoscowTime.ToDate)
            .Distinct()
            .ToList();
        Assert.True(observedStockDays.Count >= 30, $"Observed stock days: {observedStockDays.Count}");
        Assert.Contains(MpAnalytics.Core.Metrics.MoscowTime.Today(DateTimeOffset.UtcNow), observedStockDays);
        Assert.Contains(MpAnalytics.Core.Metrics.MoscowTime.Today(DateTimeOffset.UtcNow).AddDays(-1), observedStockDays);
        var adStats = await db.AdStats
            .Where(stat => stat.AccountId == account.Id)
            .ToListAsync();
        Assert.Equal(180, adStats.Count);
        Assert.Equal(30, adStats.Select(stat => stat.StatDate).Distinct().Count());
        Assert.Equal(2, adStats.Select(stat => stat.CampaignExternalId).Distinct().Count());
        Assert.All(adStats, stat => Assert.NotNull(stat.ProductId));
        Assert.All(adStats, stat => Assert.False(string.IsNullOrWhiteSpace(stat.CampaignName)));

        var orders = await db.Orders.Where(order => order.AccountId == account.Id).ToListAsync();
        var orderItems = await db.OrderItems.Where(item => item.AccountId == account.Id).ToListAsync();
        Assert.Equal(ordersSynced, orders.Count);
        Assert.Equal(orders.Count, orderItems.Count);
        Assert.True(orders.Max(order => order.OrderedAt) - orders.Min(order => order.OrderedAt) > TimeSpan.FromDays(25));
        Assert.True(orders.Min(order => order.OrderedAt) >= DateTimeOffset.UtcNow.AddDays(-31));
        Assert.Contains(orderItems, item => item.IsCanceled && item.CanceledAt != null);
        Assert.Contains(orderItems, item => item.OrderType == "FBO");
        Assert.Contains(orderItems, item => item.OrderType == "FBS");
        Assert.All(orderItems, item => Assert.True(item.Quantity is 1 or 2));
        Assert.Contains(orderItems, item => item.Quantity == 2);
        var sampleOrder = orders[0];
        var sampleItems = orderItems.Where(item => item.OrderId == sampleOrder.Id).ToList();
        Assert.NotEmpty(sampleItems);
        Assert.Equal(sampleItems.Sum(item => item.TotalPrice), sampleOrder.TotalPrice);
        Assert.Equal(sampleItems.Min(item => item.OrderedAt), sampleOrder.OrderedAt);
        Assert.Equal(sampleItems.Max(item => item.LastChangeAt), sampleOrder.LastChangeAt);

        var sales = await db.Sales.Where(sale => sale.AccountId == account.Id).ToListAsync();
        Assert.Equal(salesSynced, sales.Count);
        Assert.True(sales.Count > 100);
        Assert.All(sales, sale =>
        {
            Assert.False(sale.IsStorno);
            Assert.True(sale.TotalPrice > 0);
            Assert.True(sale.ForPay > 0);
            Assert.Contains(":", sale.ExternalId, StringComparison.Ordinal);
            Assert.StartsWith("F", sale.OrderNumber, StringComparison.Ordinal);
            Assert.True(sale.Quantity is 1 or 2);
        });
        Assert.Contains(sales, sale => sale.Quantity == 2);

        var rawPayloads = await db.RawPayloads
            .Where(payload => payload.SyncRunId == runId)
            .ToListAsync();
        var endpoints = rawPayloads.Select(payload => payload.Endpoint).Distinct().ToArray();
        Assert.Contains("ozon.products", endpoints);
        Assert.Contains("ozon.product_info", endpoints);
        Assert.Contains("ozon.prices", endpoints);
        Assert.Contains("ozon.ads", endpoints);
        Assert.Contains("ozon.stocks", endpoints);
        Assert.Contains("ozon.postings.fbo", endpoints);
        Assert.Contains("ozon.postings.fbs", endpoints);
        Assert.All(rawPayloads, payload =>
        {
            Assert.Equal(account.Id, payload.AccountId);
            Assert.Equal(TimeSpan.FromDays(90), payload.ExpiresAt - payload.FetchedAt);
            Assert.DoesNotContain("mock-ozon-api-key", payload.Payload, StringComparison.Ordinal);
            using var parsed = JsonDocument.Parse(payload.Payload);
            Assert.True(parsed.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array);
        });

        using var statusResponse = await client.GetAsync("/api/v1/sync/status?marketplace=ozon");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        var statusContent = await statusResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(OzonTestApi.ValidMockApiKey, statusContent, StringComparison.Ordinal);
        using var statusBody = JsonDocument.Parse(statusContent);
        var status = statusBody.RootElement;
        Assert.Equal("ozon", status.GetProperty("account").GetProperty("marketplace").GetString());
        Assert.True(status.GetProperty("account").GetProperty("hasCredentials").GetBoolean());
        Assert.Equal(JsonValueKind.Null, status.GetProperty("activeRun").ValueKind);
        Assert.Equal(runId, status.GetProperty("latestRun").GetProperty("id").GetGuid());
        Assert.Equal(runId, status.GetProperty("lastSuccessfulFull").GetProperty("id").GetGuid());
        foreach (var property in status.GetProperty("freshness").EnumerateObject())
        {
            Assert.Equal(JsonValueKind.String, property.Value.ValueKind);
        }

        using var wbStatusResponse = await client.GetAsync("/api/v1/sync/status");
        using var wbStatusBody = JsonDocument.Parse(await wbStatusResponse.Content.ReadAsStringAsync());
        Assert.Equal("wb", wbStatusBody.RootElement.GetProperty("account").GetProperty("marketplace").GetString());
        Assert.NotEqual(
            status.GetProperty("account").GetProperty("id").GetGuid(),
            wbStatusBody.RootElement.GetProperty("account").GetProperty("id").GetGuid());

        using var linksResponse = await client.GetAsync("/api/v1/catalog/links");
        Assert.Equal(HttpStatusCode.OK, linksResponse.StatusCode);
        using var linksBody = JsonDocument.Parse(await linksResponse.Content.ReadAsStringAsync());
        var links = linksBody.RootElement.EnumerateArray().ToList();
        var vendorCodeLink = links.SingleOrDefault(link =>
            link.GetProperty("wbProduct").GetProperty("externalId").GetString() == "100001"
            && link.GetProperty("ozonProduct").GetProperty("externalId").GetString() == "300001");
        Assert.NotEqual(JsonValueKind.Undefined, vendorCodeLink.ValueKind);
        Assert.Equal("vendor_code", vendorCodeLink.GetProperty("matchRule").GetString());
        var barcodeLink = links.SingleOrDefault(link =>
            link.GetProperty("wbProduct").GetProperty("externalId").GetString() == "100007"
            && link.GetProperty("ozonProduct").GetProperty("externalId").GetString() == "300007");
        Assert.NotEqual(JsonValueKind.Undefined, barcodeLink.ValueKind);
        Assert.Equal("barcode", barcodeLink.GetProperty("matchRule").GetString());
    }

    [Fact]
    public async Task PostOzonSync_SecondFullRun_IsIdempotent()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);

        var firstRun = await OzonTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", firstRun.GetProperty("status").GetString());
        var firstTotals = await LoadTotalsAsync();

        var secondRun = await OzonTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", secondRun.GetProperty("status").GetString());
        var secondCounts = secondRun.GetProperty("counts");
        Assert.Equal(12, secondCounts.GetProperty("products").GetInt32());
        Assert.Equal(12, secondCounts.GetProperty("prices").GetInt32());
        Assert.Equal(24, secondCounts.GetProperty("stocks").GetInt32());
        Assert.Equal(180, secondCounts.GetProperty("ads").GetInt32());
        var secondTotals = await LoadTotalsAsync();

        Assert.Equal(firstTotals.Products, secondTotals.Products);
        Assert.Equal(firstTotals.Orders, secondTotals.Orders);
        Assert.Equal(firstTotals.OrderItems, secondTotals.OrderItems);
        Assert.Equal(firstTotals.OrderUnits, secondTotals.OrderUnits);
        Assert.Equal(firstTotals.Sales, secondTotals.Sales);
        Assert.Equal(firstTotals.SaleUnits, secondTotals.SaleUnits);
        Assert.Equal(firstTotals.PriceSnapshots + 12, secondTotals.PriceSnapshots);
        Assert.Equal(firstTotals.StockSnapshots + 24, secondTotals.StockSnapshots);
        Assert.Equal(12, secondTotals.LatestPrices);
        Assert.Equal(24, secondTotals.LatestStocks);
        Assert.True(
            firstRun.GetProperty("startedAt").GetDateTimeOffset()
                < secondRun.GetProperty("startedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task PostOzonSync_OrdersStocks_SkipsCatalogAndPrices()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        await OzonTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "orders_stocks", marketplace = "ozon" });
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        Assert.Equal("orders_stocks", startBody.RootElement.GetProperty("type").GetString());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        var counts = run.GetProperty("counts");
        Assert.Equal(0, counts.GetProperty("products").GetInt32());
        Assert.Equal(0, counts.GetProperty("prices").GetInt32());
        Assert.Equal(24, counts.GetProperty("stocks").GetInt32());
        Assert.True(counts.GetProperty("orders").GetInt32() > 200);
        Assert.True(counts.GetProperty("sales").GetInt32() > 100);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var endpoints = await db.RawPayloads
            .Where(payload => payload.SyncRunId == runId)
            .Select(payload => payload.Endpoint)
            .Distinct()
            .ToListAsync();
        Assert.Contains("ozon.stocks", endpoints);
        Assert.Contains("ozon.postings.fbo", endpoints);
        Assert.Contains("ozon.postings.fbs", endpoints);
        Assert.DoesNotContain("ozon.products", endpoints);
        Assert.DoesNotContain("ozon.product_info", endpoints);
        Assert.DoesNotContain("ozon.prices", endpoints);

        using var statusResponse = await client.GetAsync("/api/v1/sync/status?marketplace=ozon");
        using var statusBody = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        Assert.Equal(
            runId,
            statusBody.RootElement.GetProperty("lastSuccessfulOrdersStocks").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task PostOzonSync_ActiveWbRun_DoesNotBlockOzonSync()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        await OzonTestApi.WaitForIdleAsync(client);

        SyncRun? activeWbRun;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
            var accountRepository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
            var syncRunRepository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
            var wbAccount = await accountRepository.FindDefaultAsync(Marketplace.Wb, CancellationToken.None);
            Assert.NotNull(wbAccount);
            activeWbRun = await syncRunRepository.TryStartAsync(
                wbAccount.Id,
                SyncRunType.Full,
                SyncTrigger.Manual,
                DateTimeOffset.UtcNow,
                CancellationToken.None);
            Assert.NotNull(activeWbRun);
        }

        try
        {
            var run = await OzonTestApi.RunFullSyncAsync(client);

            Assert.Equal("succeeded", run.GetProperty("status").GetString());
            Assert.Equal(12, run.GetProperty("counts").GetProperty("products").GetInt32());
        }
        finally
        {
            if (activeWbRun is not null)
            {
                await using var scope = factory.Services.CreateAsyncScope();
                var syncRunRepository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var tracked = await db.SyncRuns.SingleAsync(candidate => candidate.Id == activeWbRun.Id);
                tracked.Fail("Test cleanup", SyncCounts.Zero, DateTimeOffset.UtcNow);
                await syncRunRepository.SaveAsync(tracked, CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task PostOzonSync_WhenNotConfigured_ReturnsConflict()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        await OzonTestApi.WaitForIdleAsync(client);
        await OzonTestApi.RemoveOzonCredentialsAsync(client);
        try
        {
            using var response = await client.PostAsJsonAsync(
                "/api/v1/sync",
                new { type = "full", marketplace = "ozon" });

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        }
    }

    [Fact]
    public async Task PostOzonSync_UnknownMarketplace_ReturnsBadRequest()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);

        using var postResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full", marketplace = "bogus" });
        using var statusResponse = await client.GetAsync("/api/v1/sync/status?marketplace=bogus");

        Assert.Equal(HttpStatusCode.BadRequest, postResponse.StatusCode);
        Assert.Equal("application/problem+json", postResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, statusResponse.StatusCode);
        Assert.Equal("application/problem+json", statusResponse.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PostOzonSync_WhenStageFails_MarksRunFailedWithPartialCounts()
    {
        using var failingFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Sync:Scheduling:Enabled"] = "false",
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IOzonClient>();
                services.RemoveAll<IOzonCredentialsValidator>();
                services.AddScoped<IOzonClient>(provider =>
                    new FailingOzonClient(provider.GetRequiredService<MockOzonClient>()));
                services.AddScoped<IOzonCredentialsValidator>(provider =>
                    provider.GetRequiredService<IOzonClient>());
            });
        });
        using var client = failingFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        await OzonTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full", marketplace = "ozon" });
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);

        Assert.Equal("failed", run.GetProperty("status").GetString());
        var error = run.GetProperty("error").GetString();
        Assert.Equal("Ozon API request failed with status 503.", error);
        Assert.DoesNotContain(OzonTestApi.ValidMockApiKey, error!, StringComparison.Ordinal);
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("products").GetInt32());
        Assert.Equal(12, counts.GetProperty("prices").GetInt32());
        Assert.Equal(24, counts.GetProperty("stocks").GetInt32());
        Assert.Equal(0, counts.GetProperty("orders").GetInt32());
        Assert.Equal(0, counts.GetProperty("sales").GetInt32());
        Assert.True(run.GetProperty("durationMs").GetInt64() >= 0);
    }

    [Fact]
    public async Task PostOzonSync_WhenOptionalAnalyticsDenied_SkipsStagesAndSucceeds()
    {
        using var restrictedFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Sync:Scheduling:Enabled"] = "false",
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IOzonClient>();
                services.RemoveAll<IOzonCredentialsValidator>();
                services.AddScoped<IOzonClient>(provider =>
                    new FailingOzonClient(
                        provider.GetRequiredService<MockOzonClient>(),
                        failPostings: false,
                        failAnalytics: true));
                services.AddScoped<IOzonCredentialsValidator>(provider =>
                    provider.GetRequiredService<IOzonClient>());
            });
        });
        using var client = restrictedFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        await OzonTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full", marketplace = "ozon" });
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);

        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("products").GetInt32());
        Assert.True(counts.GetProperty("orders").GetInt32() > 0);
        Assert.True(counts.GetProperty("sales").GetInt32() > 0);
        foreach (var stage in new[]
                 {
                     "funnel",
                     "reviews",
                     "questions",
                     "searchQueries",
                     "financeOperations",
                     "supplies",
                     "competitorPrices",
                 })
        {
            Assert.Equal(0, counts.GetProperty(stage).GetInt32());
        }
    }

    [Fact]
    public async Task PostOzonSync_WhenStoredCredentialsAreCorrupted_MarksRunFailedSafely()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        await OzonTestApi.ResetOzonSyncRunsAsync(factory);
        await OzonTestApi.WaitForIdleAsync(client);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Ozon
                && candidate.Name == Account.DefaultName);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE account_credentials
                SET ciphertext = convert_to('v1.AAAA', 'UTF8'),
                    cipher_version = 1,
                    key_id = '',
                    wrapped_dek = ''::bytea
                WHERE account_id = {account.Id}
                """);
        }

        try
        {
            using var startResponse = await client.PostAsJsonAsync(
                "/api/v1/sync",
                new { type = "full", marketplace = "ozon" });
            Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
            using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
            var runId = startBody.RootElement.GetProperty("runId").GetGuid();

            var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);

            Assert.Equal("failed", run.GetProperty("status").GetString());
            Assert.Equal(
                "Ozon credentials cannot be decrypted.",
                run.GetProperty("error").GetString());
        }
        finally
        {
            await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
        }
    }

    private async Task<OzonSyncTotals> LoadTotalsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var account = await db.Accounts.SingleAsync(candidate =>
            candidate.WorkspaceId == workspaceId
            && candidate.Marketplace == Marketplace.Ozon
            && candidate.Name == Account.DefaultName);
        var latestPriceAt = await db.PriceSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id)
            .MaxAsync(snapshot => snapshot.CapturedAt);
        var latestStockAt = await db.StockSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id)
            .MaxAsync(snapshot => snapshot.CapturedAt);

        return new OzonSyncTotals(
            await db.Products.CountAsync(product => product.AccountId == account.Id),
            await db.PriceSnapshots.CountAsync(snapshot => snapshot.AccountId == account.Id),
            await db.StockSnapshots.CountAsync(snapshot => snapshot.AccountId == account.Id),
            await db.Orders.CountAsync(order => order.AccountId == account.Id),
            await db.OrderItems.CountAsync(item => item.AccountId == account.Id),
            await db.OrderItems
                .Where(item => item.AccountId == account.Id)
                .SumAsync(item => item.Quantity),
            await db.Sales.CountAsync(sale => sale.AccountId == account.Id),
            await db.Sales
                .Where(sale => sale.AccountId == account.Id)
                .SumAsync(sale => sale.Quantity),
            await db.PriceSnapshots.CountAsync(snapshot =>
                snapshot.AccountId == account.Id && snapshot.CapturedAt == latestPriceAt),
            await db.StockSnapshots.CountAsync(snapshot =>
                snapshot.AccountId == account.Id && snapshot.CapturedAt == latestStockAt));
    }

    private sealed record OzonSyncTotals(
        int Products,
        int PriceSnapshots,
        int StockSnapshots,
        int Orders,
        int OrderItems,
        int OrderUnits,
        int Sales,
        int SaleUnits,
        int LatestPrices,
        int LatestStocks);

    private sealed class FailingOzonClient(
        MockOzonClient inner,
        bool failPostings = true,
        bool failAnalytics = false) : IOzonClient
    {
        private static OzonApiException AnalyticsDenied()
            => new(403, "Ozon API request failed with status 403.");

        public Task<bool> ValidateCredentialsAsync(
            OzonCredentials credentials,
            CancellationToken cancellationToken)
            => inner.ValidateCredentialsAsync(credentials, cancellationToken);

        public Task<OzonProductsPage> GetProductsAsync(
            OzonCredentials credentials,
            string? lastId,
            int limit,
            CancellationToken cancellationToken)
            => inner.GetProductsAsync(credentials, lastId, limit, cancellationToken);

        public Task<OzonProductInfoPage> GetProductInfoAsync(
            OzonCredentials credentials,
            IReadOnlyList<long> productIds,
            CancellationToken cancellationToken)
            => inner.GetProductInfoAsync(credentials, productIds, cancellationToken);

        public Task<OzonPricesPage> GetPricesAsync(
            OzonCredentials credentials,
            string? cursor,
            int limit,
            CancellationToken cancellationToken)
            => inner.GetPricesAsync(credentials, cursor, limit, cancellationToken);

        public Task<OzonStocksPage> GetStocksAsync(
            OzonCredentials credentials,
            string? cursor,
            int limit,
            CancellationToken cancellationToken)
            => inner.GetStocksAsync(credentials, cursor, limit, cancellationToken);

        public Task<OzonPostingsPage> GetPostingsAsync(
            OzonCredentials credentials,
            OzonPostingType type,
            DateTimeOffset dateFrom,
            DateTimeOffset dateTo,
            string? cursor,
            int limit,
            CancellationToken cancellationToken)
            => failPostings
                ? throw new OzonApiException(503, "Ozon API request failed with status 503.")
                : inner.GetPostingsAsync(
                    credentials,
                    type,
                    dateFrom,
                    dateTo,
                    cursor,
                    limit,
                    cancellationToken);

        public Task<OzonAdStatsPage> GetAdStatsAsync(
            OzonCredentials credentials,
            DateTimeOffset from,
            DateTimeOffset to,
            CancellationToken cancellationToken)
            => inner.GetAdStatsAsync(credentials, from, to, cancellationToken);

        public Task<OzonDataPage<FunnelStatRecord>> GetFunnelAsync(
            OzonCredentials credentials,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => failAnalytics ? throw AnalyticsDenied() : inner.GetFunnelAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<ReviewRecord>> GetReviewsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            CancellationToken cancellationToken)
            => failAnalytics ? throw AnalyticsDenied() : inner.GetReviewsAsync(credentials, fromDate, cancellationToken);

        public Task<OzonDataPage<QuestionRecord>> GetQuestionsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            CancellationToken cancellationToken)
            => failAnalytics ? throw AnalyticsDenied() : inner.GetQuestionsAsync(credentials, fromDate, cancellationToken);

        public Task<OzonDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
            OzonCredentials credentials,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => failAnalytics ? throw AnalyticsDenied() : inner.GetSearchQueriesAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => failAnalytics ? throw AnalyticsDenied() : inner.GetFinanceOperationsAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<SupplyRecord>> GetSuppliesAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => failAnalytics ? throw AnalyticsDenied() : inner.GetSuppliesAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<CompetitorPriceRecord>> GetCompetitorPricesAsync(
            OzonCredentials credentials,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => failAnalytics ? throw AnalyticsDenied() : inner.GetCompetitorPricesAsync(credentials, fromDate, toDate, cancellationToken);
    }
}
