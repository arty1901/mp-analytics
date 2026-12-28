namespace MpAnalytics.IntegrationTests;

internal static class TestConfiguration
{
    internal const string BotToken = "123456789:TEST_TOKEN_for_integration_tests";

    internal const string SigningKey = "integration-test-signing-key-0123456789abcdef";

    internal const string TokenEncryptionKey = "aW50ZWdyYXRpb24tdGVzdC0zMi1ieXRlLWtleS12YWw=";

    internal const string S3AccessKey = "integration-test-s3-key";

    internal const string S3SecretKey = "integration-test-s3-secret";

    internal const string S3Bucket = "mp-analytics-test";

    internal const string WebhookSecret = "integration-test-webhook-secret";
}

internal static class ProductionTestConfiguration
{
    internal static readonly Dictionary<string, string?> Overrides = new()
    {
        ["Telegram:ApiBaseUrl"] = string.Empty,
        ["Storage:Endpoint"] = "https://storage.example.test",
        ["Storage:PublicEndpoint"] = "https://storage.example.test",
        ["Ai:Mode"] = "Live",
        ["Ai:ApiKey"] = "sk-integration-test-key",
        ["Integrations:Wb:Mode"] = "Live",
        ["Integrations:Ozon:Mode"] = "Live",
    };
}
