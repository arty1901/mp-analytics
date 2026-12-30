using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Infrastructure.Integrations.Ozon;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.IntegrationTests.Ozon;
using MpAnalytics.IntegrationTests.Wb;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class OzonPostingsPagingTests(ApiFactory factory)
{
    [Fact]
    public async Task PostOzonSync_PersistsPostingsPageBeforeFetchingNextPage()
    {
        var postingNumber = $"PAGE-{Guid.NewGuid():N}";
        const long productId = 300001;
        var itemExternalId = $"{postingNumber}:{productId}";
        Guid? runId = null;

        using var pagedFactory = factory.WithWebHostBuilder(builder =>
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
                var provider = services.BuildServiceProvider();
                var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
                services.AddScoped<IOzonClient>(sp => new PagedPostingsOzonClient(
                    sp.GetRequiredService<MockOzonClient>(),
                    scopeFactory,
                    postingNumber,
                    productId));
                services.AddScoped<IOzonCredentialsValidator>(sp =>
                    sp.GetRequiredService<IOzonClient>());
            });
        });

        try
        {
            using var client = pagedFactory.CreateClient();
            var accessToken = await WbTestApi.SignInAsDevAsync(client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            await OzonTestApi.EnsureOzonCredentialsConfiguredAsync(client);
            await OzonTestApi.WaitForIdleAsync(client);

            using var startResponse = await client.PostAsJsonAsync(
                "/api/v1/sync",
                new { type = "orders_stocks", marketplace = "ozon" });
            Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);
            using var startBody = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
            runId = startBody.RootElement.GetProperty("runId").GetGuid();

            var run = await OzonTestApi.WaitForRunCompletionAsync(client, runId.Value);

            Assert.Equal("succeeded", run.GetProperty("status").GetString());
            Assert.Equal(1, run.GetProperty("counts").GetProperty("orders").GetInt32());
            Assert.Equal(1, run.GetProperty("counts").GetProperty("sales").GetInt32());
        }
        finally
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Sales
                .Where(sale => sale.ExternalId == itemExternalId)
                .ExecuteDeleteAsync();
            var orderIds = await db.Orders
                .Where(order => order.ExternalId == postingNumber)
                .Select(order => order.Id)
                .ToListAsync();
            await db.OrderItems
                .Where(item => orderIds.Contains(item.OrderId) || item.ExternalId == itemExternalId)
                .ExecuteDeleteAsync();
            await db.Orders
                .Where(order => order.ExternalId == postingNumber)
                .ExecuteDeleteAsync();
            if (runId is { } id)
            {
                await db.RawPayloads
                    .Where(payload => payload.SyncRunId == id)
                    .ExecuteDeleteAsync();
            }
        }
    }

    private sealed class PagedPostingsOzonClient(
        MockOzonClient inner,
        IServiceScopeFactory scopeFactory,
        string postingNumber,
        long productId) : IOzonClient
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

        public Task<OzonAdStatsPage> GetAdStatsAsync(
            OzonCredentials credentials,
            DateTimeOffset fromDate,
            DateTimeOffset toDate,
            CancellationToken cancellationToken)
            => inner.GetAdStatsAsync(credentials, fromDate, toDate, cancellationToken);

        public async Task<OzonPostingsPage> GetPostingsAsync(
            OzonCredentials credentials,
            OzonPostingType type,
            DateTimeOffset dateFrom,
            DateTimeOffset dateTo,
            string? cursor,
            int limit,
            CancellationToken cancellationToken)
        {
            if (type != OzonPostingType.Fbo || (cursor is not null && cursor != "1"))
            {
                return new OzonPostingsPage([], HasMore: false, NextCursor: null, "{}");
            }

            if (cursor is null)
            {
                var posting = new OzonPosting(
                    postingNumber,
                    "delivered",
                    dateFrom.AddMinutes(5),
                    dateFrom.AddMinutes(10),
                    dateFrom.AddMinutes(15),
                    [
                        new OzonPostingItem(
                            productId,
                            "TSH-BASIC-01",
                            Sku: null,
                            Name: "Paged posting",
                            Quantity: 1,
                            Price: 100m),
                    ]);
                return new OzonPostingsPage([posting], HasMore: true, NextCursor: "1", "{}");
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var itemExternalId = $"{postingNumber}:{productId}";
            var orderPersisted = await db.OrderItems
                .AsNoTracking()
                .AnyAsync(item => item.ExternalId == itemExternalId, cancellationToken);
            var salePersisted = await db.Sales
                .AsNoTracking()
                .AnyAsync(sale => sale.ExternalId == itemExternalId, cancellationToken);
            if (!orderPersisted || !salePersisted)
            {
                throw new OzonApiException(500, "Postings page was not persisted before the next page request.");
            }

            return new OzonPostingsPage([], HasMore: false, NextCursor: null, "{}");
        }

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
