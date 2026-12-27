using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Security;

namespace MpAnalytics.Infrastructure.Integrations.Wb;

public static class WbIntegrationServiceCollectionExtensions
{
    public static IServiceCollection AddWbIntegration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<SecurityOptions>()
            .Bind(configuration.GetSection(SecurityOptions.SectionName))
            .Validate(
                options => AesGcmSecretProtector.IsValidKey(options.TokenEncryptionKey),
                "Security:TokenEncryptionKey must be a base64-encoded 32-byte key.")
            .ValidateOnStart();

        services.AddOptions<WbOptions>()
            .Bind(configuration.GetSection(WbOptions.SectionName))
            .Validate(
                options => IsSupportedMode(options.Mode),
                "Integrations:Wb:Mode must be either Mock or Live.")
            .Validate(
                options => IsAbsoluteHttpUrl(options.ContentBaseUrl)
                    && IsAbsoluteHttpUrl(options.PricesBaseUrl)
                    && IsAbsoluteHttpUrl(options.StatisticsBaseUrl)
                    && IsAbsoluteHttpUrl(options.CommonBaseUrl),
                "Integrations:Wb base URLs must be absolute http(s) URLs.")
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
                    && options.SalesPerMinute > 0,
                "Integrations:Wb rate limits must be positive.")
            .ValidateOnStart();

        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<IAccountRepository, AccountRepository>();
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

        return services;
    }

    private static bool IsSupportedMode(string? mode)
        => string.Equals(mode, WbOptions.MockMode, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode, WbOptions.LiveMode, StringComparison.OrdinalIgnoreCase);

    private static bool IsAbsoluteHttpUrl(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
