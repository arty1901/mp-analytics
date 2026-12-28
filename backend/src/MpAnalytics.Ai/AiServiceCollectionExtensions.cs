using System.ClientModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MpAnalytics.Ai.Tools;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Security;
using OpenAI;

namespace MpAnalytics.Ai;

public static class AiServiceCollectionExtensions
{
    public static IServiceCollection AddAi(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isProduction = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<AiOptions>()
            .Bind(configuration.GetSection(AiOptions.SectionName))
            .Validate(
                options => options.IsMock || options.IsLive,
                "Ai:Mode must be 'Mock' or 'Live'.")
            .Validate(
                options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri)
                    && (uri.Scheme == Uri.UriSchemeHttps
                        || (!isProduction && uri.Scheme == Uri.UriSchemeHttp)),
                "Ai:BaseUrl must be an absolute HTTP(S) URL (https in Production).")
            .Validate(
                options => !isProduction || !options.IsMock,
                "Ai:Mode=Live is required in Production.")
            .Validate(
                options => options.TimeoutSeconds > 0,
                "Ai:TimeoutSeconds must be positive.")
            .Validate(
                options => options.DailyQuestionLimit is >= 1 and <= 1000,
                "Ai:DailyQuestionLimit must be between 1 and 1000.")
            .Validate(
                options => options.CacheTtlMinutes > 0,
                "Ai:CacheTtlMinutes must be positive.")
            .Validate(
                options => options.MaxQuestionLength is >= 1 and <= 4000,
                "Ai:MaxQuestionLength must be between 1 and 4000.")
            .Validate(
                options => options.MaxToolIterations is >= 1 and <= 8,
                "Ai:MaxToolIterations must be between 1 and 8.")
            .Validate(
                options => !options.Enabled
                    || !options.IsLive
                    || !string.IsNullOrWhiteSpace(options.ApiKey),
                "Ai:ApiKey must be configured when Ai:Enabled=true and Ai:Mode=Live.")
            .Validate(
                options => !isProduction
                    || !options.Enabled
                    || !options.IsLive
                    || !SecretPlaceholderGuard.IsPlaceholder(options.ApiKey),
                "Ai:ApiKey must not be a development placeholder in Production.")
            .ValidateOnStart();

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<IChatClient>(sp => CreateChatClient(
            sp.GetRequiredService<IOptions<AiOptions>>().Value));
        services.AddSingleton<AiAnswerCache>();
        services.TryAddScoped<IReviewInsightsRepository>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            return options.IsMock
                ? new MockReviewInsightsRepository(sp.GetRequiredService<TimeProvider>())
                : new EmptyReviewInsightsRepository();
        });
        services.AddScoped<ReviewInsightsService>();
        services.AddScoped<AiToolCatalog>();
        services.AddScoped<AiAssistant>();
        services.AddScoped<IAiAssistant>(sp => sp.GetRequiredService<AiAssistant>());
        services.AddScoped<IWeeklyInsightsGenerator>(sp => sp.GetRequiredService<AiAssistant>());
        return services;
    }

    private static IChatClient CreateChatClient(AiOptions options)
    {
        if (!options.Enabled || options.IsMock)
        {
            return new MockChatClient();
        }

        var endpoint = new Uri(options.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute);
        var clientOptions = new OpenAIClientOptions
        {
            Endpoint = endpoint,
            NetworkTimeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
        };
        var client = new OpenAIClient(new ApiKeyCredential(options.ApiKey), clientOptions);
        return client.GetChatClient(options.Model).AsIChatClient();
    }
}
