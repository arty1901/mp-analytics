using System.Globalization;
using System.Text.Json;

namespace MpAnalytics.Ai.Tools;

internal sealed class AiToolArguments
{
    private readonly Dictionary<string, object?> values;

    private AiToolArguments(Dictionary<string, object?>? values)
    {
        this.values = values ?? new Dictionary<string, object?>(StringComparer.Ordinal);
    }

    public static AiToolArguments From(IEnumerable<KeyValuePair<string, object?>>? values)
    {
        if (values is null)
        {
            return new AiToolArguments(null);
        }

        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var pair in values)
        {
            copy[pair.Key] = pair.Value;
        }

        return new AiToolArguments(copy);
    }

    public int? GetInt(string name)
    {
        if (!values.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        if (value is JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Number)
            {
                if (element.TryGetInt64(out var integer))
                {
                    return ClampToInt(integer);
                }

                return element.TryGetDouble(out var number) ? ClampToInt(number) : null;
            }

            if (element.ValueKind == JsonValueKind.String)
            {
                return ParseInt(element.GetString());
            }

            return null;
        }

        return value switch
        {
            int integer => integer,
            long integer => ClampToInt(integer),
            short integer => integer,
            byte integer => integer,
            decimal number => ClampToInt((double)number),
            double number => ClampToInt(number),
            float number => ClampToInt(number),
            string text => ParseInt(text),
            _ => null,
        };
    }

    public string? GetString(string name, int maxLength = 256)
    {
        if (!values.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        string? text;
        if (value is JsonElement element)
        {
            text = element.ValueKind switch
            {
                JsonValueKind.String => element.GetString(),
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => element.GetRawText(),
                _ => null,
            };
        }
        else
        {
            text = value switch
            {
                string stringValue => stringValue,
                JsonElement => null,
                _ => Convert.ToString(value, CultureInfo.InvariantCulture),
            };
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private static int? ParseInt(string? text)
        => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;

    private static int ClampToInt(double value)
    {
        if (double.IsNaN(value))
        {
            return 0;
        }

        if (value >= int.MaxValue)
        {
            return int.MaxValue;
        }

        if (value <= int.MinValue)
        {
            return int.MinValue;
        }

        return (int)Math.Truncate(value);
    }
}
