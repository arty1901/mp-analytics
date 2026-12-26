using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Auth;

namespace MpAnalytics.Api.Auth;

public sealed class DevelopmentJwtSigningKeyPostConfigure : IPostConfigureOptions<JwtOptions>
{
    public void PostConfigure(string? name, JwtOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            options.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        }
    }
}
