using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Api.Sync;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Wb;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Integrations.Wb;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SyncEndpointsTests(ApiFactory factory)
{
    [Fact]
    public async Task PostSync_Full_RunsInMockModeAndStores30DaysOfWbData()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full" });

        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();
        Assert.Equal("full", startBody.RootElement.GetProperty("type").GetString());
        Assert.Equal("running", startBody.RootElement.GetProperty("status").GetString());
        Assert.True(startBody.RootElement.TryGetProperty("startedAt", out _));

        var run = await WbTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        Assert.Equal("full", run.GetProperty("type").GetString());
        Assert.Equal("manual", run.GetProperty("trigger").GetString());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("error").ValueKind);
        Assert.True(run.TryGetProperty("finishedAt", out var finishedAt)
            && finishedAt.ValueKind == JsonValueKind.String);
        Assert.True(run.GetProperty("durationMs").GetInt64() >= 0);
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("products").GetInt32());
        Assert.Equal(12, counts.GetProperty("prices").GetInt32());
        Assert.Equal(36, counts.GetProperty("stocks").GetInt32());
        Assert.Equal(270, counts.GetProperty("ads").GetInt32());
        Assert.True(counts.GetProperty("orders").GetInt32() >= 0);
        Assert.True(counts.GetProperty("sales").GetInt32() >= 0);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var account = await db.Accounts.SingleAsync(candidate =>
            candidate.WorkspaceId == workspaceId
            && candidate.Marketplace == Marketplace.Wb
            && candidate.Name == Account.DefaultName);
        Assert.Equal(12, await db.Products.CountAsync(product =>
            product.AccountId == account.Id && product.Marketplace == Marketplace.Wb));

        var product = await db.Products.SingleAsync(candidate =>
            candidate.AccountId == account.Id && candidate.ExternalId == "100001");
        Assert.Equal("TSH-BASIC-01", product.VendorCode);
        Assert.Equal("Футболка Oversize Basic", product.Title);
        Assert.Equal("Vladawa", product.Brand);
        Assert.Equal("Футболки", product.Category);
        Assert.Contains("2000000000001", product.Barcodes);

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
        Assert.Equal(36, latestStocks.Count);
        Assert.Equal(3, latestStocks.Select(snapshot => snapshot.WarehouseName).Distinct().Count());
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
        var wbAds = await db.AdStats
            .Where(stat => stat.AccountId == account.Id)
            .ToListAsync();
        Assert.Equal(270, wbAds.Count);
        Assert.Equal(30, wbAds.Select(stat => stat.StatDate).Distinct().Count());
        Assert.Equal(3, wbAds.Select(stat => stat.CampaignExternalId).Distinct().Count());
        Assert.All(wbAds, stat => Assert.NotNull(stat.ProductId));
        Assert.All(wbAds, stat => Assert.False(string.IsNullOrWhiteSpace(stat.CampaignName)));

        var orderCount = await db.Orders.CountAsync(order => order.AccountId == account.Id);
        var orderItemCount = await db.OrderItems.CountAsync(item => item.AccountId == account.Id);
        Assert.True(orderCount > 100);
        Assert.Equal(orderCount, orderItemCount);
        var orders = await db.Orders.Where(order => order.AccountId == account.Id).ToListAsync();
        Assert.True(orders.Max(order => order.OrderedAt) - orders.Min(order => order.OrderedAt) > TimeSpan.FromDays(25));
        Assert.True(orders.Min(order => order.OrderedAt) >= DateTimeOffset.UtcNow.AddDays(-31));
        Assert.True(await db.OrderItems.AnyAsync(item =>
            item.AccountId == account.Id && item.IsCanceled && item.CanceledAt != null));
        Assert.False(await db.OrderItems.AnyAsync(item =>
            item.AccountId == account.Id && item.Quantity != 1));

        var sampleOrder = orders[0];
        var sampleItems = await db.OrderItems
            .Where(item => item.OrderId == sampleOrder.Id)
            .ToListAsync();
        Assert.NotEmpty(sampleItems);
        Assert.Equal(sampleItems.Sum(item => item.TotalPrice), sampleOrder.TotalPrice);
        Assert.Equal(sampleItems.Min(item => item.OrderedAt), sampleOrder.OrderedAt);
        Assert.Equal(sampleItems.Max(item => item.LastChangeAt), sampleOrder.LastChangeAt);

        Assert.True(await db.Sales.CountAsync(sale => sale.AccountId == account.Id) > 50);
        var storno = await db.Sales.FirstAsync(sale =>
            sale.AccountId == account.Id && sale.IsStorno);
        Assert.StartsWith("R-", storno.ExternalId, StringComparison.Ordinal);
        Assert.True(storno.ForPay < 0);
        Assert.Equal(-1, storno.Quantity);
        var sale = await db.Sales.FirstAsync(row =>
            row.AccountId == account.Id && !row.IsStorno);
        Assert.StartsWith("S-", sale.ExternalId, StringComparison.Ordinal);
        Assert.True(sale.ForPay > 0);
        Assert.Equal(1, sale.Quantity);

        var rawPayloads = await db.RawPayloads
            .Where(payload => payload.SyncRunId == runId)
            .ToListAsync();
        Assert.NotEmpty(rawPayloads);
        var endpoints = rawPayloads.Select(payload => payload.Endpoint).Distinct().ToArray();
        Assert.Contains("wb.cards", endpoints);
        Assert.Contains("wb.prices", endpoints);
        Assert.Contains("wb.ads", endpoints);
        Assert.Contains("wb.stocks", endpoints);
        Assert.Contains("wb.orders", endpoints);
        Assert.Contains("wb.sales", endpoints);
        Assert.All(rawPayloads, payload =>
        {
            Assert.Equal(account.Id, payload.AccountId);
            Assert.Equal(TimeSpan.FromDays(90), payload.ExpiresAt - payload.FetchedAt);
            using var parsed = JsonDocument.Parse(payload.Payload);
            Assert.True(parsed.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array);
        });

        using var statusResponse = await client.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        var statusContent = await statusResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(WbTestApi.ValidMockToken, statusContent, StringComparison.Ordinal);
        using var statusBody = JsonDocument.Parse(statusContent);
        var status = statusBody.RootElement;
        Assert.Equal(JsonValueKind.Null, status.GetProperty("activeRun").ValueKind);
        Assert.Equal(runId, status.GetProperty("latestRun").GetProperty("id").GetGuid());
        Assert.Equal(runId, status.GetProperty("lastSuccessfulFull").GetProperty("id").GetGuid());
        Assert.True(status.GetProperty("account").GetProperty("hasCredentials").GetBoolean());
        Assert.True(status.GetProperty("account").GetProperty("isActive").GetBoolean());
        var freshness = status.GetProperty("freshness");
        foreach (var property in freshness.EnumerateObject())
        {
            if (property.Name == "competitorPricesSyncedAt")
            {
                Assert.Equal(JsonValueKind.Null, property.Value.ValueKind);
                continue;
            }

            Assert.Equal(JsonValueKind.String, property.Value.ValueKind);
        }
    }

    [Fact]
    public async Task PostSync_SecondFullRun_IsIdempotent()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        var firstRun = await WbTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", firstRun.GetProperty("status").GetString());
        var firstTotals = await LoadTotalsAsync();

        var secondRun = await WbTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", secondRun.GetProperty("status").GetString());
        var secondCounts = secondRun.GetProperty("counts");
        Assert.Equal(12, secondCounts.GetProperty("products").GetInt32());
        Assert.Equal(12, secondCounts.GetProperty("prices").GetInt32());
        Assert.Equal(36, secondCounts.GetProperty("stocks").GetInt32());
        Assert.Equal(270, secondCounts.GetProperty("ads").GetInt32());
        var secondTotals = await LoadTotalsAsync();

        Assert.Equal(firstTotals.Products, secondTotals.Products);
        Assert.Equal(firstTotals.Orders, secondTotals.Orders);
        Assert.Equal(firstTotals.OrderItems, secondTotals.OrderItems);
        Assert.Equal(firstTotals.Sales, secondTotals.Sales);
        Assert.Equal(firstTotals.PriceSnapshots + 12, secondTotals.PriceSnapshots);
        Assert.Equal(firstTotals.StockSnapshots + 36, secondTotals.StockSnapshots);
        Assert.True(
            firstRun.GetProperty("startedAt").GetDateTimeOffset()
                < secondRun.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(12, secondTotals.LatestPrices);
        Assert.Equal(36, secondTotals.LatestStocks);
    }

    [Fact]
    public async Task PostSync_OrdersStocks_SkipsCatalogAndPrices()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "orders_stocks" });
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        Assert.Equal("orders_stocks", startBody.RootElement.GetProperty("type").GetString());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await WbTestApi.WaitForRunCompletionAsync(client, runId);
        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        var counts = run.GetProperty("counts");
        Assert.Equal(0, counts.GetProperty("products").GetInt32());
        Assert.Equal(0, counts.GetProperty("prices").GetInt32());
        Assert.Equal(36, counts.GetProperty("stocks").GetInt32());

        using var statusResponse = await client.GetAsync("/api/v1/sync/status");
        using var statusBody = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        Assert.Equal(
            runId,
            statusBody.RootElement.GetProperty("lastSuccessfulOrdersStocks").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task PostSync_WhenRunAlreadyActive_ReturnsConflictWithActiveRunId()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        Guid activeRunId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
            var accountRepository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
            var syncRunRepository = scope.ServiceProvider.GetRequiredService<ISyncRunRepository>();
            var account = await accountRepository.FindDefaultAsync(Marketplace.Wb, CancellationToken.None);
            Assert.NotNull(account);
            var activeRun = await syncRunRepository.TryStartAsync(
                account.Id,
                SyncRunType.Full,
                SyncTrigger.Manual,
                DateTimeOffset.UtcNow,
                CancellationToken.None);
            Assert.NotNull(activeRun);
            activeRunId = activeRun.Id;

            try
            {
                using var response = await client.PostAsJsonAsync(
                    "/api/v1/sync",
                    new { type = "full" });

                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Assert.Equal(409, body.RootElement.GetProperty("status").GetInt32());
                Assert.Equal(activeRunId, body.RootElement.GetProperty("runId").GetGuid());
            }
            finally
            {
                activeRun.Fail("Test cleanup", SyncCounts.Zero, DateTimeOffset.UtcNow);
                await syncRunRepository.SaveAsync(activeRun, CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task PostSync_WhenWbNotConfigured_ReturnsConflict()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.WaitForIdleAsync(client);
        await WbTestApi.RemoveWbTokenAsync(client);
        try
        {
            using var response = await client.PostAsJsonAsync(
                "/api/v1/sync",
                new { type = "full" });

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        }
    }

    [Fact]
    public async Task PostSync_WhenQueueUnavailable_Returns503AndFailsRun()
    {
        using var rejectingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var dispatcher = new SyncRunDispatcher(capacityPerMarketplace: 1);
                dispatcher.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                services.RemoveAll<SyncRunDispatcher>();
                services.AddSingleton(dispatcher);
            }));
        using var client = rejectingFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        using var response = await client.PostAsJsonAsync("/api/v1/sync", new { type = "full" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Очередь синхронизации недоступна", body.RootElement.GetProperty("title").GetString());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var run = await db.SyncRuns
            .AsNoTracking()
            .Where(candidate => candidate.ErrorMessage == SyncRun.QueueUnavailableFailureMessage)
            .OrderByDescending(candidate => candidate.StartedAt)
            .FirstOrDefaultAsync();
        Assert.NotNull(run);
        Assert.Equal(SyncRunStatus.Failed, run.Status);
        Assert.NotNull(run.FinishedAt);
        await db.SyncRuns.Where(candidate => candidate.Id == run.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task PostSync_UnknownType_ReturnsBadRequest()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);

        using var response = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "bogus" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task SyncEndpoints_WithoutToken_ReturnUnauthorized()
    {
        using var client = factory.CreateClient();

        using var postResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full" });
        using var statusResponse = await client.GetAsync("/api/v1/sync/status");

        Assert.Equal(HttpStatusCode.Unauthorized, postResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, statusResponse.StatusCode);
        Assert.Equal(
            "application/problem+json",
            statusResponse.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PostSync_WhenStageFails_MarksRunFailedWithPartialCounts()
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
                services.RemoveAll<IWbClient>();
                services.RemoveAll<IWbTokenValidator>();
                services.AddScoped<IWbClient>(provider =>
                    new FailingWbClient(provider.GetRequiredService<TimeProvider>()));
                services.AddScoped<IWbTokenValidator>(provider =>
                    provider.GetRequiredService<IWbClient>());
            });
        });
        using var client = failingFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/sync",
            new { type = "full" });
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var runId = startBody.RootElement.GetProperty("runId").GetGuid();

        var run = await WbTestApi.WaitForRunCompletionAsync(client, runId);

        Assert.Equal("failed", run.GetProperty("status").GetString());
        var error = run.GetProperty("error").GetString();
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.DoesNotContain(WbTestApi.ValidMockToken, error, StringComparison.Ordinal);
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("products").GetInt32());
        Assert.Equal(12, counts.GetProperty("prices").GetInt32());
        Assert.Equal(36, counts.GetProperty("stocks").GetInt32());
        Assert.Equal(0, counts.GetProperty("orders").GetInt32());
        Assert.Equal(0, counts.GetProperty("sales").GetInt32());
        Assert.True(run.GetProperty("durationMs").GetInt64() >= 0);
    }

    [Fact]
    public async Task PostSync_WhenStoredCredentialsAreCorrupted_MarksRunFailedSafely()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Wb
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
                new { type = "full" });
            Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
            using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
            var runId = startBody.RootElement.GetProperty("runId").GetGuid();

            var run = await WbTestApi.WaitForRunCompletionAsync(client, runId);

            Assert.Equal("failed", run.GetProperty("status").GetString());
            Assert.Equal(
                "WB credentials cannot be decrypted.",
                run.GetProperty("error").GetString());
        }
        finally
        {
            await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        }
    }

    private async Task<SyncTotals> LoadTotalsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
        var account = await db.Accounts.SingleAsync(candidate =>
            candidate.WorkspaceId == workspaceId
            && candidate.Marketplace == Marketplace.Wb
            && candidate.Name == Account.DefaultName);
        var latestPriceAt = await db.PriceSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id)
            .MaxAsync(snapshot => snapshot.CapturedAt);
        var latestStockAt = await db.StockSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id)
            .MaxAsync(snapshot => snapshot.CapturedAt);

        return new SyncTotals(
            await db.Products.CountAsync(product => product.AccountId == account.Id),
            await db.PriceSnapshots.CountAsync(snapshot => snapshot.AccountId == account.Id),
            await db.StockSnapshots.CountAsync(snapshot => snapshot.AccountId == account.Id),
            await db.Orders.CountAsync(order => order.AccountId == account.Id),
            await db.OrderItems.CountAsync(item => item.AccountId == account.Id),
            await db.Sales.CountAsync(sale => sale.AccountId == account.Id),
            await db.PriceSnapshots.CountAsync(snapshot =>
                snapshot.AccountId == account.Id && snapshot.CapturedAt == latestPriceAt),
            await db.StockSnapshots.CountAsync(snapshot =>
                snapshot.AccountId == account.Id && snapshot.CapturedAt == latestStockAt));
    }

    private sealed class FailingWbClient(TimeProvider timeProvider) : IWbClient
    {
        private readonly MockWbClient inner = new(timeProvider);

        public Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken)
            => inner.ValidateTokenAsync(token, cancellationToken);

        public Task<WbCardsPage> GetCardsAsync(
            string token,
            WbCardsCursor? cursor,
            int limit,
            CancellationToken cancellationToken)
            => inner.GetCardsAsync(token, cursor, limit, cancellationToken);

        public Task<WbPricesPage> GetPricesAsync(
            string token,
            int offset,
            int limit,
            CancellationToken cancellationToken)
            => inner.GetPricesAsync(token, offset, limit, cancellationToken);

        public Task<WbDataPage<WbStock>> GetStocksAsync(
            string token,
            DateTimeOffset dateFrom,
            CancellationToken cancellationToken)
            => inner.GetStocksAsync(token, dateFrom, cancellationToken);

        public Task<WbDataPage<WbOrder>> GetOrdersAsync(
            string token,
            DateTimeOffset dateFrom,
            CancellationToken cancellationToken)
            => throw new WbApiException(503, "Wildberries API request failed with status 503.");

        public Task<WbDataPage<WbSale>> GetSalesAsync(
            string token,
            DateTimeOffset dateFrom,
            CancellationToken cancellationToken)
            => inner.GetSalesAsync(token, dateFrom, cancellationToken);

        public Task<WbDataPage<WbAdStat>> GetAdStatsAsync(
            string token,
            DateTimeOffset from,
            DateTimeOffset to,
            CancellationToken cancellationToken)
            => inner.GetAdStatsAsync(token, from, to, cancellationToken);

        public Task<WbDataPage<FunnelStatRecord>> GetFunnelAsync(
            string token,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => inner.GetFunnelAsync(token, fromDate, toDate, cancellationToken);

        public Task<WbDataPage<ReviewRecord>> GetReviewsAsync(
            string token,
            DateTimeOffset fromDate,
            CancellationToken cancellationToken)
            => inner.GetReviewsAsync(token, fromDate, cancellationToken);

        public Task<WbDataPage<QuestionRecord>> GetQuestionsAsync(
            string token,
            DateTimeOffset fromDate,
            CancellationToken cancellationToken)
            => inner.GetQuestionsAsync(token, fromDate, cancellationToken);

        public Task<WbDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
            string token,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => inner.GetSearchQueriesAsync(token, fromDate, toDate, cancellationToken);

        public Task<WbDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
            string token,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => inner.GetFinanceOperationsAsync(token, fromDate, toDate, cancellationToken);

        public Task<WbDataPage<SupplyRecord>> GetSuppliesAsync(
            string token,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => inner.GetSuppliesAsync(token, fromDate, toDate, cancellationToken);
    }

    private sealed record SyncTotals(
        int Products,
        int PriceSnapshots,
        int StockSnapshots,
        int Orders,
        int OrderItems,
        int Sales,
        int LatestPrices,
        int LatestStocks);
}
