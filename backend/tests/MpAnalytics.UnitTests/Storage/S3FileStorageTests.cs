using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Storage;
using MpAnalytics.Infrastructure.Storage;

namespace MpAnalytics.UnitTests.Storage;

public sealed class S3FileStorageTests
{
    [Fact]
    public void GetPresignedDownloadUrl_UsesPublicEndpointForBrowser()
    {
        using var storage = CreateStorage(publicEndpoint: "http://localhost:9000");

        var url = storage.GetPresignedDownloadUrl("reports/2026/12/file.xlsx", TimeSpan.FromHours(24));
        var uri = new Uri(url);

        Assert.Equal("http", uri.Scheme);
        Assert.Equal("localhost", uri.Host);
        Assert.Equal(9000, uri.Port);
        Assert.Equal("/mp-analytics/reports/2026/12/file.xlsx", uri.AbsolutePath);
        Assert.Contains("X-Amz-Signature=", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public void GetPresignedDownloadUrl_WithoutPublicEndpoint_UsesStorageEndpoint()
    {
        using var storage = CreateStorage(publicEndpoint: null);

        var url = storage.GetPresignedDownloadUrl("reports/file.xlsx", TimeSpan.FromMinutes(5));
        var uri = new Uri(url);

        Assert.Equal("s3", uri.Host);
        Assert.Equal(9000, uri.Port);
        Assert.Equal("/mp-analytics/reports/file.xlsx", uri.AbsolutePath);
    }

    [Fact]
    public void AddStorage_RejectsInvalidPublicEndpoint()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Endpoint"] = "http://s3:9000",
                ["Storage:PublicEndpoint"] = "not-a-url",
                ["Storage:Bucket"] = "mp-analytics",
                ["Storage:AccessKey"] = "access",
                ["Storage:SecretKey"] = "secret",
                ["Storage:Region"] = "us-east-1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStorage(configuration);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<StorageOptions>>().Value);

        Assert.Contains("Storage:PublicEndpoint", exception.Message, StringComparison.Ordinal);
    }

    private static S3FileStorage CreateStorage(string? publicEndpoint)
        => new(
            Options.Create(new StorageOptions
            {
                Endpoint = "http://s3:9000",
                PublicEndpoint = publicEndpoint,
                Bucket = "mp-analytics",
                AccessKey = "access",
                SecretKey = "secret",
                Region = "us-east-1",
            }),
            TimeProvider.System,
            NullLogger<S3FileStorage>.Instance);
}
