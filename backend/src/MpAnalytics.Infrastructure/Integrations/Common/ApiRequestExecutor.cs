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

                throw exceptionFactory(
                    statusCode,
                    $"{providerName} API request failed with status {statusCode}.",
                    null);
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
