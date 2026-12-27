using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Storage;
using MpAnalytics.Infrastructure.Storage;

namespace MpAnalytics.IntegrationTests.Storage;

[Collection(ApiTestGroup.Name)]
public sealed class S3FileStorageTests(ApiFactory factory)
{
    [Fact]
    public async Task EnsureBucket_IsIdempotent()
    {
        var storage = factory.Services.GetRequiredService<IFileStorage>();

        await storage.EnsureBucketAsync(CancellationToken.None);
        await storage.EnsureBucketAsync(CancellationToken.None);
    }

    [Fact]
    public async Task PutGetPresignDelete_RoundTripsObject()
    {
        var storage = factory.Services.GetRequiredService<IFileStorage>();
        await storage.EnsureBucketAsync(CancellationToken.None);
        var key = $"tests/{Guid.NewGuid():N}/report.bin";
        var content = Encoding.UTF8.GetBytes("hello-report-storage");

        await storage.PutAsync(key, content, "application/octet-stream", CancellationToken.None);
        var loaded = await storage.GetAsync(key, CancellationToken.None);
        Assert.Equal(content, loaded);

        var url = storage.GetPresignedDownloadUrl(key, TimeSpan.FromMinutes(5));
        using var httpClient = new HttpClient();
        var downloaded = await httpClient.GetByteArrayAsync(url);
        Assert.Equal(content, downloaded);

        await storage.DeleteAsync(key, CancellationToken.None);
        Assert.Null(await storage.GetAsync(key, CancellationToken.None));
        await storage.DeleteAsync(key, CancellationToken.None);
    }

    [Fact]
    public async Task Get_MissingKey_ReturnsNull()
    {
        var storage = factory.Services.GetRequiredService<IFileStorage>();
        await storage.EnsureBucketAsync(CancellationToken.None);

        var result = await storage.GetAsync($"tests/{Guid.NewGuid():N}/missing.bin", CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task SetPrefixExpiration_StoresLifecycleRule()
    {
        var storage = factory.Services.GetRequiredService<IFileStorage>();
        await storage.EnsureBucketAsync(CancellationToken.None);

        await storage.SetPrefixExpirationAsync("reports/", 30, CancellationToken.None);

        using var client = CreateClient();
        var response = await client.GetLifecycleConfigurationAsync(
            TestConfiguration.S3Bucket,
            CancellationToken.None);
        Assert.Contains(
            response.Configuration.Rules,
            rule => (rule.Filter?.Prefix == "reports/"
                    || rule.Filter?.LifecycleFilterPredicate is LifecyclePrefixPredicate predicate
                        && predicate.Prefix == "reports/")
                && rule.Expiration?.Days == 30
                && rule.Status == LifecycleRuleStatus.Enabled);
    }

    [Fact]
    public async Task WrongCredentials_ThrowStorageExceptionWithoutSecret()
    {
        const string secret = "do-not-leak-this-secret";
        var storage = new S3FileStorage(
            Options.Create(new StorageOptions
            {
                Endpoint = factory.S3Endpoint,
                Bucket = TestConfiguration.S3Bucket,
                AccessKey = "invalid-access-key",
                SecretKey = secret,
                Region = "us-east-1",
            }),
            TimeProvider.System,
            NullLogger<S3FileStorage>.Instance);

        var exception = await Assert.ThrowsAsync<StorageException>(() => storage.PutAsync(
            $"tests/{Guid.NewGuid():N}/denied.bin",
            new byte[] { 1, 2, 3 },
            "application/octet-stream",
            CancellationToken.None));

        Assert.DoesNotContain(secret, exception.Message, StringComparison.Ordinal);
        Assert.Contains("File storage", exception.Message, StringComparison.Ordinal);
    }

    private AmazonS3Client CreateClient()
    {
        var config = new AmazonS3Config
        {
            ServiceURL = factory.S3Endpoint,
            ForcePathStyle = true,
            UseHttp = factory.S3Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
            AuthenticationRegion = "us-east-1",
        };
        return new AmazonS3Client(
            new BasicAWSCredentials(TestConfiguration.S3AccessKey, TestConfiguration.S3SecretKey),
            config);
    }
}
