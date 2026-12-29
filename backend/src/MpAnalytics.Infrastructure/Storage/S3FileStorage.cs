using System.Net;
using System.Runtime.InteropServices;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.Infrastructure.Storage;

public sealed class S3FileStorage : IFileStorage, IDisposable
{
    private const string DefaultContentType = "application/octet-stream";

    private readonly StorageOptions options;
    private readonly AmazonS3Client client;
    private readonly AmazonS3Client presignClient;
    private readonly string presignEndpoint;
    private readonly TimeProvider timeProvider;

    public S3FileStorage(
        IOptions<StorageOptions> options,
        TimeProvider timeProvider,
        ILogger<S3FileStorage> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        this.options = options.Value;
        this.timeProvider = timeProvider;
        presignEndpoint = string.IsNullOrWhiteSpace(this.options.PublicEndpoint)
            ? this.options.Endpoint
            : this.options.PublicEndpoint.Trim();
        var credentials = new BasicAWSCredentials(this.options.AccessKey, this.options.SecretKey);
        client = new AmazonS3Client(credentials, CreateClientConfig(this.options.Endpoint, this.options.Region));
        presignClient = new AmazonS3Client(credentials, CreateClientConfig(presignEndpoint, this.options.Region));
    }

    public async Task EnsureBucketAsync(CancellationToken cancellationToken)
    {
        try
        {
            await client.PutBucketAsync(options.Bucket, cancellationToken);
        }
        catch (AmazonS3Exception exception) when (IsAlreadyExists(exception))
        {
            // Bucket already exists: ensure is idempotent.
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new StorageException("File storage bucket initialization failed.", exception);
        }
    }

    public async Task PutAsync(
        string key,
        ReadOnlyMemory<byte> content,
        string contentType,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stream = CreateReadOnlyStream(content);
            await client.PutObjectAsync(
                new PutObjectRequest
                {
                    BucketName = options.Bucket,
                    Key = key,
                    InputStream = stream,
                    ContentType = string.IsNullOrWhiteSpace(contentType)
                        ? DefaultContentType
                        : contentType,
                    DisableDefaultChecksumValidation = true,
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new StorageException("File storage write failed.", exception);
        }
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetObjectAsync(options.Bucket, key, cancellationToken);
            await using var stream = response.ResponseStream;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
        catch (AmazonS3Exception exception) when (IsNotFound(exception))
        {
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new StorageException("File storage read failed.", exception);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await client.DeleteObjectAsync(options.Bucket, key, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new StorageException("File storage delete failed.", exception);
        }
    }

    public async Task DeletePrefixAsync(string prefix, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                var response = await client.ListObjectsV2Async(
                    new ListObjectsV2Request
                    {
                        BucketName = options.Bucket,
                        Prefix = prefix,
                    },
                    cancellationToken);
                var keys = response.S3Objects?.Select(item => item.Key).ToList() ?? [];
                if (keys.Count == 0)
                {
                    break;
                }

                var deleteResponse = await client.DeleteObjectsAsync(
                    new DeleteObjectsRequest
                    {
                        BucketName = options.Bucket,
                        Objects = keys.Select(key => new KeyVersion { Key = key }).ToList(),
                    },
                    cancellationToken);
                if (deleteResponse.DeleteErrors is { Count: > 0 })
                {
                    throw new StorageException("File storage prefix delete returned object errors.");
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new StorageException("File storage prefix delete failed.", exception);
        }
    }

    public string GetPresignedDownloadUrl(string key, TimeSpan ttl)
    {
        try
        {
            var request = new GetPreSignedUrlRequest
            {
                BucketName = options.Bucket,
                Key = key,
                Verb = HttpVerb.GET,
                Expires = timeProvider.GetUtcNow().UtcDateTime.Add(ttl),
                Protocol = presignEndpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? Protocol.HTTPS
                    : Protocol.HTTP,
            };
            return presignClient.GetPreSignedURL(request);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new StorageException("File storage presigned URL generation failed.", exception);
        }
    }

    public async Task SetPrefixExpirationAsync(
        string prefix,
        int expirationDays,
        CancellationToken cancellationToken)
    {
        try
        {
            var ruleId = $"expire-{prefix.Trim('/').Replace('/', '-')}";
            var configuration = new LifecycleConfiguration
            {
                Rules =
                [
                    new LifecycleRule
                    {
                        Id = ruleId,
                        Filter = new LifecycleFilter { Prefix = prefix },
                        Status = LifecycleRuleStatus.Enabled,
                        Expiration = new LifecycleRuleExpiration { Days = expirationDays },
                    },
                ],
            };
            await client.PutLifecycleConfigurationAsync(
                new PutLifecycleConfigurationRequest
                {
                    BucketName = options.Bucket,
                    Configuration = configuration,
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new StorageException("File storage lifecycle configuration failed.", exception);
        }
    }

    public void Dispose()
    {
        client.Dispose();
        presignClient.Dispose();
    }

    private static MemoryStream CreateReadOnlyStream(ReadOnlyMemory<byte> content)
    {
        if (MemoryMarshal.TryGetArray(content, out ArraySegment<byte> segment)
            && segment.Array is not null)
        {
            return new MemoryStream(
                segment.Array,
                segment.Offset,
                segment.Count,
                writable: false,
                publiclyVisible: false);
        }

        return new MemoryStream(content.ToArray(), writable: false);
    }

    private static AmazonS3Config CreateClientConfig(string endpoint, string region)
        => new()
        {
            ServiceURL = endpoint,
            ForcePathStyle = true,
            UseHttp = endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
            AuthenticationRegion = region,
        };

    private static bool IsAlreadyExists(AmazonS3Exception exception)
        => exception.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists"
            || exception.StatusCode == HttpStatusCode.Conflict;

    private static bool IsNotFound(AmazonS3Exception exception)
        => exception.StatusCode == HttpStatusCode.NotFound
            || exception.ErrorCode is "NoSuchKey" or "NotFound";
}
