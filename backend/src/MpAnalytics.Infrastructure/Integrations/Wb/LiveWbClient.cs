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
        var query = $"dateFrom={Uri.EscapeDataString(FormatDateFrom(dateFrom))}";
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/supplier/stocks", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Stocks,
            cancellationToken);
        return new WbDataPage<WbStock>(WbJsonParser.ParseStocks(body), body);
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
        var campaignIds = WbJsonParser.ParseAdCampaignIds(campaignsBody);
        var stats = new List<WbAdStat>();
        var rawFullStats = new JsonArray();
        var fromDateMoscow = MoscowTime.ToDate(fromDate);
        var toDateMoscow = MoscowTime.ToDate(toDate);
        if (campaignIds.Count > 0 && toDateMoscow >= fromDateMoscow)
        {
            var advertIds = string.Join(',', campaignIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            for (var date = fromDateMoscow; date <= toDateMoscow; date = date.AddDays(1))
            {
                var dateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var body = await SendAsync(
                    HttpMethod.Get,
                    BuildUri(
                        Options.AdvertBaseUrl,
                        "/adv/v3/fullstats",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"dates={dateText}&advert_ids={advertIds}")),
                    token,
                    jsonBody: null,
                    WbRateLimitedMethod.Ads,
                    cancellationToken);
                stats.AddRange(WbJsonParser.ParseAdStats(body, date));
                rawFullStats.Add(new JsonObject
                {
                    ["date"] = dateText,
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
        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"dateFrom={fromDate:yyyy-MM-dd}&dateTo={toDate:yyyy-MM-dd}");
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/analytics/funnel", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Funnel,
            cancellationToken);
        return new WbDataPage<FunnelStatRecord>(AnalyticsJsonParser.ParseFunnel(body), body);
    }

    public async Task<WbDataPage<ReviewRecord>> GetReviewsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var query = $"dateFrom={Uri.EscapeDataString(FormatDateFrom(fromDate))}";
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/analytics/reviews", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Reviews,
            cancellationToken);
        return new WbDataPage<ReviewRecord>(AnalyticsJsonParser.ParseReviews(body), body);
    }

    public async Task<WbDataPage<QuestionRecord>> GetQuestionsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var query = $"dateFrom={Uri.EscapeDataString(FormatDateFrom(fromDate))}";
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/analytics/questions", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Questions,
            cancellationToken);
        return new WbDataPage<QuestionRecord>(AnalyticsJsonParser.ParseQuestions(body), body);
    }

    public async Task<WbDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"dateFrom={fromDate:yyyy-MM-dd}&dateTo={toDate:yyyy-MM-dd}");
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/analytics/search-queries", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Search,
            cancellationToken);
        return new WbDataPage<SearchQueryRecord>(AnalyticsJsonParser.ParseSearchQueries(body), body);
    }

    public async Task<WbDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var query = $"dateFrom={Uri.EscapeDataString(FormatDateFrom(fromDate))}"
            + $"&dateTo={Uri.EscapeDataString(FormatDateFrom(toDate))}";
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/analytics/finance", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Finance,
            cancellationToken);
        return new WbDataPage<FinanceOperationRecord>(
            AnalyticsJsonParser.ParseFinanceOperations(body),
            body);
    }

    public async Task<WbDataPage<SupplyRecord>> GetSuppliesAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var query = $"dateFrom={Uri.EscapeDataString(FormatDateFrom(fromDate))}"
            + $"&dateTo={Uri.EscapeDataString(FormatDateFrom(toDate))}";
        var body = await SendAsync(
            HttpMethod.Get,
            BuildUri(Options.StatisticsBaseUrl, "/api/v1/analytics/supplies", query),
            token,
            jsonBody: null,
            WbRateLimitedMethod.Supplies,
            cancellationToken);
        return new WbDataPage<SupplyRecord>(AnalyticsJsonParser.ParseSupplies(body), body);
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
