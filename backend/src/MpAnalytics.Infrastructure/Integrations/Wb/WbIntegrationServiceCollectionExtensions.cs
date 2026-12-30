using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Sync;

namespace MpAnalytics.Infrastructure.Integrations.Wb;

public static class WbIntegrationServiceCollectionExtensions
{
    public static IServiceCollection AddWbIntegration(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isProduction = false)
    {
        services.AddOptions<WbOptions>()
            .Bind(configuration.GetSection(WbOptions.SectionName))
            .Validate(
                options => IsSupportedMode(options.Mode),
                "Integrations:Wb:Mode must be either Mock or Live.")
            .Validate(
                options => !isProduction || !options.IsMock,
                "Integrations:Wb:Mode=Live is required in Production.")
            .Validate(
                options => IsAbsoluteHttpUrl(options.ContentBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.PricesBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.StatisticsBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.CommonBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.AdvertBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.AnalyticsBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.FeedbacksBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.FinanceBaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.SuppliesBaseUrl, isProduction),
                "Integrations:Wb base URLs must be absolute http(s) URLs (https in Production).")
            .Validate(
                options => options.RequestTimeout > TimeSpan.Zero,
                "Integrations:Wb:RequestTimeout must be positive.")
            .Validate(
                options => options.MaxRetries is >= 0 and <= 10,
                "Integrations:Wb:MaxRetries must be between 0 and 10.")
            .Validate(
                options => options.RetryBaseDelay > TimeSpan.Zero,
                "Integrations:Wb:RetryBaseDelay must be positive.")
            .Validate(
                options => options.CardsPageSize > 0 && options.PricesPageSize > 0,
                "Integrations:Wb page sizes must be positive.")
            .Validate(
                options => options.CardsPerMinute > 0
                    && options.PricesPerMinute > 0
                    && options.StocksPerMinute > 0
                    && options.OrdersPerMinute > 0
                    && options.SalesPerMinute > 0
                    && options.AdsPerMinute > 0
                    && options.FunnelPerMinute > 0
                    && options.ReviewsPerMinute > 0
                    && options.QuestionsPerMinute > 0
                    && options.SearchPerMinute > 0
                    && options.FinancePerMinute > 0
                    && options.SuppliesPerMinute > 0,
                "Integrations:Wb rate limits must be positive.")
            .ValidateOnStart();

        services.AddScoped<WbTokenService>();

        services.AddSingleton<IWbRateLimiter, WbRateLimiter>();
        services.AddSingleton<MockWbClient>();
        services.AddHttpClient<LiveWbClient>((provider, client) =>
        {
            client.Timeout = provider.GetRequiredService<IOptions<WbOptions>>().Value.RequestTimeout;
        });
        services.AddScoped<IWbClient>(provider =>
            provider.GetRequiredService<IOptions<WbOptions>>().Value.IsMock
                ? provider.GetRequiredService<MockWbClient>()
                : provider.GetRequiredService<LiveWbClient>());
        services.AddScoped<IWbTokenValidator>(provider => provider.GetRequiredService<IWbClient>());
        services.AddScoped<WbSyncRunner>();
        services.AddScoped<IWbSyncRunner>(provider => provider.GetRequiredService<WbSyncRunner>());
        services.AddScoped<ISyncRunner>(provider => provider.GetRequiredService<WbSyncRunner>());

        return services;
    }

    private static bool IsSupportedMode(string? mode)
        => string.Equals(mode, WbOptions.MockMode, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode, WbOptions.LiveMode, StringComparison.OrdinalIgnoreCase);

    private static bool IsAbsoluteHttpUrl(string? value, bool requireHttps)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps
                || (!requireHttps && uri.Scheme == Uri.UriSchemeHttp));
}
