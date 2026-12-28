using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Ai;
using MpAnalytics.Api.Auth;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Storage;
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

    private static IConfiguration BuildAuthConfiguration(Dictionary<string, string?> values)
    {
        values.TryAdd("Jwt:Issuer", "mp-analytics");
        values.TryAdd("Jwt:Audience", "mp-analytics-api");
        values.TryAdd("Jwt:Lifetime", "01:00:00");
        values.TryAdd("Dev:AllowlistUsername", "dev");
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static IConfiguration BuildIntegrationsConfiguration(string encryptionKey)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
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
            })
            .Build();
}
