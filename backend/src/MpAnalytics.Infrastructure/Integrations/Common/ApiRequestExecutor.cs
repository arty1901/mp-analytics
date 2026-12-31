using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace MpAnalytics.Infrastructure.Integrations.Common;

internal sealed partial class ApiRequestExecutor(
    HttpClient httpClient,
    TimeProvider timeProvider,
    string providerName,
    int maxRetries,
    TimeSpan retryBaseDelay,
    ILogger logger)
{
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);

    public async Task<string> SendAsync(
        Func<HttpRequestMessage> requestFactory,
        Func<int?, string, Exception?, Exception> exceptionFactory,
        Func<CancellationToken, Task>? waitForRateLimit,
        string path,
        CancellationToken cancellationToken)
    {
        var maxAttempts = maxRetries + 1;

        for (var attempt = 1; ; attempt++)
        {
            if (waitForRateLimit is not null)
            {
                await waitForRateLimit(cancellationToken);
            }

            using var request = requestFactory();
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
                    throw exceptionFactory(
                        null,
                        $"{providerName} API request failed after {attempt} attempts.",
                        exception);
                }

                LogNetworkRetry(logger, providerName, path, attempt, maxRetries);
                await DelayBeforeRetryAsync(attempt, retryAfter: null, cancellationToken);
                continue;
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt >= maxAttempts)
                {
                    throw exceptionFactory(
                        null,
                        $"{providerName} API request timed out after {attempt} attempts.",
                        exception);
                }

                LogTimeoutRetry(logger, providerName, path, attempt, maxRetries);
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
                    LogStatusRetry(logger, providerName, path, statusCode, attempt, maxRetries);
                    await DelayBeforeRetryAsync(attempt, GetRetryAfter(response), cancellationToken);
                    continue;
                }

                var errorDetail = BuildErrorDetail(body);
                var message = string.IsNullOrWhiteSpace(errorDetail)
                    ? $"{providerName} API request to {path} failed with status {statusCode}."
                    : $"{providerName} API request to {path} failed with status {statusCode}: {errorDetail}";
                throw exceptionFactory(statusCode, message, null);
            }
        }
    }

    private static string? BuildErrorDetail(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        var detail = ExtractProviderMessage(body) ?? body;
        detail = detail.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (detail.Length == 0)
        {
            return null;
        }

        const int maxLength = 400;
        return detail.Length <= maxLength ? detail : detail[..maxLength] + "…";
    }

    private static string? ExtractProviderMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var message = ReadStringProperty(document.RootElement, "message")
                ?? ReadStringProperty(document.RootElement, "errorText")
                ?? ReadStringProperty(document.RootElement, "error");
            var code = document.RootElement.TryGetProperty("code", out var codeElement)
                && (codeElement.ValueKind == JsonValueKind.Number || codeElement.ValueKind == JsonValueKind.String)
                    ? codeElement.GetRawText()
                    : null;
            if (string.IsNullOrWhiteSpace(message))
            {
                return code is null ? null : $"code {code}";
            }

            return code is null ? message : $"code {code}: {message}";
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadStringProperty(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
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
        if (retryAfter is not null)
        {
            if (retryAfter.Delta is { } delta)
            {
                return delta > TimeSpan.Zero ? delta : null;
            }

            if (retryAfter.Date is { } date)
            {
                var delay = date - timeProvider.GetUtcNow();
                return delay > TimeSpan.Zero ? delay : null;
            }
        }

        if (response.Headers.TryGetValues("X-Ratelimit-Retry", out var values))
        {
            foreach (var value in values)
            {
                if (double.TryParse(
                        value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var seconds)
                    && seconds > 0d)
                {
                    return TimeSpan.FromSeconds(seconds);
                }
            }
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
            : TimeSpan.FromTicks(retryBaseDelay.Ticks * (1L << Math.Min(attempt - 1, 10)));

        if (delay > MaxRetryDelay)
        {
            delay = MaxRetryDelay;
        }

        await Task.Delay(delay, timeProvider, cancellationToken);
    }

    [LoggerMessage(EventId = 2101, Level = LogLevel.Warning,
        Message = "{Provider} API request to {Path} failed with status {StatusCode}; retry attempt {Attempt} of {MaxRetries}")]
    private static partial void LogStatusRetry(
        ILogger logger,
        string provider,
        string path,
        int statusCode,
        int attempt,
        int maxRetries);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Warning,
        Message = "{Provider} API request to {Path} failed with a network error; retry attempt {Attempt} of {MaxRetries}")]
    private static partial void LogNetworkRetry(
        ILogger logger,
        string provider,
        string path,
        int attempt,
        int maxRetries);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Warning,
        Message = "{Provider} API request to {Path} timed out; retry attempt {Attempt} of {MaxRetries}")]
    private static partial void LogTimeoutRetry(
        ILogger logger,
        string provider,
        string path,
        int attempt,
        int maxRetries);
}
