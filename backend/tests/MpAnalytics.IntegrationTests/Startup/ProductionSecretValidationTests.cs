using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Ai;
using MpAnalytics.Api.Auth;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations;
using MpAnalytics.Infrastructure.Storage;

namespace MpAnalytics.IntegrationTests.Startup;

public sealed class ProductionSecretValidationTests
{
    [Fact]
    public void AddAppAuth_ProductionWithDevelopmentPlaceholders_RejectsTelegramBotToken()
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "000000000:dev-bot-token-not-for-production",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Jwt:SigningKey"] = TestConfiguration.SigningKey,
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<TelegramOptions>>().Value);

        Assert.Contains(
            "Telegram:BotToken",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "development placeholder",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddAppAuth_ProductionWithDevelopmentPlaceholders_RejectsJwtSigningKey()
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456789:production-like-token-0123456789",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Jwt:SigningKey"] = "dev-only-jwt-signing-key-change-me-0123456789",
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<JwtOptions>>().Value);

        Assert.Contains("Jwt:SigningKey", exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            "development placeholder",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddIntegrations_ProductionWithDevelopmentEncryptionKey_Rejects()
    {
        var configuration = BuildIntegrationsConfiguration(
            "bXAtYW5hbHl0aWNzLWRldi1vbmx5LTMyYnl0ZS1rZXk=");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<SecurityOptions>>().Value);

        Assert.Contains(
            "Security:TokenEncryptionKey",
            exception.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "development placeholder",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddIntegrations_ProductionWithPlaceholderInKeyRing_Rejects()
    {
        var configuration = BuildIntegrationsConfiguration(
            TestConfiguration.TokenEncryptionKey,
            new Dictionary<string, string?>
            {
                ["Security:ActiveKeyId"] = "k1",
                ["Security:KeyEncryptionKeys:k1"] = "bXAtYW5hbHl0aWNzLWRldi1vbmx5LTMyYnl0ZS1rZXk=",
            });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<SecurityOptions>>().Value);

        Assert.Contains("development placeholder", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddIntegrations_KeyRingWithInvalidKeyId_Rejects()
    {
        var configuration = BuildIntegrationsConfiguration(
            TestConfiguration.TokenEncryptionKey,
            new Dictionary<string, string?>
            {
                ["Security:ActiveKeyId"] = "bad id!",
                ["Security:KeyEncryptionKeys:bad id!"] = TestConfiguration.TokenEncryptionKey,
            });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<SecurityOptions>>().Value);

        Assert.Contains("Security:KeyEncryptionKeys", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddIntegrations_KeyRingWithoutActiveKey_Rejects()
    {
        var configuration = BuildIntegrationsConfiguration(
            TestConfiguration.TokenEncryptionKey,
            new Dictionary<string, string?>
            {
                ["Security:ActiveKeyId"] = "missing",
                ["Security:KeyEncryptionKeys:k1"] = TestConfiguration.TokenEncryptionKey,
            });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<SecurityOptions>>().Value);

        Assert.Contains("Security:ActiveKeyId", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddIntegrations_ValidKeyRing_ResolvesActiveKey()
    {
        var configuration = BuildIntegrationsConfiguration(
            TestConfiguration.TokenEncryptionKey,
            new Dictionary<string, string?>
            {
                ["Security:ActiveKeyId"] = "k2",
                ["Security:KeyEncryptionKeys:k1"] = TestConfiguration.TokenEncryptionKey,
                ["Security:KeyEncryptionKeys:k2"] = "aW50ZWdyYXRpb24tdGVzdC1rZXktbnVtLXR3by0zMmI=",
            });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: false);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<SecurityOptions>>().Value;
        var keyProvider = provider.GetRequiredService<IKeyEncryptionKeyProvider>();

        Assert.Equal(2, options.ResolveKeys().Count);
        Assert.Equal("k2", keyProvider.ActiveKeyId);
        Assert.True(keyProvider.TryGetKey("k1", out _));
        Assert.True(keyProvider.TryGetKey("k2", out _));
    }

    [Fact]
    public void AddStorage_ProductionWithDevelopmentSecretKey_Rejects()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Endpoint"] = "https://storage.example.test",
                ["Storage:Bucket"] = "mp-analytics",
                ["Storage:AccessKey"] = "production-access-key",
                ["Storage:SecretKey"] = "mp_analytics_dev_password",
                ["Storage:Region"] = "ru-central1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddStorage(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<StorageOptions>>().Value);

        Assert.Contains("Storage:SecretKey", exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            "development placeholder",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddAi_ProductionWithPlaceholderApiKey_Rejects()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ai:Enabled"] = "true",
                ["Ai:Mode"] = "Live",
                ["Ai:BaseUrl"] = "https://api.deepseek.com/v1",
                ["Ai:ApiKey"] = "CHANGE_ME_DEEPSEEK_API_KEY",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAi(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<AiOptions>>().Value);

        Assert.Contains("Ai:ApiKey", exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            "development placeholder",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddAppAuth_ProductionWithHttpTelegramApiBaseUrl_Rejects()
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456789:production-like-token-0123456789",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Telegram:ApiBaseUrl"] = "http://telegram.example.test",
            ["Jwt:SigningKey"] = TestConfiguration.SigningKey,
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<TelegramOptions>>().Value);

        Assert.Contains("Telegram:ApiBaseUrl", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddIntegrations_ProductionWithMockWb_Rejects()
    {
        var configuration = BuildIntegrationsConfiguration(
            TestConfiguration.TokenEncryptionKey,
            new Dictionary<string, string?> { ["Integrations:Wb:Mode"] = "Mock" });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<WbOptions>>().Value);

        Assert.Contains("Integrations:Wb:Mode", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddIntegrations_ProductionWithMockOzon_Rejects()
    {
        var configuration = BuildIntegrationsConfiguration(
            TestConfiguration.TokenEncryptionKey,
            new Dictionary<string, string?> { ["Integrations:Ozon:Mode"] = "Mock" });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<OzonOptions>>().Value);

        Assert.Contains("Integrations:Ozon:Mode", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddIntegrations_ProductionWithHttpWbBaseUrl_Rejects()
    {
        var configuration = BuildIntegrationsConfiguration(
            TestConfiguration.TokenEncryptionKey,
            new Dictionary<string, string?>
            {
                ["Integrations:Wb:ContentBaseUrl"] = "http://content-api.wildberries.ru",
            });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrations(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<WbOptions>>().Value);

        Assert.Contains("Integrations:Wb base URLs", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddStorage_ProductionWithHttpEndpoint_Rejects()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Endpoint"] = "http://storage.example.test",
                ["Storage:Bucket"] = "mp-analytics",
                ["Storage:AccessKey"] = "production-access-key",
                ["Storage:SecretKey"] = "production-secret-key",
                ["Storage:Region"] = "ru-central1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddStorage(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<StorageOptions>>().Value);

        Assert.Contains("Storage:Endpoint", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddStorage_ProductionWithPlaceholderBucket_Rejects()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Endpoint"] = "https://storage.example.test",
                ["Storage:Bucket"] = "CHANGE_ME_BUCKET",
                ["Storage:AccessKey"] = "production-access-key",
                ["Storage:SecretKey"] = "production-secret-key",
                ["Storage:Region"] = "ru-central1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddStorage(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<StorageOptions>>().Value);

        Assert.Contains("Storage:Bucket", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAi_ProductionWithMockMode_Rejects()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ai:Enabled"] = "true",
                ["Ai:Mode"] = "Mock",
                ["Ai:BaseUrl"] = "https://api.deepseek.com/v1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAi(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<AiOptions>>().Value);

        Assert.Contains("Ai:Mode", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAi_ProductionWithHttpBaseUrl_Rejects()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ai:Enabled"] = "true",
                ["Ai:Mode"] = "Live",
                ["Ai:BaseUrl"] = "http://api.deepseek.com/v1",
                ["Ai:ApiKey"] = "sk-production-key",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAi(configuration, isProduction: true);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<AiOptions>>().Value);

        Assert.Contains("Ai:BaseUrl", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("00:04:00")]
    [InlineData("00:31:00")]
    public void AddAppAuth_LifetimeOutsideAllowedRange_Rejects(string lifetime)
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456789:production-like-token-0123456789",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Jwt:SigningKey"] = TestConfiguration.SigningKey,
            ["Jwt:Lifetime"] = lifetime,
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<JwtOptions>>().Value);

        Assert.Contains("Jwt:Lifetime", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAppAuth_ProductionWithPlaceholderInKeyRing_Rejects()
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456789:production-like-token-0123456789",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Jwt:ActiveKeyId"] = "k1",
            ["Jwt:SigningKeys:k1"] = "dev-only-jwt-signing-key-change-me-0123456789",
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<JwtOptions>>().Value);

        Assert.Contains("Jwt:SigningKeys:k1", exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            "development placeholder",
            exception.Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddAppAuth_KeyRingWithShortKey_Rejects()
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456789:production-like-token-0123456789",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Jwt:ActiveKeyId"] = "k1",
            ["Jwt:SigningKeys:k1"] = "too-short",
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<JwtOptions>>().Value);

        Assert.Contains("Jwt:SigningKeys:k1", exception.Message, StringComparison.Ordinal);
        Assert.Contains("32 bytes", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAppAuth_KeyRingWithoutActiveKey_Rejects()
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456789:production-like-token-0123456789",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Jwt:ActiveKeyId"] = "missing",
            ["Jwt:SigningKeys:k1"] = TestConfiguration.SigningKey,
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<JwtOptions>>().Value);

        Assert.Contains("Jwt:ActiveKeyId", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAppAuth_ValidKeyRing_Accepts()
    {
        var configuration = BuildAuthConfiguration(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456789:production-like-token-0123456789",
            ["Telegram:WebhookSecret"] = "production-webhook-secret-0123456789",
            ["Jwt:ActiveKeyId"] = "k2",
            ["Jwt:SigningKeys:k1"] = TestConfiguration.SigningKey,
            ["Jwt:SigningKeys:k2"] = "integration-test-signing-key-2-0123456789abcdef",
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppAuth(configuration, isDevelopment: false);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<JwtOptions>>().Value;

        Assert.Equal("k2", options.ResolveActiveKeyId());
        Assert.Equal(2, options.ResolveSigningKeys().Count);
        Assert.Equal(TimeSpan.FromMinutes(15), options.Lifetime);
    }

    private static IConfiguration BuildAuthConfiguration(Dictionary<string, string?> values)
    {
        values.TryAdd("Jwt:Issuer", "mp-analytics");
        values.TryAdd("Jwt:Audience", "mp-analytics-api");
        values.TryAdd("Jwt:Lifetime", "00:15:00");
        values.TryAdd("Dev:AllowlistUsername", "dev");
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static IConfiguration BuildIntegrationsConfiguration(
        string encryptionKey,
        Dictionary<string, string?>? extra = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Security:TokenEncryptionKey"] = encryptionKey,
            ["Sync:InitialBackfillDays"] = "30",
            ["Sync:OverlapMinutes"] = "10",
            ["Sync:RawRetentionDays"] = "90",
            ["Sync:SnapshotRetentionDays"] = "90",
            ["Sync:Scheduling:TimeZone"] = "Europe/Moscow",
            ["Sync:Scheduling:FullSyncCron"] = "0 0 3 * * ?",
            ["Sync:Scheduling:OrdersStocksCron"] = "0 0/30 9-21 * * ?",
            ["Sync:Scheduling:RawCleanupCron"] = "0 30 3 * * ?",
            ["Metrics:Assortment:AbcThresholdA"] = "80",
            ["Metrics:Assortment:AbcThresholdB"] = "95",
            ["Metrics:Assortment:XyzThresholdX"] = "10",
            ["Metrics:Assortment:XyzThresholdY"] = "25",
        };
        foreach (var pair in extra ?? [])
        {
            values[pair.Key] = pair.Value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
