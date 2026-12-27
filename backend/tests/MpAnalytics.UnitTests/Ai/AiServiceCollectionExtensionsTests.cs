using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Ai;
using MpAnalytics.Ai.Tools;
using MpAnalytics.Core.Ai;

namespace MpAnalytics.UnitTests.Ai;

public sealed class AiServiceCollectionExtensionsTests
{
    [Fact]
    public void AddAi_MockModeWithoutApiKey_RegistersMockClientAndMockReviews()
    {
        var services = new ServiceCollection();
        services.AddAi(BuildConfiguration(("Mode", "Mock")));
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AiOptions>>().Value;
        Assert.True(options.Enabled);
        Assert.Equal(AiOptions.MockMode, options.Mode);
        Assert.Equal(50, options.DailyQuestionLimit);
        Assert.IsType<MockChatClient>(provider.GetRequiredService<IChatClient>());
        Assert.Same(provider.GetRequiredService<AiAnswerCache>(), provider.GetRequiredService<AiAnswerCache>());

        using var scope = provider.CreateScope();
        Assert.IsType<MockReviewInsightsRepository>(
            scope.ServiceProvider.GetRequiredService<IReviewInsightsRepository>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ReviewInsightsService>());
    }

    [Fact]
    public void AddAi_LiveModeWithApiKey_RegistersLiveClientAndEmptyReviews()
    {
        var services = new ServiceCollection();
        services.AddAi(BuildConfiguration(("Mode", "Live"), ("ApiKey", "test-key")));
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AiOptions>>().Value;
        Assert.Equal(AiOptions.LiveMode, options.Mode);
        var client = provider.GetRequiredService<IChatClient>();
        Assert.IsNotType<MockChatClient>(client);

        using var scope = provider.CreateScope();
        Assert.IsType<EmptyReviewInsightsRepository>(
            scope.ServiceProvider.GetRequiredService<IReviewInsightsRepository>());
    }

    [Fact]
    public void AddAi_DisabledLiveWithoutApiKey_IsValidAndUsesMockClient()
    {
        var services = new ServiceCollection();
        services.AddAi(BuildConfiguration(("Mode", "Live"), ("Enabled", "false")));
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AiOptions>>().Value;
        Assert.False(options.Enabled);
        Assert.IsType<MockChatClient>(provider.GetRequiredService<IChatClient>());
    }

    [Fact]
    public void AddAi_DefaultConfiguration_RequiresApiKeyForLiveMode()
    {
        var services = new ServiceCollection();
        services.AddAi(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<AiOptions>>().Value);
        Assert.Contains(
            exception.Failures,
            failure => failure.Contains("Ai:ApiKey", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Mode", "Unknown")]
    [InlineData("BaseUrl", "not-a-url")]
    [InlineData("BaseUrl", "ftp://example.test/v1")]
    [InlineData("TimeoutSeconds", "0")]
    [InlineData("TimeoutSeconds", "-5")]
    [InlineData("DailyQuestionLimit", "0")]
    [InlineData("DailyQuestionLimit", "1001")]
    [InlineData("CacheTtlMinutes", "0")]
    [InlineData("MaxQuestionLength", "0")]
    [InlineData("MaxQuestionLength", "4001")]
    [InlineData("MaxToolIterations", "0")]
    [InlineData("MaxToolIterations", "9")]
    public void AddAi_InvalidConfiguration_FailsValidation(string key, string value)
    {
        var services = new ServiceCollection();
        services.AddAi(BuildConfiguration(("Mode", "Mock"), (key, value)));
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<AiOptions>>().Value);
    }

    private static IConfiguration BuildConfiguration(params (string Key, string Value)[] values)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            settings[$"Ai:{key}"] = value;
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
    }
}
