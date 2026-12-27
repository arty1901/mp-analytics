using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Accounts;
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

        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<WbTokenService>();

        return services;
    }
}
