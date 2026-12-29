using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Security;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Api.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddAppAuth(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        services.AddOptions<TelegramOptions>()
            .Bind(configuration.GetSection(TelegramOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.BotToken),
                "Telegram:BotToken is required.")
            .Validate(
                options => isDevelopment || !SecretPlaceholderGuard.IsPlaceholder(options.BotToken),
                "Telegram:BotToken must not be a development placeholder in Production.")
            .Validate(
                options => options.InitDataMaxAge > TimeSpan.Zero,
                "Telegram:InitDataMaxAge must be positive.")
            .Validate(
                options => isDevelopment || !string.IsNullOrWhiteSpace(options.WebhookSecret),
                "Telegram:WebhookSecret is required.")
            .Validate(
                options => isDevelopment || !SecretPlaceholderGuard.IsPlaceholder(options.WebhookSecret),
                "Telegram:WebhookSecret must not be a development placeholder in Production.")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.ApiBaseUrl)
                    || Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out var uri)
                        && (uri.Scheme == Uri.UriSchemeHttps
                            || (isDevelopment && uri.Scheme == Uri.UriSchemeHttp)),
                "Telegram:ApiBaseUrl must be an absolute http(s) URL (https in Production).")
            .ValidateOnStart();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>>(
            new JwtOptionsValidator(isDevelopment));

        services.AddOptions<DevOptions>()
            .Bind(configuration.GetSection(DevOptions.SectionName))
            .Validate(
                options => TelegramUsername.Normalize(options.AllowlistUsername) is not null,
                "Dev:AllowlistUsername must be a valid username.")
            .ValidateOnStart();

        if (isDevelopment)
        {
            services.AddSingleton<IPostConfigureOptions<JwtOptions>, DevelopmentJwtSigningKeyPostConfigure>();
        }

        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<IAllowlistRepository, AllowedUserRepository>();
        services.AddScoped<AllowlistService>();
        services.AddScoped<AuthService>();
        services.AddSingleton<JwtTokenService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;

                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKeyResolver = (_, _, keyId, _) =>
                        ResolveSigningKeys(jwt, keyId),
                    NameClaimType = JwtClaimNames.Name,
                    RoleClaimType = "role",
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var subject = context.Principal?
                            .FindFirst(JwtClaimNames.Subject)?.Value;
                        if (!Guid.TryParse(subject, out var userId))
                        {
                            context.Fail("Invalid token subject.");
                            return;
                        }

                        var repository = context.HttpContext.RequestServices
                            .GetRequiredService<IAllowlistRepository>();
                        var user = await repository.FindByIdAsync(
                            userId,
                            context.HttpContext.RequestAborted);
                        if (user is null || !user.IsActive)
                        {
                            context.Fail("Allowlist user is not active.");
                            return;
                        }

                        var tokenVersionClaim = context.Principal?
                            .FindFirst(JwtClaimNames.TokenVersion)?.Value;
                        if (!int.TryParse(
                                tokenVersionClaim,
                                NumberStyles.None,
                                CultureInfo.InvariantCulture,
                                out var tokenVersion)
                            || tokenVersion != user.TokenVersion)
                        {
                            context.Fail("Token has been revoked.");
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        await WriteProblemAsync(
                            context.HttpContext,
                            StatusCodes.Status401Unauthorized,
                            "Требуется авторизация");
                    },
                    OnForbidden = context => WriteProblemAsync(
                        context.HttpContext,
                        StatusCodes.Status403Forbidden,
                        "Доступ запрещён"),
                };
            });

        services.AddAuthorization();

        return services;
    }

    private static IEnumerable<SecurityKey> ResolveSigningKeys(
        JwtOptions jwt,
        string? keyId)
    {
        if (string.IsNullOrWhiteSpace(keyId))
        {
            return [];
        }

        var signingKeys = jwt.ResolveSigningKeys();
        if (!signingKeys.TryGetValue(keyId, out var signingKey)
            || string.IsNullOrWhiteSpace(signingKey))
        {
            return [];
        }

        return
        [
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey))
            {
                KeyId = keyId,
            },
        ];
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string title)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.StatusCode = statusCode;

        await context.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = statusCode,
                Title = title,
            },
            options: null,
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }
}
