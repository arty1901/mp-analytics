using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Infrastructure.Integrations.Common;

namespace MpAnalytics.Infrastructure.Integrations.Ozon;

public sealed class LiveOzonClient(
    HttpClient httpClient,
    IOzonRateLimiter rateLimiter,
    IOptions<OzonOptions> options,
    TimeProvider timeProvider,
    ILogger<LiveOzonClient> logger) : IOzonClient
{
    private OzonOptions Options => options.Value;
    private static readonly string[] SupplyOrderStates =
    [
        "DATA_FILLING",
        "READY_TO_SUPPLY",
        "ACCEPTED_AT_SUPPLY_WAREHOUSE",
        "IN_TRANSIT",
        "ACCEPTANCE_AT_STORAGE_WAREHOUSE",
        "REPORTS_CONFIRMATION_AWAITING",
        "REPORT_REJECTED",
        "COMPLETED",
        "REJECTED_AT_SUPPLY_WAREHOUSE",
        "CANCELLED",
        "OVERDUE",
    ];


    public async Task<bool> ValidateCredentialsAsync(
        OzonCredentials credentials,
        CancellationToken cancellationToken)
    {
        try
        {
            var requestBody = new JsonObject
            {
                ["filter"] = new JsonObject { ["visibility"] = "ALL" },
                ["last_id"] = string.Empty,
                ["limit"] = 1,
            }.ToJsonString();
            await SendAsync(
                HttpMethod.Post,
                "/v3/product/list",
                credentials,
                requestBody,
                OzonRateLimitedMethod.Products,
                cancellationToken);
            return true;
        }
        catch (OzonApiException exception) when (exception.StatusCode is 401 or 403)
        {
            return false;
        }
    }

    public async Task<OzonProductsPage> GetProductsAsync(
        OzonCredentials credentials,
        string? lastId,
        int limit,
        CancellationToken cancellationToken)
    {
        var pageLimit = Math.Clamp(limit, 1, 1000);
        var requestBody = new JsonObject
        {
            ["filter"] = new JsonObject { ["visibility"] = "ALL" },
            ["last_id"] = lastId ?? string.Empty,
            ["limit"] = pageLimit,
        }.ToJsonString();
        var body = await SendAsync(
            HttpMethod.Post,
            "/v3/product/list",
            credentials,
            requestBody,
            OzonRateLimitedMethod.Products,
            cancellationToken);
        return OzonJsonParser.ParseProducts(body, pageLimit);
    }

    public async Task<OzonProductInfoPage> GetProductInfoAsync(
        OzonCredentials credentials,
        IReadOnlyList<long> productIds,
        CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return new OzonProductInfoPage([], """{"items":[]}""");
        }

        var ids = new JsonArray();
        foreach (var productId in productIds.Take(1000))
        {
            ids.Add(productId.ToString(CultureInfo.InvariantCulture));
        }

        var requestBody = new JsonObject
        {
            ["product_id"] = ids,
        }.ToJsonString();
        var body = await SendAsync(
            HttpMethod.Post,
            "/v3/product/info/list",
            credentials,
            requestBody,
            OzonRateLimitedMethod.ProductInfo,
            cancellationToken);
        return OzonJsonParser.ParseProductInfo(body);
    }

    public async Task<OzonPricesPage> GetPricesAsync(
        OzonCredentials credentials,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var pageLimit = Math.Clamp(limit, 1, 1000);
        var requestBody = new JsonObject
        {
            ["filter"] = new JsonObject { ["visibility"] = "ALL" },
            ["cursor"] = cursor ?? string.Empty,
            ["limit"] = pageLimit,
        }.ToJsonString();
        var body = await SendAsync(
            HttpMethod.Post,
            "/v5/product/info/prices",
            credentials,
            requestBody,
            OzonRateLimitedMethod.Prices,
            cancellationToken);
        return OzonJsonParser.ParsePrices(body);
    }

    public async Task<OzonStocksPage> GetStocksAsync(
        OzonCredentials credentials,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var pageLimit = Math.Clamp(limit, 1, 1000);
        var requestBody = new JsonObject
        {
            ["filter"] = new JsonObject { ["visibility"] = "ALL" },
            ["cursor"] = cursor ?? string.Empty,
            ["limit"] = pageLimit,
        }.ToJsonString();
        var body = await SendAsync(
            HttpMethod.Post,
            "/v4/product/info/stocks",
            credentials,
            requestBody,
            OzonRateLimitedMethod.Stocks,
            cancellationToken);
        return OzonJsonParser.ParseStocks(body);
    }

    public async Task<OzonPostingsPage> GetPostingsAsync(
        OzonCredentials credentials,
        OzonPostingType type,
        DateTimeOffset dateFrom,
        DateTimeOffset dateTo,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var path = type == OzonPostingType.Fbo
            ? "/v3/posting/fbo/list"
            : "/v4/posting/fbs/list";
        var pageLimit = Math.Clamp(limit, 1, 100);
        var requestBody = new JsonObject
        {
            ["cursor"] = cursor ?? string.Empty,
            ["filter"] = new JsonObject
            {
                ["since"] = FormatDate(dateFrom),
                ["to"] = FormatDate(dateTo),
            },
            ["limit"] = pageLimit,
            ["sort_dir"] = "ASC",
            ["with"] = new JsonObject
            {
                ["analytics_data"] = false,
                ["financial_data"] = false,
            },
        }.ToJsonString();
        var body = await SendAsync(
            HttpMethod.Post,
            path,
            credentials,
            requestBody,
            OzonRateLimitedMethod.Postings,
            cancellationToken);
        return OzonJsonParser.ParsePostings(body, pageLimit);
    }

    public async Task<OzonAdStatsPage> GetAdStatsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credentials.PerformanceApiKey))
        {
            return new OzonAdStatsPage([], """{"campaigns":null,"statistics":null}""");
        }

        var performanceKey = credentials.PerformanceApiKey;
        var campaignsBody = await SendAsync(
            HttpMethod.Post,
            "/api/client/campaign",
            credentials,
            jsonBody: "{}",
            OzonRateLimitedMethod.Ads,
            cancellationToken,
            baseUrl: Options.PerformanceBaseUrl,
            apiKeyOverride: performanceKey);
        var campaigns = OzonJsonParser.ParseAdCampaigns(campaignsBody);
        var items = new List<OzonAdStat>();
        string? statisticsBody = null;
        var fromDateMoscow = MoscowTime.ToDate(fromDate);
        var toDateMoscow = MoscowTime.ToDate(toDate);
        if (campaigns.Count > 0 && toDateMoscow >= fromDateMoscow)
        {
            var campaignIds = new JsonArray();
            foreach (var campaign in campaigns)
            {
                campaignIds.Add(campaign.CampaignId);
            }

            var requestBody = new JsonObject
            {
                ["campaignId"] = campaignIds,
                ["dateFrom"] = fromDateMoscow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["dateTo"] = toDateMoscow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["groupBy"] = "DATE",
            }.ToJsonString();
            statisticsBody = await SendAsync(
                HttpMethod.Post,
                "/api/client/statistics",
                credentials,
                requestBody,
                OzonRateLimitedMethod.Ads,
                cancellationToken,
                baseUrl: Options.PerformanceBaseUrl,
                apiKeyOverride: performanceKey);
            var campaignNames = campaigns.ToDictionary(
                campaign => campaign.CampaignId.ToString(CultureInfo.InvariantCulture),
                campaign => campaign.Name,
                StringComparer.Ordinal);
            items.AddRange(OzonJsonParser.ParseAdStats(statisticsBody, fromDateMoscow, campaignNames));
        }

        var rawJson = new JsonObject
        {
            ["campaigns"] = ParseRawNode(campaignsBody),
            ["statistics"] = ParseRawNode(statisticsBody),
        }.ToJsonString();
        return new OzonAdStatsPage(items, rawJson);
    }

    public async Task<OzonDataPage<FunnelStatRecord>> GetFunnelAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        const int pageSize = 1000;
        const int maxPages = 100;
        var items = new List<FunnelStatRecord>();
        var pages = new List<string>();
        var warnings = new List<string>();
        for (var pageNumber = 0; pageNumber < maxPages; pageNumber++)
        {
            var offset = pageNumber * pageSize;
            var body = await SendAnalyticsAsync(
                credentials,
                "/v1/analytics/data",
                new JsonObject
                {
                    ["date_from"] = fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["date_to"] = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["dimension"] = new JsonArray("sku", "day"),
                    ["metrics"] = new JsonArray(
                        "hits_view",
                        "hits_tocart",
                        "ordered_units",
                        "delivered_units"),
                    ["limit"] = pageSize,
                    ["offset"] = offset,
                },
                OzonRateLimitedMethod.Funnel,
                cancellationToken);
            pages.Add(body);
            var pageItems = OzonJsonParser.ParseFunnelData(body);
            items.AddRange(pageItems);
            if (pageItems.Count < pageSize)
            {
                break;
            }

            if (pageNumber == maxPages - 1)
            {
                warnings.Add(
                    $"Достигнут предел выгрузки аналитики ({maxPages} страниц по {pageSize} строк); данные могут быть неполными.");
            }
        }

        return new OzonDataPage<FunnelStatRecord>(
            items,
            CombinePages(pages),
            warnings.Count > 0 ? warnings : null);
    }

    public async Task<OzonDataPage<ReviewRecord>> GetReviewsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        const int pageSize = 100;
        var items = new List<ReviewRecord>();
        var pages = new List<string>();
        var lastId = string.Empty;
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var body = await SendAnalyticsAsync(
                credentials,
                "/v2/review/list",
                new JsonObject
                {
                    ["limit"] = pageSize,
                    ["last_id"] = lastId,
                    ["sort_dir"] = "ASC",
                    ["filters"] = new JsonObject
                    {
                        ["published_from"] = FormatDate(fromDate),
                    },
                },
                OzonRateLimitedMethod.Reviews,
                cancellationToken);
            pages.Add(body);
            var page = OzonJsonParser.ParseReviewsPage(body);
            items.AddRange(page.Items);
            if (!page.HasNext
                || string.IsNullOrWhiteSpace(page.LastId)
                || string.Equals(page.LastId, lastId, StringComparison.Ordinal))
            {
                break;
            }

            lastId = page.LastId;
        }

        return new OzonDataPage<ReviewRecord>(items, CombinePages(pages));
    }

    public async Task<OzonDataPage<QuestionRecord>> GetQuestionsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        const int pageSize = 100;
        var items = new List<QuestionRecord>();
        var pages = new List<string>();
        var lastId = string.Empty;
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var body = await SendAnalyticsAsync(
                credentials,
                "/v1/question/list",
                new JsonObject
                {
                    ["filter"] = new JsonObject
                    {
                        ["date_from"] = FormatDate(fromDate),
                        ["date_to"] = FormatDate(timeProvider.GetUtcNow()),
                        ["status"] = "ALL",
                    },
                    ["last_id"] = lastId,
                    ["limit"] = pageSize,
                    ["sort_dir"] = "ASC",
                },
                OzonRateLimitedMethod.Questions,
                cancellationToken);
            pages.Add(body);
            var page = OzonJsonParser.ParseQuestionsPage(body);
            items.AddRange(page.Items);
            if (!page.HasNext
                || string.IsNullOrWhiteSpace(page.LastId)
                || string.Equals(page.LastId, lastId, StringComparison.Ordinal))
            {
                break;
            }

            lastId = page.LastId;
        }

        return new OzonDataPage<QuestionRecord>(items, CombinePages(pages));
    }

    public async Task<OzonDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        const int pageSize = 50;
        const int maxOffset = 1000;
        var items = new List<SearchQueryRecord>();
        var pages = new List<string>();
        var warnings = new List<string>();
        for (var offset = 0; offset <= maxOffset; offset += pageSize)
        {
            var body = await SendAnalyticsAsync(
                credentials,
                "/v1/search-queries/top",
                new JsonObject
                {
                    ["limit"] = pageSize.ToString(CultureInfo.InvariantCulture),
                    ["offset"] = offset.ToString(CultureInfo.InvariantCulture),
                },
                OzonRateLimitedMethod.Search,
                cancellationToken);
            pages.Add(body);
            var pageItems = OzonJsonParser.ParseTopSearchQueries(body, toDate);
            items.AddRange(pageItems);
            if (pageItems.Count < pageSize)
            {
                break;
            }

            if (offset == maxOffset)
            {
                warnings.Add(
                    "Достигнут предел offset 1000 в /v1/search-queries/top; данные могут быть неполными.");
            }
        }

        return new OzonDataPage<SearchQueryRecord>(
            items,
            CombinePages(pages),
            warnings.Count > 0 ? warnings : null);
    }

    public async Task<OzonDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var from = MoscowTime.ToDate(fromDate);
        var to = MoscowTime.ToDate(toDate);
        if (to < from)
        {
            return new OzonDataPage<FinanceOperationRecord>([], "{}");
        }

        var typesBody = await SendAnalyticsAsync(
            credentials,
            "/v1/finance/accrual/types",
            new JsonObject(),
            OzonRateLimitedMethod.Finance,
            cancellationToken);
        var types = OzonJsonParser.ParseAccrualTypes(typesBody);
        var items = new List<FinanceOperationRecord>();
        var pages = new List<string> { typesBody };
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var lastId = string.Empty;
            for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
            {
                var body = await SendAnalyticsAsync(
                    credentials,
                    "/v1/finance/accrual/by-day",
                    new JsonObject
                    {
                        ["date"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["last_id"] = lastId,
                    },
                    OzonRateLimitedMethod.Finance,
                    cancellationToken);
                pages.Add(body);
                var page = OzonJsonParser.ParseFinanceAccrualPage(body, date, types);
                items.AddRange(page.Items);
                if (string.IsNullOrWhiteSpace(page.LastId)
                    || string.Equals(page.LastId, lastId, StringComparison.Ordinal))
                {
                    break;
                }

                lastId = page.LastId;
            }
        }

        return new OzonDataPage<FinanceOperationRecord>(items, CombinePages(pages));
    }

    public async Task<OzonDataPage<SupplyRecord>> GetSuppliesAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        const int listPageSize = 100;
        const int batchSize = 50;
        var pages = new List<string>();
        var orderIds = new List<string>();
        var lastId = string.Empty;
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var states = new JsonArray();
            foreach (var state in SupplyOrderStates)
            {
                states.Add(state);
            }

            var body = await SendAnalyticsAsync(
                credentials,
                "/v3/supply-order/list",
                new JsonObject
                {
                    ["filter"] = new JsonObject
                    {
                        ["states"] = states,
                        ["timeslot_from_range"] = new JsonObject
                        {
                            ["from"] = FormatDate(fromDate),
                            ["to"] = FormatDate(toDate),
                            ["timeslot_filter_type"] = "BY_UTC_TIME",
                        },
                    },
                    ["last_id"] = lastId,
                    ["limit"] = listPageSize,
                    ["sort_by"] = "ORDER_CREATION",
                    ["sort_dir"] = "DESC",
                },
                OzonRateLimitedMethod.Supplies,
                cancellationToken);
            pages.Add(body);
            var page = OzonJsonParser.ParseSupplyOrderIdsPage(body);
            orderIds.AddRange(page.OrderIds);
            if (page.OrderIds.Count < listPageSize
                || string.IsNullOrWhiteSpace(page.LastId)
                || string.Equals(page.LastId, lastId, StringComparison.Ordinal))
            {
                break;
            }

            lastId = page.LastId;
        }

        var items = new List<SupplyRecord>();
        foreach (var batch in orderIds.Distinct(StringComparer.Ordinal).Chunk(batchSize))
        {
            var ids = new JsonArray();
            foreach (var id in batch)
            {
                ids.Add(id);
            }

            var body = await SendAnalyticsAsync(
                credentials,
                "/v3/supply-order/get",
                new JsonObject { ["order_ids"] = ids },
                OzonRateLimitedMethod.Supplies,
                cancellationToken);
            pages.Add(body);
            items.AddRange(OzonJsonParser.ParseSupplyOrders(body));
        }

        return new OzonDataPage<SupplyRecord>(items, CombinePages(pages));
    }

    public async Task<OzonDataPage<CompetitorPriceRecord>> GetCompetitorPricesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        const int pageSize = 1000;
        var items = new List<CompetitorPriceRecord>();
        var pages = new List<string>();
        string? cursor = null;
        for (var pageNumber = 0; pageNumber < 1000; pageNumber++)
        {
            var body = await SendAnalyticsAsync(
                credentials,
                "/v5/product/info/prices",
                new JsonObject
                {
                    ["filter"] = new JsonObject { ["visibility"] = "ALL" },
                    ["cursor"] = cursor ?? string.Empty,
                    ["limit"] = pageSize,
                },
                OzonRateLimitedMethod.Competitors,
                cancellationToken);
            pages.Add(body);
            items.AddRange(OzonJsonParser.ParseCompetitorPrices(body, toDate));
            var parsedPage = OzonJsonParser.ParsePrices(body);
            if (parsedPage.NextCursor is null
                || string.Equals(parsedPage.NextCursor, cursor, StringComparison.Ordinal))
            {
                break;
            }

            cursor = parsedPage.NextCursor;
        }

        return new OzonDataPage<CompetitorPriceRecord>(items, CombinePages(pages));
    }

    private Task<string> SendAnalyticsAsync(
        OzonCredentials credentials,
        string path,
        JsonObject payload,
        OzonRateLimitedMethod method,
        CancellationToken cancellationToken)
        => SendAsync(
            HttpMethod.Post,
            path,
            credentials,
            payload.ToJsonString(),
            method,
            cancellationToken);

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

    private static JsonNode? ParseRawNode(string? body)
        => string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);

    private Task<string> SendAsync(
        HttpMethod method,
        string relativePath,
        OzonCredentials credentials,
        string? jsonBody,
        OzonRateLimitedMethod? rateLimitedMethod,
        CancellationToken cancellationToken,
        string? baseUrl = null,
        string? apiKeyOverride = null)
    {
        var uri = BuildUri(baseUrl ?? Options.BaseUrl, relativePath);
        var executor = new ApiRequestExecutor(
            httpClient,
            timeProvider,
            "Ozon",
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
                request.Headers.TryAddWithoutValidation("Client-Id", credentials.ClientId);
                request.Headers.TryAddWithoutValidation("Api-Key", apiKeyOverride ?? credentials.ApiKey);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if (jsonBody is not null)
                {
                    request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                }

                return request;
            },
            static (statusCode, message, innerException) => new OzonApiException(statusCode, message, innerException),
            waitForRateLimit,
            relativePath,
            cancellationToken);
    }

    private static Uri BuildUri(string baseUrl, string relativePath)
    {
        var normalizedBase = baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
        return new Uri(new Uri(normalizedBase), relativePath.TrimStart('/'));
    }

    private static string FormatDate(DateTimeOffset value)
        => value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
