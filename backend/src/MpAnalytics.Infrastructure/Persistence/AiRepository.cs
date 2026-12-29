using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AiRepository(
    AppDbContext dbContext,
    IWorkspaceContext workspaceContext) :
    IAiUsageRepository,
    IAiMessageRepository
{
    private const string ConsumeQuestionSql = """
        INSERT INTO ai_usage (
            id,
            workspace_id,
            user_id,
            usage_date,
            question_count,
            prompt_tokens,
            completion_tokens,
            total_tokens,
            updated_at)
        VALUES (@id, @workspaceId, @userId, @usageDate, 1, 0, 0, 0, @now)
        ON CONFLICT (workspace_id, user_id, usage_date) DO UPDATE
        SET question_count = ai_usage.question_count + 1,
            updated_at = EXCLUDED.updated_at
        WHERE ai_usage.question_count < @dailyLimit
        RETURNING question_count
        """;

    public async Task<AiUsageConsumeResult> TryConsumeQuestionAsync(
        Guid workspaceId,
        Guid userId,
        DateOnly day,
        int dailyLimit,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace(workspaceId);

        var connection = dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ConsumeQuestionSql;
            command.Transaction = dbContext.Database.CurrentTransaction?.GetDbTransaction();
            AddParameter(command, "id", Guid.CreateVersion7());
            AddParameter(command, "workspaceId", workspaceId);
            AddParameter(command, "userId", userId);
            AddParameter(command, "usageDate", day);
            AddParameter(command, "now", now);
            AddParameter(command, "dailyLimit", dailyLimit);

            var result = await command.ExecuteScalarAsync(cancellationToken);
            if (result is null or DBNull)
            {
                return new AiUsageConsumeResult(false, dailyLimit, dailyLimit);
            }

            var count = Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture);
            return new AiUsageConsumeResult(true, count, dailyLimit);
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    public async Task AddTokensAsync(
        Guid workspaceId,
        Guid userId,
        DateOnly day,
        long promptTokens,
        long completionTokens,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace(workspaceId);

        var prompt = Math.Max(0, promptTokens);
        var completion = Math.Max(0, completionTokens);
        var total = prompt + completion;
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE ai_usage
            SET prompt_tokens = prompt_tokens + {prompt},
                completion_tokens = completion_tokens + {completion},
                total_tokens = total_tokens + {total},
                updated_at = {now}
            WHERE workspace_id = {workspaceId}
              AND user_id = {userId}
              AND usage_date = {day}
            """,
            cancellationToken);
    }

    public async Task AddAsync(AiMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        EnsureWorkspace(message.WorkspaceId);
        dbContext.AiMessages.Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private Guid EnsureWorkspace(Guid workspaceId)
    {
        if (workspaceId == Guid.Empty)
        {
            throw new ArgumentException("Workspace id must not be empty.", nameof(workspaceId));
        }

        if (!workspaceContext.IsScoped || workspaceContext.WorkspaceId != workspaceId)
        {
            throw new InvalidOperationException(
                "Workspace context does not match the requested AI workspace.");
        }

        return workspaceId;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
