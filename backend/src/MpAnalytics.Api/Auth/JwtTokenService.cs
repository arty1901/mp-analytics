using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MpAnalytics.Core.Auth;

namespace MpAnalytics.Api.Auth;

public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    public IssuedToken CreateToken(AllowedUser user)
    {
        var jwt = options.Value;
        var issuedAt = timeProvider.GetUtcNow();
        var expiresAt = issuedAt.Add(jwt.Lifetime);
        var activeKeyId = jwt.ResolveActiveKeyId();
        var signingKeys = jwt.ResolveSigningKeys();
        if (string.IsNullOrWhiteSpace(activeKeyId)
            || !signingKeys.TryGetValue(activeKeyId, out var signingKey)
            || string.IsNullOrWhiteSpace(signingKey))
        {
            throw new InvalidOperationException("JWT active signing key is not configured.");
        }

        var claims = new List<Claim>
        {
            new(JwtClaimNames.Subject, user.Id.ToString()),
            new(JwtClaimNames.Name, user.Username),
            new(JwtClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtClaimNames.TokenVersion, user.TokenVersion.ToString(CultureInfo.InvariantCulture)),
        };

        if (user.TelegramUserId is { } telegramUserId)
        {
            claims.Add(new Claim(
                JwtClaimNames.TelegramUserId,
                telegramUserId.ToString(CultureInfo.InvariantCulture)));
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey))
                {
                    KeyId = activeKeyId,
                },
                SecurityAlgorithms.HmacSha256),
        };

        var accessToken = new JsonWebTokenHandler().CreateToken(descriptor);
        return new IssuedToken(accessToken, expiresAt);
    }
}

public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt);
