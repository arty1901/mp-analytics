using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Wb;

namespace MpAnalytics.Infrastructure.Integrations.Wb;

public sealed partial class LiveWbClient(
    HttpClient httpClient,
    IWbRateLimiter rateLimiter,
    IOptions<WbOptions> options,
    TimeProvider timeProvider,
    ILogger<LiveWbClient> logger) : IWbClient
{
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);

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

    private async Task<string> SendAsync(
        HttpMethod method,
        Uri uri,
        string token,
        string? jsonBody,
        WbRateLimitedMethod? rateLimitedMethod,
        CancellationToken cancellationToken)
    {
        var maxAttempts = Options.MaxRetries + 1;

        for (var attempt = 1; ; attempt++)
        {
            if (rateLimitedMethod is { } rateLimitMethod)
            {
                await rateLimiter.WaitAsync(rateLimitMethod, cancellationToken);
            }

            using var request = new HttpRequestMessage(method, uri);
            request.Headers.TryAddWithoutValidation("Authorization", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (jsonBody is not null)
            {
                request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            }

            HttpResponseMessage response;
            try
            {
                response = await httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                if (attempt >= maxAttempts)
                {
                    throw new WbApiException(
                        null,
                        $"Wildberries API request failed after {attempt} attempts.",
                        exception);
                }

                LogNetworkRetry(logger, uri.AbsolutePath, attempt, Options.MaxRetries);
                await DelayBeforeRetryAsync(attempt, retryAfter: null, cancellationToken);
                continue;
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt >= maxAttempts)
                {
                    throw new WbApiException(
                        null,
                        $"Wildberries API request timed out after {attempt} attempts.",
                        exception);
                }

                LogTimeoutRetry(logger, uri.AbsolutePath, attempt, Options.MaxRetries);
                await DelayBeforeRetryAsync(attempt, retryAfter: null, cancellationToken);
                continue;
            }

            using (response)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    return body;
                }

                var statusCode = (int)response.StatusCode;
                if (IsRetryable(response.StatusCode) && attempt < maxAttempts)
                {
                    LogStatusRetry(logger, uri.AbsolutePath, statusCode, attempt, Options.MaxRetries);
                    await DelayBeforeRetryAsync(attempt, GetRetryAfter(response), cancellationToken);
                    continue;
                }

                throw new WbApiException(
                    statusCode,
                    $"Wildberries API request failed with status {statusCode}.");
            }
        }
    }

    private static bool IsRetryable(System.Net.HttpStatusCode statusCode)
        => statusCode is System.Net.HttpStatusCode.TooManyRequests
            or System.Net.HttpStatusCode.InternalServerError
            or System.Net.HttpStatusCode.BadGateway
            or System.Net.HttpStatusCode.ServiceUnavailable
            or System.Net.HttpStatusCode.GatewayTimeout;

    private TimeSpan? GetRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
        {
            return null;
        }

        if (retryAfter.Delta is { } delta)
        {
            return delta > TimeSpan.Zero ? delta : null;
        }

        if (retryAfter.Date is { } date)
        {
            var delay = date - timeProvider.GetUtcNow();
            return delay > TimeSpan.Zero ? delay : null;
        }

        return null;
    }

    private async Task DelayBeforeRetryAsync(
        int attempt,
        TimeSpan? retryAfter,
        CancellationToken cancellationToken)
    {
        var delay = retryAfter is { } explicitDelay && explicitDelay > TimeSpan.Zero
            ? explicitDelay
            : TimeSpan.FromTicks(
                Options.RetryBaseDelay.Ticks * (1L << Math.Min(attempt - 1, 10)));

        if (delay > MaxRetryDelay)
        {
            delay = MaxRetryDelay;
        }

        await Task.Delay(delay, timeProvider, cancellationToken);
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

    [LoggerMessage(EventId = 2101, Level = LogLevel.Warning,
        Message = "Wildberries API request to {Path} failed with status {StatusCode}; retry attempt {Attempt} of {MaxRetries}")]
    private static partial void LogStatusRetry(
        ILogger logger,
        string path,
        int statusCode,
        int attempt,
        int maxRetries);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Warning,
        Message = "Wildberries API request to {Path} failed with a network error; retry attempt {Attempt} of {MaxRetries}")]
    private static partial void LogNetworkRetry(
        ILogger logger,
        string path,
        int attempt,
        int maxRetries);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Warning,
        Message = "Wildberries API request to {Path} timed out; retry attempt {Attempt} of {MaxRetries}")]
    private static partial void LogTimeoutRetry(
        ILogger logger,
        string path,
        int attempt,
        int maxRetries);
}
