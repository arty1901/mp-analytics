using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Wb;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class SyncAnalyticsIntegrationTests(ApiFactory factory)
{
    [Fact]
    public async Task WbFullSync_PersistsAnalyticsSourcesIdempotentlyAndDashboardsServeThem()
    {
        using var client = await WbTestApi.CreateAuthorizedClientAsync(factory);
        var firstRun = await WbTestApi.RunFullSyncAsync(client);

        Assert.Equal("succeeded", firstRun.GetProperty("status").GetString());
        var counts = firstRun.GetProperty("counts");
        Assert.True(counts.GetProperty("funnel").GetInt32() > 0);
        Assert.True(counts.GetProperty("reviews").GetInt32() > 0);
        Assert.True(counts.GetProperty("questions").GetInt32() > 0);
        Assert.True(counts.GetProperty("searchQueries").GetInt32() > 0);
        Assert.True(counts.GetProperty("financeOperations").GetInt32() > 0);
        Assert.True(counts.GetProperty("supplies").GetInt32() > 0);
        Assert.Equal(0, counts.GetProperty("competitorPrices").GetInt32());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Wb
                && candidate.Name == Account.DefaultName);
            Assert.True(await db.FunnelDaily.CountAsync(row => row.AccountId == account.Id) > 0);
            var reviews = await db.Reviews
                .Where(row => row.AccountId == account.Id)
                .ToListAsync();
            Assert.NotEmpty(reviews);
            Assert.All(reviews, review =>
            {
                var text = review.Text ?? string.Empty;
                Assert.DoesNotContain("@", text, StringComparison.Ordinal);
                Assert.DoesNotContain("http", text, StringComparison.OrdinalIgnoreCase);
            });
            Assert.True(await db.Questions.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.True(await db.SearchQueriesDaily.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.True(await db.FinanceOperations.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.True(await db.Supplies.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.Equal(0, await db.CompetitorPrices.CountAsync(row => row.AccountId == account.Id));

            var before = await LoadAnalyticsCountsAsync(db, account.Id);
            var secondRun = await WbTestApi.RunFullSyncAsync(client);
            Assert.Equal("succeeded", secondRun.GetProperty("status").GetString());
            var after = await LoadAnalyticsCountsAsync(db, account.Id);
            Assert.Equal(before, after);
        }

        using var statusResponse = await client.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        using var statusDocument = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        var freshness = statusDocument.RootElement.GetProperty("freshness").Clone();
        foreach (var property in new[]
                 {
                     "funnelSyncedAt",
                     "reviewsSyncedAt",
                     "questionsSyncedAt",
                     "searchQueriesSyncedAt",
                     "financeSyncedAt",
                     "suppliesSyncedAt",
                 })
        {
            Assert.Equal(JsonValueKind.String, freshness.GetProperty(property).ValueKind);
        }

        Assert.Equal(JsonValueKind.Null, freshness.GetProperty("competitorPricesSyncedAt").ValueKind);

        var today = MoscowTime.Today(DateTimeOffset.UtcNow);
        var from = today.AddDays(-29);
        var period = $"from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}";

        using var funnelResponse = await client.GetAsync(
            $"/api/v1/dashboard/funnel?marketplace=wb&{period}");
        Assert.Equal(HttpStatusCode.OK, funnelResponse.StatusCode);
        using var funnelDocument = JsonDocument.Parse(await funnelResponse.Content.ReadAsStringAsync());
        var funnel = funnelDocument.RootElement.Clone();
        Assert.True(funnel.GetProperty("current").GetProperty("views").GetInt32() > 0);
        Assert.True(funnel.GetProperty("bySku").GetArrayLength() > 0);

        using var reviewsResponse = await client.GetAsync(
            $"/api/v1/dashboard/reviews?marketplace=wb&{period}");
        Assert.Equal(HttpStatusCode.OK, reviewsResponse.StatusCode);
        using var reviewsDocument = JsonDocument.Parse(await reviewsResponse.Content.ReadAsStringAsync());
        var reviewsRoot = reviewsDocument.RootElement.Clone();
        Assert.True(reviewsRoot.GetProperty("current").GetProperty("reviewCount").GetInt32() > 0);
        var samples = reviewsRoot.GetProperty("recentSamples").EnumerateArray().ToList();
        Assert.NotEmpty(samples);
        Assert.All(samples, sample =>
            Assert.DoesNotContain("@", sample.GetProperty("snippet").GetString() ?? string.Empty, StringComparison.Ordinal));

        using var searchResponse = await client.GetAsync(
            $"/api/v1/dashboard/search?marketplace=wb&{period}");
        Assert.Equal(HttpStatusCode.OK, searchResponse.StatusCode);
        using var searchDocument = JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync());
        var search = searchDocument.RootElement.Clone();
        Assert.True(search.GetProperty("current").GetProperty("impressions").GetInt32() > 0);
        Assert.True(search.GetProperty("topQueries").GetArrayLength() > 0);

        using var financeResponse = await client.GetAsync(
            $"/api/v1/dashboard/finance?marketplace=wb&{period}");
        Assert.Equal(HttpStatusCode.OK, financeResponse.StatusCode);
        using var financeDocument = JsonDocument.Parse(await financeResponse.Content.ReadAsStringAsync());
        var finance = financeDocument.RootElement.Clone();
        Assert.True(finance.GetProperty("current").GetProperty("operationsCount").GetInt32() > 0);
        Assert.True(finance.GetProperty("current").GetProperty("revenue").GetDecimal() > 0m);
        Assert.True(finance.GetProperty("bySku").GetArrayLength() > 0);

        using var suppliesResponse = await client.GetAsync(
            $"/api/v1/dashboard/supplies?marketplace=wb&{period}");
        Assert.Equal(HttpStatusCode.OK, suppliesResponse.StatusCode);
        using var suppliesDocument = JsonDocument.Parse(await suppliesResponse.Content.ReadAsStringAsync());
        Assert.True(suppliesDocument.RootElement.GetProperty("current").GetProperty("supplyCount").GetInt32() > 0);

        using var pricesResponse = await client.GetAsync(
            $"/api/v1/dashboard/prices?marketplace=wb&{period}");
        Assert.Equal(HttpStatusCode.OK, pricesResponse.StatusCode);
        using var pricesDocument = JsonDocument.Parse(await pricesResponse.Content.ReadAsStringAsync());
        var prices = pricesDocument.RootElement.Clone();
        Assert.False(prices.GetProperty("competitorDataAvailable").GetBoolean());
        Assert.True(prices.GetProperty("totals").GetProperty("productsCount").GetInt32() > 0);
        Assert.Empty(prices.GetProperty("competitors").EnumerateArray());
    }

    [Fact]
    public async Task OzonFullSync_PersistsAnalyticsAndCompetitorPricesForDashboards()
    {
        using var client = await OzonTestApi.CreateAuthorizedClientAsync(factory);
        var run = await OzonTestApi.RunFullSyncAsync(client);

        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        var counts = run.GetProperty("counts");
        Assert.True(counts.GetProperty("funnel").GetInt32() > 0);
        Assert.True(counts.GetProperty("reviews").GetInt32() > 0);
        Assert.True(counts.GetProperty("questions").GetInt32() > 0);
        Assert.True(counts.GetProperty("searchQueries").GetInt32() > 0);
        Assert.True(counts.GetProperty("financeOperations").GetInt32() > 0);
        Assert.True(counts.GetProperty("supplies").GetInt32() > 0);
        Assert.True(counts.GetProperty("competitorPrices").GetInt32() > 0);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Ozon
                && candidate.Name == Account.DefaultName);
            Assert.True(await db.CompetitorPrices.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.True(await db.FunnelDaily.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.True(await db.Reviews.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.True(await db.FinanceOperations.CountAsync(row => row.AccountId == account.Id) > 0);
            Assert.True(await db.Supplies.CountAsync(row => row.AccountId == account.Id) > 0);
        }

        using var statusResponse = await client.GetAsync("/api/v1/sync/status?marketplace=ozon");
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        using var statusDocument = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        Assert.Equal(
            JsonValueKind.String,
            statusDocument.RootElement.GetProperty("freshness").GetProperty("competitorPricesSyncedAt").ValueKind);

        var today = MoscowTime.Today(DateTimeOffset.UtcNow);
        var from = today.AddDays(-29);
        var period = $"from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}&marketplace=ozon";

        using var pricesResponse = await client.GetAsync($"/api/v1/dashboard/prices?{period}");
        Assert.Equal(HttpStatusCode.OK, pricesResponse.StatusCode);
        using var pricesDocument = JsonDocument.Parse(await pricesResponse.Content.ReadAsStringAsync());
        var prices = pricesDocument.RootElement.Clone();
        Assert.True(prices.GetProperty("competitorDataAvailable").GetBoolean());
        var productRows = prices.GetProperty("products").EnumerateArray().ToList();
        Assert.NotEmpty(productRows);
        Assert.Contains(productRows, row =>
            row.GetProperty("competitorCount").GetInt32() > 0
            && row.GetProperty("status").GetString() != "no_data");
        Assert.NotEmpty(prices.GetProperty("competitors").EnumerateArray());

        using var financeResponse = await client.GetAsync($"/api/v1/dashboard/finance?{period}");
        Assert.Equal(HttpStatusCode.OK, financeResponse.StatusCode);
        using var financeDocument = JsonDocument.Parse(await financeResponse.Content.ReadAsStringAsync());
        var finance = financeDocument.RootElement.Clone();
        Assert.True(finance.GetProperty("current").GetProperty("operationsCount").GetInt32() > 0);
        Assert.True(finance.GetProperty("current").GetProperty("revenue").GetDecimal() > 0m);
    }

    [Fact]
    public async Task WbFullSync_WhenOptionalSourcesForbiddenOrMissing_SkipsThemWithWarning()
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
                services.RemoveAll<IWbClient>();
                services.RemoveAll<IWbTokenValidator>();
                services.AddScoped<IWbClient>(provider =>
                    new RestrictedWbClient(provider.GetRequiredService<TimeProvider>()));
                services.AddScoped<IWbTokenValidator>(provider =>
                    provider.GetRequiredService<IWbClient>());
            });
        });
        using var client = restrictedFactory.CreateClient();
        var accessToken = await WbTestApi.SignInAsDevAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        await WbTestApi.EnsureWbTokenConfiguredAsync(client);
        await WbTestApi.WaitForIdleAsync(client);
        using var startResponse = await client.PostAsJsonAsync("/api/v1/sync", new { type = "full" });
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
        using var startDocument = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var runId = startDocument.RootElement.GetProperty("runId").GetGuid();

        var run = await WbTestApi.WaitForRunCompletionAsync(client, runId);

        Assert.Equal("succeeded", run.GetProperty("status").GetString());
        var counts = run.GetProperty("counts");
        Assert.Equal(0, counts.GetProperty("reviews").GetInt32());
        Assert.Equal(0, counts.GetProperty("questions").GetInt32());
        Assert.Equal(0, counts.GetProperty("supplies").GetInt32());
        Assert.True(counts.GetProperty("funnel").GetInt32() > 0);
        Assert.True(counts.GetProperty("financeOperations").GetInt32() > 0);
    }

    private static async Task<AnalyticsCounts> LoadAnalyticsCountsAsync(
        AppDbContext db,
        Guid accountId)
        => new(
            await db.FunnelDaily.CountAsync(row => row.AccountId == accountId),
            await db.Reviews.CountAsync(row => row.AccountId == accountId),
            await db.Questions.CountAsync(row => row.AccountId == accountId),
            await db.SearchQueriesDaily.CountAsync(row => row.AccountId == accountId),
            await db.FinanceOperations.CountAsync(row => row.AccountId == accountId),
            await db.Supplies.CountAsync(row => row.AccountId == accountId),
            await db.CompetitorPrices.CountAsync(row => row.AccountId == accountId));

    private sealed record AnalyticsCounts(
        int Funnel,
        int Reviews,
        int Questions,
        int SearchQueries,
        int FinanceOperations,
        int Supplies,
        int CompetitorPrices);

    private sealed class RestrictedWbClient(TimeProvider timeProvider) : IWbClient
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
            => inner.GetOrdersAsync(token, dateFrom, cancellationToken);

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
            => throw new WbApiException(403, "Forbidden");

        public Task<WbDataPage<QuestionRecord>> GetQuestionsAsync(
            string token,
            DateTimeOffset fromDate,
            CancellationToken cancellationToken)
            => throw new WbApiException(401, "Unauthorized");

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
            => throw new WbApiException(404, "Not found");
    }
}
