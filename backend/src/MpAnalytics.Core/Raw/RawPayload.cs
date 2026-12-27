namespace MpAnalytics.Core.Raw;

public sealed class RawPayload
{
    private RawPayload()
    {
        Endpoint = string.Empty;
        Payload = string.Empty;
    }

    private RawPayload(
        Guid id,
        Guid accountId,
        Guid? syncRunId,
        string endpoint,
        string? requestKey,
        string payload,
        DateTimeOffset fetchedAt,
        DateTimeOffset expiresAt)
    {
        Id = id;
        AccountId = accountId;
        SyncRunId = syncRunId;
        Endpoint = endpoint;
        RequestKey = requestKey;
        Payload = payload;
        FetchedAt = fetchedAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid? SyncRunId { get; private set; }

    public string Endpoint { get; private set; }

    public string? RequestKey { get; private set; }

    public string Payload { get; private set; }

    public DateTimeOffset FetchedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public static RawPayload Create(
        Guid accountId,
        Guid? syncRunId,
        string endpoint,
        string? requestKey,
        string payload,
        DateTimeOffset fetchedAt,
        DateTimeOffset expiresAt)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new ArgumentException("Raw payload endpoint must not be empty.", nameof(endpoint));
        }

        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("Raw payload must not be empty.", nameof(payload));
        }

        if (expiresAt <= fetchedAt)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expiresAt),
                expiresAt,
                "Expiration must be after fetch time.");
        }

        return new RawPayload(
            Guid.CreateVersion7(),
            accountId,
            syncRunId,
            endpoint.Trim(),
            string.IsNullOrWhiteSpace(requestKey) ? null : requestKey.Trim(),
            payload,
            fetchedAt,
            expiresAt);
    }
}
