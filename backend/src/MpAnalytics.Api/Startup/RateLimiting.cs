using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Auth;

namespace MpAnalytics.Api.Startup;

public static class RateLimitingPolicies
{
    public const string Auth = "auth";
    public const string Webhook = "webhook";
}

public static class RateLimiting
{
    public const string TooManyRequestsTitle = "Слишком много запросов. Попробуйте позже.";
    public const string PayloadTooLargeTitle = "Слишком большой запрос.";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<RateLimitingOptions>()
            .BindConfiguration(RateLimitingOptions.SectionName);
        services.AddRateLimiter(_ => { });
        services
            .AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>(
                (rateLimiterOptions, options) => Configure(rateLimiterOptions, options.Value));

        return services;
    }

    private static void Configure(RateLimiterOptions rateLimiterOptions, RateLimitingOptions options)
    {
        options.Validate();
        rateLimiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        rateLimiterOptions.OnRejected = async (context, _) =>
        {
            await Results
                .Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: TooManyRequestsTitle)
                .ExecuteAsync(context.HttpContext);
        };
        rateLimiterOptions.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
            context =>
            {
                if (context.Request.Path.StartsWithSegments(
                    "/health",
                    StringComparison.OrdinalIgnoreCase))
                {
                    return RateLimitPartition.GetNoLimiter("health");
                }

                var subject = context.User.FindFirstValue(JwtClaimNames.Subject);
                var partitionKey = string.IsNullOrWhiteSpace(subject)
                    ? $"ip:{ClientIp(context)}"
                    : $"user:{subject}";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = options.ApiPermitLimit,
                        Window = TimeSpan.FromSeconds(options.ApiWindowSeconds),
                        QueueLimit = 0,
                    });
            });
        rateLimiterOptions.AddPolicy(
            RateLimitingPolicies.Auth,
            context => RateLimitPartition.GetFixedWindowLimiter(
                $"auth:{ClientIp(context)}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = options.AuthPermitLimit,
                    Window = TimeSpan.FromSeconds(options.AuthWindowSeconds),
                    QueueLimit = 0,
                }));
        rateLimiterOptions.AddPolicy(
            RateLimitingPolicies.Webhook,
            context => RateLimitPartition.GetFixedWindowLimiter(
                $"webhook:{ClientIp(context)}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = options.WebhookPermitLimit,
                    Window = TimeSpan.FromSeconds(options.WebhookWindowSeconds),
                    QueueLimit = 0,
                }));
    }

    public static IApplicationBuilder UseApiRequestSizeLimit(
        this IApplicationBuilder app,
        RateLimitingOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);

        return app.Use(async (context, next) =>
        {
            if (context.Request.ContentLength is { } contentLength
                && contentLength > options.MaxRequestBodyBytes)
            {
                await Results
                    .Problem(
                        statusCode: StatusCodes.Status413PayloadTooLarge,
                        title: PayloadTooLargeTitle)
                    .ExecuteAsync(context);
                return;
            }

            await next(context);
        });
    }

    private static string ClientIp(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
