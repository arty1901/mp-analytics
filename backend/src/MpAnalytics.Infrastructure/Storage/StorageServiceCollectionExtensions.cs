using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Security;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.Infrastructure.Storage;

public static class StorageServiceCollectionExtensions
{
    public static IServiceCollection AddStorage(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isProduction = false)
    {
        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .Validate(
                options => IsHttpUrl(options.Endpoint, allowHttp: !isProduction),
                "Storage:Endpoint must be an absolute http(s) URL (https in Production).")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.PublicEndpoint)
                    || IsHttpUrl(options.PublicEndpoint, allowHttp: !isProduction),
                "Storage:PublicEndpoint must be an absolute http(s) URL (https in Production).")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Bucket),
                "Storage:Bucket is required.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.AccessKey),
                "Storage:AccessKey is required.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.SecretKey),
                "Storage:SecretKey is required.")
            .Validate(
                options => !isProduction || !SecretPlaceholderGuard.IsPlaceholder(options.Bucket),
                "Storage:Bucket must not be a development placeholder in Production.")
            .Validate(
                options => !isProduction || !SecretPlaceholderGuard.IsPlaceholder(options.AccessKey),
                "Storage:AccessKey must not be a development placeholder in Production.")
            .Validate(
                options => !isProduction || !SecretPlaceholderGuard.IsPlaceholder(options.SecretKey),
                "Storage:SecretKey must not be a development placeholder in Production.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Region),
                "Storage:Region is required.")
            .ValidateOnStart();

        services.AddSingleton<IFileStorage, S3FileStorage>();

        return services;
    }

    private static bool IsHttpUrl(string? value, bool allowHttp)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || (allowHttp && uri.Scheme == Uri.UriSchemeHttp));
}
