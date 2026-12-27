using System.Text;
using MpAnalytics.Core.Ai;

namespace MpAnalytics.Core.Bot;

public static class AiTextFormatter
{
    public static string Format(AiAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        var builder = new StringBuilder(answer.Text.Trim());
        if (answer.Table is { Rows.Count: > 0 } table)
        {
            builder.AppendLine().AppendLine();
            builder.AppendLine(table.Title);
            builder.AppendLine(string.Join(" | ", table.Columns.Select(column => column.Label)));
            foreach (var row in table.Rows)
            {
                builder.AppendLine(string.Join(
                    " | ",
                    table.Columns.Select(column =>
                        row.TryGetValue(column.Key, out var value) && !string.IsNullOrWhiteSpace(value)
                            ? value
                            : "—")));
            }
        }

        return builder.ToString().TrimEnd();
    }
}
