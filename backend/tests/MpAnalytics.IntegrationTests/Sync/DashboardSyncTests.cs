using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Ozon;
using MpAnalytics.Infrastructure.Integrations.Wb;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class DashboardSyncTests(ApiFactory factory)
{
    [Fact]
    public async Task WbFullSync_MapsAdsToProductsAndKeepsUnknownRowsAtCampaignLevelIdempotently()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var campaignId = $"ads-{suffix}";
        var date = new DateOnly(2024, 5, 10);
        var adsRows = new List<WbAdStat>
        {
            new(date, campaignId, "Тестовая кампания", "100001", 100, 10, 100m, 500m, 2),
            new(date, campaignId, "Тестовая кампания", "100001", 10, 1, 1m, 0m, 0),
            new(date, campaignId, "Тестовая кампания", $"unknown-{suffix}", 50, 5, 50m, 200m, 1),
            new(date, campaignId, "Тестовая кампания", null, 20, 2, 10m, 0m, 0),
        };
        using var customFactory = factory.WithWebHostBuilder(builder =>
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
                services.AddScoped<IWbClient>(provider => new CustomAdsWbClient(
                    provider.GetRequiredService<MockWbClient>(),
                    () => Task.FromResult(new WbDataPage<WbAdStat>(
                        adsRows,
                        """[{"test":true}]"""))));
                services.AddScoped<IWbTokenValidator>(provider =>
                    provider.GetRequiredService<IWbClient>());
            });
        });
        using var client = await CreateAuthorizedClientAsync(customFactory);

        var firstRun = await WbTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", firstRun.GetProperty("status").GetString());
        Assert.Equal(4, firstRun.GetProperty("counts").GetProperty("ads").GetInt32());

        var firstRunId = firstRun.GetProperty("id").GetGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Wb
                && candidate.Name == Account.DefaultName);
            var stored = await db.AdStats
                .Where(stat => stat.AccountId == account.Id && stat.CampaignExternalId == campaignId)
                .OrderBy(stat => stat.ProductExternalId)
                .ToListAsync();
            Assert.Equal(2, stored.Count);

            var productRow = Assert.Single(stored, stat => stat.ProductExternalId == "100001");
            Assert.NotNull(productRow.ProductId);
            Assert.Equal(110, productRow.Impressions);
            Assert.Equal(11, productRow.Clicks);
            Assert.Equal(101m, productRow.Spend);
            Assert.Equal(500m, productRow.AttributedRevenue);
            Assert.Equal(2, productRow.Orders);

            var campaignRow = Assert.Single(stored, stat => stat.ProductExternalId == string.Empty);
            Assert.Null(campaignRow.ProductId);
            Assert.Equal(70, campaignRow.Impressions);
            Assert.Equal(7, campaignRow.Clicks);
            Assert.Equal(60m, campaignRow.Spend);
            Assert.Equal(200m, campaignRow.AttributedRevenue);
            Assert.Equal(1, campaignRow.Orders);
            Assert.Equal("Тестовая кампания", campaignRow.CampaignName);

            Assert.True(await db.RawPayloads.AnyAsync(payload =>
                payload.SyncRunId == firstRunId && payload.Endpoint == "wb.ads"));
        }

        var secondRun = await WbTestApi.RunFullSyncAsync(client);
        Assert.Equal("succeeded", secondRun.GetProperty("status").GetString());
        Assert.Equal(4, secondRun.GetProperty("counts").GetProperty("ads").GetInt32());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Wb
                && candidate.Name == Account.DefaultName);
            var stored = await db.AdStats
                .Where(stat => stat.AccountId == account.Id && stat.CampaignExternalId == campaignId)
                .ToListAsync();
            Assert.Equal(2, stored.Count);
            Assert.Equal(110, stored.Single(stat => stat.ProductExternalId == "100001").Impressions);
        }
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task WbFullSync_AdsAccessDenied_SkipsAdsStageAndSucceeds(int statusCode)
    {
        using var customFactory = factory.WithWebHostBuilder(builder =>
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
                services.AddScoped<IWbClient>(provider => new ThrowingAdsWbClient(
                    provider.GetRequiredService<MockWbClient>(),
                    statusCode));
                services.AddScoped<IWbTokenValidator>(provider =>
                    provider.GetRequiredService<IWbClient>());
            });
        });
        using var client = await CreateAuthorizedClientAsync(customFactory);

        var run = await WbTestApi.RunFullSyncAsync(client);

        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        var counts = run.GetProperty("counts");
        Assert.Equal(12, counts.GetProperty("products").GetInt32());
        Assert.Equal(12, counts.GetProperty("prices").GetInt32());
        Assert.Equal(36, counts.GetProperty("stocks").GetInt32());
        Assert.Equal(0, counts.GetProperty("ads").GetInt32());
        var runId = run.GetProperty("id").GetGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.RawPayloads.AnyAsync(payload =>
            payload.SyncRunId == runId && payload.Endpoint == "wb.ads"));
    }

    [Fact]
    public async Task OzonFullSync_WithoutPerformanceKey_SkipsAdsStage()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        await OzonTestApi.WaitForIdleAsync(client);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client, performanceApiKey: null);
        try
        {
            using var startResponse = await client.PostAsJsonAsync(
                "/api/v1/sync",
                new { type = "full", marketplace = "ozon" });
            Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
            using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
            var runId = startBody.RootElement.GetProperty("runId").GetGuid();

            var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId);

            Assert.Equal("succeeded", run.GetProperty("status").GetString());
            Assert.Equal(0, run.GetProperty("counts").GetProperty("ads").GetInt32());
            Assert.Equal(12, run.GetProperty("counts").GetProperty("products").GetInt32());
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.RawPayloads.AnyAsync(payload =>
                payload.SyncRunId == runId && payload.Endpoint == "ozon.ads"));
        }
        finally
        {
            await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(
                client,
                performanceApiKey: OzonTestApi.ValidMockPerformanceApiKey);
        }
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task OzonFullSync_AdsAccessDenied_SkipsAdsStageAndSucceeds(int statusCode)
    {
        using var customFactory = factory.WithWebHostBuilder(builder =>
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
                services.AddScoped<IOzonClient>(provider => new ThrowingAdsOzonClient(
                    provider.GetRequiredService<MockOzonClient>(),
                    statusCode));
                services.AddScoped<IOzonCredentialsValidator>(provider =>
                    provider.GetRequiredService<IOzonClient>());
            });
        });
        using var client = await CreateAuthorizedClientAsync(customFactory);
        await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(
            client,
            performanceApiKey: OzonTestApi.ValidMockPerformanceApiKey);
        await OzonTestApi.WaitForIdleAsync(client);

        var run = await OzonTestApi.RunFullSyncAsync(client);

        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        Assert.Equal(0, run.GetProperty("counts").GetProperty("ads").GetInt32());
        Assert.Equal(12, run.GetProperty("counts").GetProperty("products").GetInt32());
        var runId = run.GetProperty("id").GetGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.RawPayloads.AnyAsync(payload =>
            payload.SyncRunId == runId && payload.Endpoint == "ozon.ads"));
    }

    private static async Task<HttpClient> CreateAuthorizedClientAsync(
        WebApplicationFactory<Program> webFactory)
    {
        var client = webFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private sealed class CustomAdsWbClient(
        MockWbClient inner,
        Func<Task<WbDataPage<WbAdStat>>> adsFactory) : IWbClient
    {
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
            => inner.GetOrdersAsync(token, dateFrom, cancellationToken);

        public Task<WbDataPage<WbSale>> GetSalesAsync(
            string token,
            DateTimeOffset dateFrom,
            CancellationToken cancellationToken)
            => inner.GetSalesAsync(token, dateFrom, cancellationToken);

        public Task<WbDataPage<WbAdStat>> GetAdStatsAsync(
            string token,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => adsFactory();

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

    private sealed class ThrowingAdsWbClient(MockWbClient inner, int statusCode) : IWbClient
    {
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
            => inner.GetOrdersAsync(token, dateFrom, cancellationToken);

        public Task<WbDataPage<WbSale>> GetSalesAsync(
            string token,
            DateTimeOffset dateFrom,
            CancellationToken cancellationToken)
            => inner.GetSalesAsync(token, dateFrom, cancellationToken);

        public Task<WbDataPage<WbAdStat>> GetAdStatsAsync(
            string token,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => throw new WbApiException(statusCode, $"Wildberries API request failed with status {statusCode}.");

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

    private sealed class ThrowingAdsOzonClient(MockOzonClient inner, int statusCode) : IOzonClient
    {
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
            => inner.GetPostingsAsync(credentials, type, dateFrom, dateTo, cursor, limit, cancellationToken);

        public Task<OzonAdStatsPage> GetAdStatsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => throw new OzonApiException(statusCode, $"Ozon API request failed with status {statusCode}.");

        public Task<OzonDataPage<FunnelStatRecord>> GetFunnelAsync(
            OzonCredentials credentials,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => inner.GetFunnelAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<ReviewRecord>> GetReviewsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            CancellationToken cancellationToken)
            => inner.GetReviewsAsync(credentials, fromDate, cancellationToken);

        public Task<OzonDataPage<QuestionRecord>> GetQuestionsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            CancellationToken cancellationToken)
            => inner.GetQuestionsAsync(credentials, fromDate, cancellationToken);

        public Task<OzonDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
            OzonCredentials credentials,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => inner.GetSearchQueriesAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => inner.GetFinanceOperationsAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<SupplyRecord>> GetSuppliesAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => inner.GetSuppliesAsync(credentials, fromDate, toDate, cancellationToken);

        public Task<OzonDataPage<CompetitorPriceRecord>> GetCompetitorPricesAsync(
            OzonCredentials credentials,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
            => inner.GetCompetitorPricesAsync(credentials, fromDate, toDate, cancellationToken);
    }
}
