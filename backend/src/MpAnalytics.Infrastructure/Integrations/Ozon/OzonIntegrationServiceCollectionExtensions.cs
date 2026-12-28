using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Sync;

namespace MpAnalytics.Infrastructure.Integrations.Ozon;

public static class OzonIntegrationServiceCollectionExtensions
{
    public static IServiceCollection AddOzonIntegration(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isProduction = false)
    {
        services.AddOptions<OzonOptions>()
            .Bind(configuration.GetSection(OzonOptions.SectionName))
            .Validate(
                options => IsSupportedMode(options.Mode),
                "Integrations:Ozon:Mode must be either Mock or Live.")
            .Validate(
                options => !isProduction || !options.IsMock,
                "Integrations:Ozon:Mode=Live is required in Production.")
            .Validate(
                options => IsAbsoluteHttpUrl(options.BaseUrl, isProduction)
                    && IsAbsoluteHttpUrl(options.PerformanceBaseUrl, isProduction),
                "Integrations:Ozon base URLs must be absolute http(s) URLs (https in Production).")
            .Validate(
                options => options.RequestTimeout > TimeSpan.Zero,
                "Integrations:Ozon:RequestTimeout must be positive.")
            .Validate(
                options => options.MaxRetries is >= 0 and <= 10,
                "Integrations:Ozon:MaxRetries must be between 0 and 10.")
            .Validate(
                options => options.RetryBaseDelay > TimeSpan.Zero,
                "Integrations:Ozon:RetryBaseDelay must be positive.")
            .Validate(
                options => options.ProductsPageSize > 0
                    && options.InfoBatchSize > 0
                    && options.PricesPageSize > 0
                    && options.StocksPageSize > 0
                    && options.PostingsPageSize > 0,
                "Integrations:Ozon page sizes must be positive.")
            .Validate(
                options => options.ProductsPerMinute > 0
                    && options.ProductInfoPerMinute > 0
                    && options.PricesPerMinute > 0
                    && options.StocksPerMinute > 0
                    && options.PostingsPerMinute > 0
                    && options.AdsPerMinute > 0
                    && options.FunnelPerMinute > 0
                    && options.ReviewsPerMinute > 0
                    && options.QuestionsPerMinute > 0
                    && options.SearchPerMinute > 0
                    && options.FinancePerMinute > 0
                    && options.SuppliesPerMinute > 0
                    && options.CompetitorsPerMinute > 0,
                "Integrations:Ozon rate limits must be positive.")
            .ValidateOnStart();

        services.AddSingleton<IOzonRateLimiter, OzonRateLimiter>();
        services.AddSingleton<MockOzonClient>();
        services.AddHttpClient<LiveOzonClient>((provider, client) =>
        {
            client.Timeout = provider.GetRequiredService<IOptions<OzonOptions>>().Value.RequestTimeout;
        });
        services.AddScoped<IOzonClient>(provider =>
            provider.GetRequiredService<IOptions<OzonOptions>>().Value.IsMock
                ? provider.GetRequiredService<MockOzonClient>()
                : provider.GetRequiredService<LiveOzonClient>());
        services.AddScoped<IOzonCredentialsValidator>(provider => provider.GetRequiredService<IOzonClient>());
        services.AddScoped<OzonCredentialsService>();
        services.AddScoped<OzonSyncRunner>();
        services.AddScoped<IOzonSyncRunner>(provider => provider.GetRequiredService<OzonSyncRunner>());
        services.AddScoped<ISyncRunner>(provider => provider.GetRequiredService<OzonSyncRunner>());

        return services;
    }

    private static bool IsSupportedMode(string? mode)
        => string.Equals(mode, OzonOptions.MockMode, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode, OzonOptions.LiveMode, StringComparison.OrdinalIgnoreCase);

    private static bool IsAbsoluteHttpUrl(string? value, bool requireHttps)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps
                || (!requireHttps && uri.Scheme == Uri.UriSchemeHttp));
}
