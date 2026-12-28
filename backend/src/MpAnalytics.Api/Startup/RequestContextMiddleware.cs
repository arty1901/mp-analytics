using System.Diagnostics;
using System.Text.RegularExpressions;

namespace MpAnalytics.Api.Startup;

public sealed partial class RequestContextMiddleware(
    RequestDelegate next,
    ILogger<RequestContextMiddleware> logger)
{
    public const string CorrelationIdHeader = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(
            context.Request.Headers[CorrelationIdHeader].ToString());
        context.TraceIdentifier = correlationId;

        var responseHeaders = context.Response.Headers;
        responseHeaders[CorrelationIdHeader] = correlationId;
        responseHeaders["X-Content-Type-Options"] = "nosniff";
        responseHeaders["Referrer-Policy"] = "strict-origin-when-cross-origin";
        if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            responseHeaders.CacheControl = "no-store";
        }

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationIdHeader] = correlationId;
            return Task.CompletedTask;
        });

        var started = Stopwatch.GetTimestamp();
        var statusCode = StatusCodes.Status500InternalServerError;
        using (logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlationId,
        }))
        {
            try
            {
                await next(context);
                statusCode = context.Response.StatusCode;
            }
            finally
            {
                var elapsedMs = Math.Round(
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    1);
                LogRequestCompleted(
                    logger,
                    context.Request.Method,
                    context.Request.Path.Value ?? "/",
                    statusCode,
                    elapsedMs,
                    correlationId);
            }
        }
    }

    internal static string ResolveCorrelationId(string? candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate)
            && candidate.Length <= 64
            && CorrelationIdPattern().IsMatch(candidate))
        {
            return candidate;
        }

        return Guid.NewGuid().ToString("N");
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex CorrelationIdPattern();

    [LoggerMessage(EventId = 3001, Level = LogLevel.Information,
        Message = "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms, correlationId={CorrelationId}")]
    private static partial void LogRequestCompleted(
        ILogger logger,
        string method,
        string path,
        int statusCode,
        double elapsedMs,
        string correlationId);
}
