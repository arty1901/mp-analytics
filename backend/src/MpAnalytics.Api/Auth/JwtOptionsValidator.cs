using System.Text;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Security;

namespace MpAnalytics.Api.Auth;

public sealed class JwtOptionsValidator(bool isDevelopment) : IValidateOptions<JwtOptions>
{
    private const int MinSigningKeyBytes = 32;
    private const int MaxKeyIdLength = 64;

    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            errors.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            errors.Add("Jwt:Audience is required.");
        }

        if (options.Lifetime < TimeSpan.FromMinutes(JwtOptions.MinLifetimeMinutes)
            || options.Lifetime > TimeSpan.FromMinutes(JwtOptions.MaxLifetimeMinutes))
        {
            errors.Add("Jwt:Lifetime must be between 00:05:00 and 00:30:00.");
        }

        if (options.SigningKeys is { Count: > 0 } signingKeys)
        {
            if (string.IsNullOrWhiteSpace(options.ActiveKeyId)
                || !signingKeys.ContainsKey(options.ActiveKeyId))
            {
                errors.Add("Jwt:ActiveKeyId must reference a key in Jwt:SigningKeys.");
            }

            foreach (var pair in signingKeys)
            {
                var field = $"Jwt:SigningKeys:{pair.Key}";
                if (string.IsNullOrWhiteSpace(pair.Key) || !IsValidKeyId(pair.Key))
                {
                    errors.Add(
                        $"{field} has an invalid key id; use up to {MaxKeyIdLength} letters, digits, '.', '_' or '-'.");
                }

                if (string.IsNullOrWhiteSpace(pair.Value)
                    || Encoding.UTF8.GetByteCount(pair.Value) < MinSigningKeyBytes)
                {
                    errors.Add($"{field} must be at least {MinSigningKeyBytes} bytes.");
                }

                if (!isDevelopment && SecretPlaceholderGuard.IsPlaceholder(pair.Value))
                {
                    errors.Add(
                        $"{field} must not be a development placeholder in Production.");
                }
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(options.SigningKey)
                || Encoding.UTF8.GetByteCount(options.SigningKey) < MinSigningKeyBytes)
            {
                errors.Add($"Jwt:SigningKey must be at least {MinSigningKeyBytes} bytes.");
            }

            if (!isDevelopment && SecretPlaceholderGuard.IsPlaceholder(options.SigningKey))
            {
                errors.Add("Jwt:SigningKey must not be a development placeholder in Production.");
            }
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsValidKeyId(string keyId)
        => keyId.Length is > 0 and <= MaxKeyIdLength
            && keyId.All(character =>
                char.IsAsciiLetterOrDigit(character)
                || character is '.' or '_' or '-');
}
