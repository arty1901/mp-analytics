using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Common;

namespace MpAnalytics.Infrastructure.Integrations.Wb;

public sealed class LiveWbClient(
    HttpClient httpClient,
    IWbRateLimiter rateLimiter,
    IOptions<WbOptions> options,
    TimeProvider timeProvider,
    ILogger<LiveWbClient> logger) : IWbClient
{
    private WbOptions Options => options.Value;

    public async Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(
                HttpMethod.Get,
                BuildUri(Options.CommonBaseUrl, "/ping"),
                token,
                jsonBody: null,
                rateLimitedMethod: null,
                cancellationToken);
            return true;
        }
        catch (WbApiException exception) when (exception.StatusCode is 401 or 403)
        {
            return false;
        }
    }

    public async Task<WbCardsPage> GetCardsAsync(
        string token,
        WbCardsCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var cursorNode = new JsonObject { ["limit"] = limit };
        if (cursor is not null)
        {
            cursorNode["updatedAt"] = cursor.UpdatedAt;
            cursorNode["nmID"] = cursor.NmId;
        }

        var requestBody = new JsonObject
        {
            ["settings"] = new JsonObject
            {
                ["cursor"] = cursorNode,
                ["filter"] = new JsonObject { ["withPhoto"] = -1 },
            },
        }.ToJsonString();

        var body = await SendAsync(
            HttpMethod.Post,
            BuildUri(Options.ContentBaseUrl, "/content/v2/get/cards/list"),
            token,
            requestBody,
            WbRateLimitedMethod.Cards,
            cancellationToken);
        return WbJsonParser.ParseCards(body, limit);
    }

    public async Task<WbPricesPage> GetPricesAsync(
        string token,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"limit={limit}&offset={offset}");
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.PricesBaseUrl, "/api/v2/list/goods/filter", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Prices,
            cancellationToken);
        return WbJsonParser.ParsePrices(body, offset, limit);
    }

    public async Task<WbDataPage<WbStock>> GetStocksAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken)
    {
        const int pageSize = 250000;
        _ = dateFrom;
        var items = new List<WbStock>();
        var pages = new List<string>();
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var body = await SendAsync(
                HttpMethod.Post,
                BuildUri(Options.AnalyticsBaseUrl, "/api/analytics/v1/stocks-report/wb-warehouses"),
                token,
                new JsonObject
                {
                    ["limit"] = pageSize,
                    ["offset"] = items.Count,
                }.ToJsonString(),
                WbRateLimitedMethod.Stocks,
                cancellationToken);
            pages.Add(body);
            var pageItems = WbJsonParser.ParseStocksReport(body);
            items.AddRange(pageItems);
            if (pageItems.Count < pageSize)
            {
                break;
            }
        }

        return new WbDataPage<WbStock>(items, CombinePages(pages));
    }

    public async Task<WbDataPage<WbOrder>> GetOrdersAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken)
    {
        var query = $"dateFrom={Uri.EscapeDataString(FormatDateFrom(dateFrom))}&flag=0";
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/supplier/orders", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Orders,
            cancellationToken);
        return new WbDataPage<WbOrder>(WbJsonParser.ParseOrders(body), body);
    }

    public async Task<WbDataPage<WbSale>> GetSalesAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken)
    {
        var query = $"dateFrom={Uri.EscapeDataString(FormatDateFrom(dateFrom))}&flag=0";
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/supplier/sales", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Sales,
            cancellationToken);
        return new WbDataPage<WbSale>(WbJsonParser.ParseSales(body), body);
    }

    public async Task<WbDataPage<WbAdStat>> GetAdStatsAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var campaignsBody = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.AdvertBaseUrl, "/adv/v1/promotion/count"),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Ads,
            cancellationToken);
        var campaignIds = WbJsonParser.ParseAdCampaignIds(campaignsBody, fromDate);
        var stats = new List<WbAdStat>();
        var rawFullStats = new JsonArray();
        var fromDateMoscow = MoscowTime.ToDate(fromDate);
        var toDateMoscow = MoscowTime.ToDate(toDate);
        if (campaignIds.Count > 0 && toDateMoscow >= fromDateMoscow)
        {
            foreach (var chunk in campaignIds.Distinct().Chunk(50))
            {
                var ids = string.Join(',', chunk.Select(id => id.ToString(CultureInfo.InvariantCulture)));
                var query = string.Create(
                    CultureInfo.InvariantCulture,
                    $"ids={Uri.EscapeDataString(ids)}&beginDate={fromDateMoscow:yyyy-MM-dd}&endDate={toDateMoscow:yyyy-MM-dd}");
                var body = await SendAsync(
                    HttpMethod.Get,
                    BuildUri(Options.AdvertBaseUrl, "/adv/v3/fullstats", query),
                    token,
                    jsonBody: null,
                    WbRateLimitedMethod.Ads,
                    cancellationToken);
                stats.AddRange(WbJsonParser.ParseAdStats(body, toDateMoscow));
                rawFullStats.Add(new JsonObject
                {
                    ["ids"] = ids,
                    ["response"] = ParseRawNode(body),
                });
            }
        }

        var rawJson = new JsonObject
        {
            ["campaigns"] = ParseRawNode(campaignsBody),
            ["fullstats"] = rawFullStats,
        }.ToJsonString();
        return new WbDataPage<WbAdStat>(stats, rawJson);
    }

    public async Task<WbDataPage<FunnelStatRecord>> GetFunnelAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        if (toDate < fromDate)
        {
            return new WbDataPage<FunnelStatRecord>([], "{}");
        }

        var (productIds, productPages) = await GetSalesFunnelProductIdsAsync(
            token,
            fromDate,
            toDate,
            WbRateLimitedMethod.Funnel,
            cancellationToken);
        var items = new List<FunnelStatRecord>();
        var pages = new List<string>(productPages);
        var historyFromDate = fromDate < toDate.AddDays(-6) ? toDate.AddDays(-6) : fromDate;
        foreach (var batch in productIds.Distinct().Chunk(20))
        {
            var nmIds = new JsonArray();
            foreach (var id in batch)
            {
                nmIds.Add(id);
            }

            var body = await SendAsync(
                HttpMethod.Post,
                BuildUri(Options.AnalyticsBaseUrl, "/api/analytics/v3/sales-funnel/products/history"),
                token,
                new JsonObject
                {
                    ["selectedPeriod"] = new JsonObject
                    {
                        ["start"] = historyFromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["end"] = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    },
                    ["nmIds"] = nmIds,
                    ["aggregationLevel"] = "day",
                }.ToJsonString(),
                WbRateLimitedMethod.Funnel,
                cancellationToken);
            pages.Add(body);
            items.AddRange(WbJsonParser.ParseSalesFunnelHistory(body));
        }

        return new WbDataPage<FunnelStatRecord>(items, CombinePages(pages));
    }

    public async Task<WbDataPage<ReviewRecord>> GetReviewsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var items = new List<ReviewRecord>();
        var pages = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var fromUnix = fromDate.ToUnixTimeSeconds();
        var toUnix = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        foreach (var isAnswered in new[] { false, true })
        {
            var query = string.Create(
                CultureInfo.InvariantCulture,
                $"isAnswered={(isAnswered ? "true" : "false")}&take=5000&skip=0&order=dateDesc&dateFrom={fromUnix}&dateTo={toUnix}");
            var body = await SendAsync(
                HttpMethod.Get,
                BuildUri(Options.FeedbacksBaseUrl, "/api/v1/feedbacks", query),
                token,
                jsonBody: null,
                WbRateLimitedMethod.Reviews,
                cancellationToken);
            pages.Add(body);
            foreach (var item in WbJsonParser.ParseFeedbacks(body))
            {
                if (seen.Add(item.ExternalId))
                {
                    items.Add(item);
                }
            }
        }

        return new WbDataPage<ReviewRecord>(items, CombinePages(pages));
    }

    public async Task<WbDataPage<QuestionRecord>> GetQuestionsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var items = new List<QuestionRecord>();
        var pages = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var fromUnix = fromDate.ToUnixTimeSeconds();
        var toUnix = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        foreach (var isAnswered in new[] { false, true })
        {
            var query = string.Create(
                CultureInfo.InvariantCulture,
                $"isAnswered={(isAnswered ? "true" : "false")}&take=10000&skip=0&order=dateDesc&dateFrom={fromUnix}&dateTo={toUnix}");
            var body = await SendAsync(
                HttpMethod.Get,
                BuildUri(Options.FeedbacksBaseUrl, "/api/v1/questions", query),
                token,
                jsonBody: null,
                WbRateLimitedMethod.Questions,
                cancellationToken);
            pages.Add(body);
            foreach (var item in WbJsonParser.ParseQuestions(body))
            {
                if (seen.Add(item.ExternalId))
                {
                    items.Add(item);
                }
            }
        }

        return new WbDataPage<QuestionRecord>(items, CombinePages(pages));
    }

    public async Task<WbDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        if (toDate < fromDate)
        {
            return new WbDataPage<SearchQueryRecord>([], "{}");
        }

        var (productIds, productPages) = await GetSalesFunnelProductIdsAsync(
            token,
            fromDate,
            toDate,
            WbRateLimitedMethod.Search,
            cancellationToken);
        var items = new List<SearchQueryRecord>();
        var pages = new List<string>(productPages);
        foreach (var batch in productIds.Distinct().Chunk(50))
        {
            var nmIds = new JsonArray();
            foreach (var id in batch)
            {
                nmIds.Add(id);
            }

            var body = await SendAsync(
                HttpMethod.Post,
                BuildUri(Options.AnalyticsBaseUrl, "/api/v2/search-report/product/search-texts"),
                token,
                new JsonObject
                {
                    ["currentPeriod"] = new JsonObject
                    {
                        ["start"] = fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["end"] = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    },
                    ["nmIds"] = nmIds,
                    ["topOrderBy"] = "orders",
                    ["includeSubstitutedSKUs"] = false,
                    ["includeSearchTexts"] = true,
                    ["orderBy"] = new JsonObject
                    {
                        ["field"] = "orders",
                        ["mode"] = "desc",
                    },
                    ["limit"] = 30,
                }.ToJsonString(),
                WbRateLimitedMethod.Search,
                cancellationToken);
            pages.Add(body);
            items.AddRange(WbJsonParser.ParseSearchTexts(body, toDate));
        }

        return new WbDataPage<SearchQueryRecord>(items, CombinePages(pages));
    }

    public async Task<WbDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        const int pageSize = 100_000;
        var from = MoscowTime.ToDate(fromDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = MoscowTime.ToDate(toDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var items = new List<FinanceOperationRecord>();
        var pages = new List<string>();
        long rrdId = 0;
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var body = await SendAsync(
                HttpMethod.Post,
                BuildUri(Options.FinanceBaseUrl, "/api/finance/v1/sales-reports/detailed"),
                token,
                new JsonObject
                {
                    ["dateFrom"] = from,
                    ["dateTo"] = to,
                    ["limit"] = pageSize,
                    ["rrdId"] = rrdId,
                    ["period"] = "daily",
                }.ToJsonString(),
                WbRateLimitedMethod.Finance,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(body))
            {
                break;
            }

            pages.Add(body);
            var page = WbJsonParser.ParseFinanceOperationsPage(body);
            items.AddRange(page.Items);
            if (page.Items.Count < pageSize
                || page.LastRrdId is null
                || page.LastRrdId == rrdId)
            {
                break;
            }

            rrdId = page.LastRrdId.Value;
        }

        return new WbDataPage<FinanceOperationRecord>(items, CombinePages(pages));
    }

    public async Task<WbDataPage<SupplyRecord>> GetSuppliesAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        const int listPageSize = 1000;
        var from = MoscowTime.ToDate(fromDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var till = MoscowTime.ToDate(toDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var listItems = new List<WbSupplyListItem>();
        var pages = new List<string>();
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var query = string.Create(
                CultureInfo.InvariantCulture,
                $"limit={listPageSize}&offset={listItems.Count}");
            var body = await SendAsync(
                HttpMethod.Post,
                BuildUri(Options.SuppliesBaseUrl, "/api/v1/supplies", query),
                token,
                new JsonObject
                {
                    ["dates"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["from"] = from,
                            ["till"] = till,
                            ["type"] = "createDate",
                        },
                    },
                }.ToJsonString(),
                WbRateLimitedMethod.Supplies,
                cancellationToken);
            pages.Add(body);
            var pageItems = WbJsonParser.ParseSupplyList(body);
            listItems.AddRange(pageItems);
            if (pageItems.Count < listPageSize)
            {
                break;
            }
        }

        var items = new List<SupplyRecord>();
        foreach (var listItem in listItems)
        {
            var detailPath = string.Create(
                CultureInfo.InvariantCulture,
                $"/api/v1/supplies/{listItem.ExternalId}");
            var detailQuery = listItem.IsPreorder ? "isPreorderID=true" : "isPreorderID=false";
            var detailBody = await SendAsync(
                HttpMethod.Get,
                BuildUri(Options.SuppliesBaseUrl, detailPath, detailQuery),
                token,
                jsonBody: null,
                WbRateLimitedMethod.Supplies,
                cancellationToken);
            pages.Add(detailBody);
            var detail = string.IsNullOrWhiteSpace(detailBody)
                ? null
                : WbJsonParser.ParseSupplyDetail(detailBody);
            var statusId = detail?.StatusId ?? listItem.StatusId;
            var status = MapSupplyStatus(statusId);
            var factDate = detail?.FactDate ?? listItem.FactDate;
            items.Add(new SupplyRecord(
                listItem.ExternalId,
                listItem.ExternalId,
                status,
                detail?.WarehouseName,
                detail?.SupplyDate ?? listItem.SupplyDate ?? listItem.CreatedAt,
                status is SupplyStatuses.Shipped or SupplyStatuses.InTransit ? factDate : null,
                status == SupplyStatuses.Accepted ? factDate : null,
                detail?.Quantity ?? 0,
                detail?.AcceptedQuantity ?? 0,
                RejectedUnits: 0));
        }

        return new WbDataPage<SupplyRecord>(items, CombinePages(pages));
    }

    private async Task<(List<long> ProductIds, List<string> Pages)> GetSalesFunnelProductIdsAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        WbRateLimitedMethod rateLimitedMethod,
        CancellationToken cancellationToken)
    {
        const int pageSize = 1000;
        var ids = new List<long>();
        var pages = new List<string>();
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var body = await SendAsync(
                HttpMethod.Post,
                BuildUri(Options.AnalyticsBaseUrl, "/api/analytics/v3/sales-funnel/products"),
                token,
                new JsonObject
                {
                    ["selectedPeriod"] = new JsonObject
                    {
                        ["start"] = fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["end"] = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    },
                    ["limit"] = pageSize,
                    ["offset"] = ids.Count,
                }.ToJsonString(),
                rateLimitedMethod,
                cancellationToken);
            pages.Add(body);
            var pageIds = WbJsonParser.ParseSalesFunnelProductIds(body);
            foreach (var id in pageIds)
            {
                if (!ids.Contains(id))
                {
                    ids.Add(id);
                }
            }

            if (pageIds.Count < pageSize)
            {
                break;
            }
        }

        return (ids, pages);
    }

    private static string MapSupplyStatus(int statusId)
        => statusId switch
        {
            1 or 2 => SupplyStatuses.Planned,
            3 or 6 => SupplyStatuses.Shipped,
            4 => SupplyStatuses.InTransit,
            5 => SupplyStatuses.Accepted,
            _ => SupplyStatuses.Other,
        };

    private static string CombinePages(List<string> pages)
    {
        if (pages.Count == 0)
        {
            return "{}";
        }

        if (pages.Count == 1)
        {
            return pages[0];
        }

        var array = new JsonArray();
        foreach (var page in pages)
        {
            array.Add(ParseRawNode(page));
        }

        return new JsonObject { ["pages"] = array }.ToJsonString();
    }

    private static JsonNode? ParseRawNode(string body)
        => string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);

    private Task<string> SendAsync(
        HttpMethod method,
        Uri uri,
        string token,
        string? jsonBody,
        WbRateLimitedMethod? rateLimitedMethod,
        CancellationToken cancellationToken)
    {
        var executor = new ApiRequestExecutor(
            httpClient,
            timeProvider,
            "Wildberries",
            Options.MaxRetries,
            Options.RetryBaseDelay,
            logger);
        Func<CancellationToken, Task>? waitForRateLimit = rateLimitedMethod is { } rateLimitMethod
            ? attemptToken => rateLimiter.WaitAsync(rateLimitMethod, attemptToken)
            : null;

        return executor.SendAsync(
            () =>
            {
                var request = new HttpRequestMessage(method, uri);
                request.Headers.TryAddWithoutValidation("Authorization", token);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if (jsonBody is not null)
                {
                    request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                }

                return request;
            },
            static (statusCode, message, innerException) => new WbApiException(statusCode, message, innerException),
            waitForRateLimit,
            uri.AbsolutePath,
            cancellationToken);
    }

    private static Uri BuildUri(string baseUrl, string relativePath, string? query = null)
    {
        var normalizedBase = baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
        var builder = new UriBuilder(new Uri(new Uri(normalizedBase), relativePath.TrimStart('/')));
        if (!string.IsNullOrEmpty(query))
        {
            builder.Query = query;
        }

        return builder.Uri;
    }

    private static string FormatDateFrom(DateTimeOffset dateFrom)
        => dateFrom.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
}
