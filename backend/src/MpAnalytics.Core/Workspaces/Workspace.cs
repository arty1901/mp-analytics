namespace MpAnalytics.Core.Workspaces;

public sealed class Workspace
{
    public const int MaxNameLength = 128;
    public const string DefaultPersonalName = "Моё пространство";
    public const string LegacyName = "Основное";

    private Workspace()
    {
        Name = string.Empty;
    }

    private Workspace(
        Guid id,
        string name,
        Guid? createdBy,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? deletedAt)
    {
        Id = id;
        Name = name;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        DeletedAt = deletedAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    public static Workspace Create(
        string? name,
        Guid? createdBy,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            NormalizeName(name),
            createdBy is { } actor && actor != Guid.Empty ? actor : null,
            now,
            now,
            deletedAt: null);

    public void Rename(string? name, DateTimeOffset now)
    {
        EnsureNotDeleted();
        Name = NormalizeName(name);
        UpdatedAt = now;
    }

    public void MarkDeleted(DateTimeOffset now)
    {
        if (DeletedAt is { } deletedAt)
        {
            return;
        }

        DeletedAt = now;
        UpdatedAt = now;
    }

    public static string NormalizeName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ArgumentException("Workspace name must not be empty.", nameof(name));
        }

        if (trimmed.Length > MaxNameLength)
        {
            throw new ArgumentException(
                $"Workspace name must be at most {MaxNameLength} characters long.",
                nameof(name));
        }

        return trimmed;
    }

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw new InvalidOperationException("Workspace is deleted.");
        }
    }
}
