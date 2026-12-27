namespace MpAnalytics.Core.Storage;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    public string Endpoint { get; set; } = string.Empty;

    /// <summary>
    /// Внешний адрес S3 для presigned-ссылок, если API обращается к хранилищу
    /// по внутреннему адресу (например, из Docker Compose). Пусто — используется Endpoint.
    /// </summary>
    public string? PublicEndpoint { get; set; }

    public string Bucket { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string Region { get; set; } = "us-east-1";
}
