using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MpAnalytics.IntegrationTests;

internal static class TelegramInitData
{
    internal static string Create(
        long userId,
        string? username,
        DateTimeOffset authDate,
        string? botToken = null,
        bool includeSignature = true)
    {
        var user = new Dictionary<string, object?>
        {
            ["id"] = userId,
            ["first_name"] = "Тест",
            ["last_name"] = "Пользователь",
            ["language_code"] = "ru",
        };

        if (username is not null)
        {
            user["username"] = username;
        }

        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = authDate.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ["chat_instance"] = "8428207699325161155",
            ["chat_type"] = "private",
            ["query_id"] = "AAHintegrationTestQueryId000000",
            ["user"] = JsonSerializer.Serialize(user),
        };

        if (includeSignature)
        {
            fields["signature"] = "integration-test-signature";
        }

        var dataCheckString = string.Join(
            '\n',
            fields.Select(pair => $"{pair.Key}={pair.Value}"));
        var secretKey = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes("WebAppData"),
            Encoding.UTF8.GetBytes(botToken ?? TestConfiguration.BotToken));
        var hash = Convert.ToHexString(
                HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString)))
            .ToLowerInvariant();

        var pairs = fields
            .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}")
            .Append($"hash={hash}");

        return string.Join('&', pairs);
    }
}
