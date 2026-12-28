using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MpAnalytics.Core.Auth;

public static class TelegramInitDataValidator
{
    public const int MaxInitDataLength = 16_384;
    public static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(5);

    private const int HashLengthInHex = 64;

    private static readonly JsonSerializerOptions UserJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static InitDataValidationResult Validate(
        string? initData,
        string botToken,
        TimeSpan maxAge,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(initData))
        {
            return Invalid(InitDataValidationError.EmptyInitData);
        }

        if (initData.Length > MaxInitDataLength)
        {
            return Invalid(InitDataValidationError.Malformed);
        }

        if (!TryParseFields(initData, out var fields))
        {
            return Invalid(InitDataValidationError.Malformed);
        }

        if (!fields.TryGetValue("hash", out var providedHash))
        {
            return Invalid(InitDataValidationError.MissingHash);
        }

        if (!IsHashValid(fields, providedHash, botToken))
        {
            return Invalid(InitDataValidationError.InvalidHash);
        }

        if (!fields.TryGetValue("auth_date", out var authDateValue))
        {
            return Invalid(InitDataValidationError.MissingAuthDate);
        }

        if (!TryParseAuthDate(authDateValue, out var authDate))
        {
            return Invalid(InitDataValidationError.Malformed);
        }

        if (now - authDate > maxAge)
        {
            return Invalid(InitDataValidationError.AuthDateExpired);
        }

        if (authDate - now > MaxFutureSkew)
        {
            return Invalid(InitDataValidationError.AuthDateInFuture);
        }

        if (!fields.TryGetValue("user", out var userJson))
        {
            return Invalid(InitDataValidationError.MissingUser);
        }

        TelegramUser? user;
        try
        {
            user = JsonSerializer.Deserialize<TelegramUser>(userJson, UserJsonOptions);
        }
        catch (JsonException)
        {
            return Invalid(InitDataValidationError.InvalidUser);
        }

        if (user is null || user.Id <= 0)
        {
            return Invalid(InitDataValidationError.InvalidUser);
        }

        fields.TryGetValue("query_id", out var queryId);
        return InitDataValidationResult.Valid(user, queryId, authDate);
    }

    private static InitDataValidationResult Invalid(InitDataValidationError error)
        => InitDataValidationResult.Invalid(error);

    private static bool TryParseFields(string initData, out Dictionary<string, string> fields)
    {
        fields = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var pair in initData.Split('&'))
        {
            if (pair.Length == 0)
            {
                return false;
            }

            var separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                return false;
            }

            if (!TryDecode(pair[..separator], out var key)
                || !TryDecode(pair[(separator + 1)..], out var value))
            {
                return false;
            }

            if (key.Length == 0 || !fields.TryAdd(key, value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryDecode(string value, out string decoded)
    {
        try
        {
            decoded = Uri.UnescapeDataString(value.Replace("+", " ", StringComparison.Ordinal));
            return true;
        }
        catch (UriFormatException)
        {
            decoded = string.Empty;
            return false;
        }
    }

    private static bool IsHashValid(
        Dictionary<string, string> fields,
        string providedHash,
        string botToken)
    {
        if (providedHash.Length != HashLengthInHex)
        {
            return false;
        }

        byte[] providedHashBytes;
        try
        {
            providedHashBytes = Convert.FromHexString(providedHash);
        }
        catch (FormatException)
        {
            return false;
        }

        var dataCheckString = string.Join(
            '\n',
            fields
                .Where(pair => pair.Key != "hash")
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}={pair.Value}"));

        var secretKey = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes("WebAppData"),
            Encoding.UTF8.GetBytes(botToken));
        var computedHash = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString));

        return CryptographicOperations.FixedTimeEquals(computedHash, providedHashBytes);
    }

    private static bool TryParseAuthDate(string value, out DateTimeOffset authDate)
    {
        authDate = default;

        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var unixSeconds))
        {
            return false;
        }

        try
        {
            authDate = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
