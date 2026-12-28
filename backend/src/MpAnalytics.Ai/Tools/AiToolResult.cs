using MpAnalytics.Core.Ai;

namespace MpAnalytics.Ai.Tools;

internal sealed record AiToolResult(
    bool Available,
    string Summary,
    object? Data,
    AiTable? Table)
{
    public static AiToolResult Ok(string summary, object? data, AiTable? table = null)
        => new(true, summary, data, table);

    public static AiToolResult Unavailable(string summary, object? data = null)
        => new(false, summary, data, null);

    public string ToJson()
    {
        var payload = new ToolPayload(
            Available,
            Untrusted: true,
            Summary,
            Data,
            Table is null
                ? null
                : new ToolTablePayload(
                    Table.Title,
                    Table.Columns
                        .Select(column => new ToolColumnPayload(
                            column.Key,
                            column.Label,
                            FormatName(column.Format)))
                        .ToList(),
                    Table.Rows));
        return AiJson.Serialize(payload);
    }

    private static string FormatName(AiColumnFormat format)
        => format switch
        {
            AiColumnFormat.Text => "text",
            AiColumnFormat.Money => "money",
            AiColumnFormat.Count => "count",
            AiColumnFormat.Percent => "percent",
            AiColumnFormat.Number => "number",
            AiColumnFormat.Date => "date",
            _ => "text",
        };

    private sealed record ToolPayload(
        bool Available,
        bool Untrusted,
        string Summary,
        object? Data,
        ToolTablePayload? Table);

    private sealed record ToolTablePayload(
        string Title,
        IReadOnlyList<ToolColumnPayload> Columns,
        IReadOnlyList<IReadOnlyDictionary<string, string>> Rows);

    private sealed record ToolColumnPayload(string Key, string Label, string Format);
}
