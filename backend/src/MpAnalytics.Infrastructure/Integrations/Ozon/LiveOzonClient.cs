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
        var requestBody = new JsonObject
        {
            ["filter"] = new JsonObject { ["visibility"] = "ALL" },
            ["last_id"] = lastId ?? string.Empty,
            ["limit"] = limit,
        }.ToJsonString();
        var body = await SendAsync(
            HttpMethod.Post,
            "/v3/product/list",
            credentials,
            requestBody,
            OzonRateLimitedMethod.Products,
            cancellationToken);
        return OzonJsonParser.ParseProducts(body, limit);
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
        foreach (var productId in productIds)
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
        var requestBody = new JsonObject
        {
            ["filter"] = new JsonObject { ["visibility"] = "ALL" },
            ["cursor"] = cursor ?? string.Empty,
            ["limit"] = limit,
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
        var requestBody = new JsonObject
        {
            ["filter"] = new JsonObject { ["visibility"] = "ALL" },
            ["cursor"] = cursor ?? string.Empty,
            ["limit"] = limit,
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
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var path = type == OzonPostingType.Fbo
            ? "/v3/posting/fbo/list"
            : "/v4/posting/fbs/list";
        var requestBody = new JsonObject
        {
            ["dir"] = "ASC",
            ["filter"] = new JsonObject
            {
                ["since"] = FormatDate(dateFrom),
                ["to"] = FormatDate(dateTo),
            },
            ["limit"] = limit,
            ["offset"] = offset,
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
        return OzonJsonParser.ParsePostings(body, limit);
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
        var body = await SendAnalyticsAsync(
            credentials,
            "/v1/analytics/funnel",
            new JsonObject
            {
                ["date_from"] = fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["date_to"] = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            OzonRateLimitedMethod.Funnel,
            cancellationToken);
        return new OzonDataPage<FunnelStatRecord>(AnalyticsJsonParser.ParseFunnel(body), body);
    }

    public async Task<OzonDataPage<ReviewRecord>> GetReviewsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var body = await SendAnalyticsAsync(
            credentials,
            "/v1/review/list",
            new JsonObject
            {
                ["date_from"] = fromDate.UtcDateTime.ToString(
                    "yyyy-MM-ddTHH:mm:ssZ",
                    CultureInfo.InvariantCulture),
            },
            OzonRateLimitedMethod.Reviews,
            cancellationToken);
        return new OzonDataPage<ReviewRecord>(AnalyticsJsonParser.ParseReviews(body), body);
    }

    public async Task<OzonDataPage<QuestionRecord>> GetQuestionsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var body = await SendAnalyticsAsync(
            credentials,
            "/v1/question/list",
            new JsonObject
            {
                ["date_from"] = fromDate.UtcDateTime.ToString(
                    "yyyy-MM-ddTHH:mm:ssZ",
                    CultureInfo.InvariantCulture),
            },
            OzonRateLimitedMethod.Questions,
            cancellationToken);
        return new OzonDataPage<QuestionRecord>(AnalyticsJsonParser.ParseQuestions(body), body);
    }

    public async Task<OzonDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var body = await SendAnalyticsAsync(
            credentials,
            "/v1/analytics/search-queries",
            new JsonObject
            {
                ["date_from"] = fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["date_to"] = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            OzonRateLimitedMethod.Search,
            cancellationToken);
        return new OzonDataPage<SearchQueryRecord>(AnalyticsJsonParser.ParseSearchQueries(body), body);
    }

    public async Task<OzonDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var body = await SendAnalyticsAsync(
            credentials,
            "/v1/finance/operations",
            new JsonObject
            {
                ["date_from"] = FormatDate(fromDate),
                ["date_to"] = FormatDate(toDate),
            },
            OzonRateLimitedMethod.Finance,
            cancellationToken);
        return new OzonDataPage<FinanceOperationRecord>(
            AnalyticsJsonParser.ParseFinanceOperations(body),
            body);
    }

    public async Task<OzonDataPage<SupplyRecord>> GetSuppliesAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var body = await SendAnalyticsAsync(
            credentials,
            "/v1/supply/list",
            new JsonObject
            {
                ["date_from"] = FormatDate(fromDate),
                ["date_to"] = FormatDate(toDate),
            },
            OzonRateLimitedMethod.Supplies,
            cancellationToken);
        return new OzonDataPage<SupplyRecord>(AnalyticsJsonParser.ParseSupplies(body), body);
    }

    public async Task<OzonDataPage<CompetitorPriceRecord>> GetCompetitorPricesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var body = await SendAnalyticsAsync(
            credentials,
            "/v1/pricing/competitors",
            new JsonObject
            {
                ["date_from"] = fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["date_to"] = toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            OzonRateLimitedMethod.Competitors,
            cancellationToken);
        return new OzonDataPage<CompetitorPriceRecord>(
            AnalyticsJsonParser.ParseCompetitorPrices(body),
            body);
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
