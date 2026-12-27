using System.Text.Json;
using Microsoft.Extensions.AI;

namespace MpAnalytics.Ai.Tools;

internal sealed class AiTool : AIFunction
{
    private readonly JsonElement schema;
    private readonly Func<AiToolArguments, CancellationToken, Task<AiToolResult>> execute;

    public AiTool(
        string name,
        string description,
        string schemaJson,
        Func<AiToolArguments, CancellationToken, Task<AiToolResult>> execute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaJson);
        ArgumentNullException.ThrowIfNull(execute);

        Name = name;
        Description = description;
        using var document = JsonDocument.Parse(schemaJson);
        schema = document.RootElement.Clone();
        this.execute = execute;
    }

    public override string Name { get; }

    public override string Description { get; }

    public override JsonElement JsonSchema => schema;

    public Task<AiToolResult> ExecuteAsync(AiToolArguments arguments, CancellationToken cancellationToken)
        => execute(arguments, cancellationToken);

    protected override async ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments,
        CancellationToken cancellationToken)
    {
        var result = await execute(AiToolArguments.From(arguments), cancellationToken)
            .ConfigureAwait(false);
        return result.ToJson();
    }
}
