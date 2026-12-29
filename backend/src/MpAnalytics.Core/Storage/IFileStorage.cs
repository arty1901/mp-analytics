namespace MpAnalytics.Core.Storage;

public interface IFileStorage
{
    Task EnsureBucketAsync(CancellationToken cancellationToken);

    Task PutAsync(
        string key,
        ReadOnlyMemory<byte> content,
        string contentType,
        CancellationToken cancellationToken);

    Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);

    Task DeletePrefixAsync(string prefix, CancellationToken cancellationToken);

    string GetPresignedDownloadUrl(string key, TimeSpan ttl);

    Task SetPrefixExpirationAsync(
        string prefix,
        int expirationDays,
        CancellationToken cancellationToken);
}
