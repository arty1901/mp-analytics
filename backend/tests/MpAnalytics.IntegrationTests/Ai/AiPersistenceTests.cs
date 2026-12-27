using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Infrastructure.Persistence;
using Npgsql;

namespace MpAnalytics.IntegrationTests.Ai;

[Collection(ApiTestGroup.Name)]
public sealed class AiPersistenceTests(ApiFactory factory)
{
    [Theory]
    [InlineData("ix_ai_messages_user_created_at")]
    [InlineData("ix_ai_messages_created_at")]
    [InlineData("ux_ai_usage_user_date")]
    public async Task RequiredIndexesExist(string indexName)
    {
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM pg_indexes
                WHERE schemaname = 'public' AND indexname = @indexName
            )
            """;
        command.Parameters.AddWithValue("indexName", indexName);

        var exists = (bool)(await command.ExecuteScalarAsync())!;
        Assert.True(exists, $"Expected index '{indexName}' to exist.");
    }

    [Fact]
    public async Task TryConsumeQuestionAsync_EnforcesDailyLimitAtomically()
    {
        var userId = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 27);
        var now = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var tasks = Enumerable.Range(0, 8)
            .Select(_ => ConsumeAsync(userId, day, dailyLimit: 5, now))
            .ToList();

        var results = await Task.WhenAll(tasks);

        Assert.Equal(5, results.Count(result => result.Allowed));
        Assert.Equal(3, results.Count(result => !result.Allowed));
        Assert.Equal([1, 2, 3, 4, 5], results
            .Where(result => result.Allowed)
            .Select(result => result.QuestionsToday)
            .Order()
            .ToList());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var usage = await db.AiUsage
            .AsNoTracking()
            .SingleAsync(row => row.UserId == userId && row.UsageDate == day);
        Assert.Equal(5, usage.QuestionCount);
        Assert.Equal(0, usage.TotalTokens);
    }

    [Fact]
    public async Task AddTokensAsync_IncrementsUsageCounters()
    {
        var userId = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 27);
        var now = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var consumed = await ConsumeAsync(userId, day, dailyLimit: 50, now);
        Assert.True(consumed.Allowed);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAiUsageRepository>();
            await repository.AddTokensAsync(
                userId,
                day,
                12,
                8,
                now.AddSeconds(1),
                CancellationToken.None);
            await repository.AddTokensAsync(
                userId,
                day,
                3,
                2,
                now.AddSeconds(2),
                CancellationToken.None);
        }

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var usage = await db.AiUsage
            .AsNoTracking()
            .SingleAsync(row => row.UserId == userId && row.UsageDate == day);
        Assert.Equal(1, usage.QuestionCount);
        Assert.Equal(15, usage.PromptTokens);
        Assert.Equal(10, usage.CompletionTokens);
        Assert.Equal(25, usage.TotalTokens);
        Assert.Equal(now.AddSeconds(2), usage.UpdatedAt);
    }

    [Fact]
    public async Task AddAsync_PersistsMessageJournal()
    {
        var message = AiMessage.Create(
            userId: null,
            question: "Почему упала выручка?",
            context: "weekly_digest",
            answer: "Ответ по данным.",
            tools: ["get_kpi", "explain_variance"],
            model: "deepseek-flash",
            tokens: new AiTokenUsage(100, 40, 140),
            cached: false,
            fallback: false,
            durationMs: 850,
            periodFrom: new DateOnly(2026, 12, 14),
            periodTo: new DateOnly(2026, 12, 20),
            marketplace: Marketplace.Wb,
            createdAt: new DateTimeOffset(2026, 12, 21, 6, 0, 0, TimeSpan.Zero));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAiMessageRepository>();
            await repository.AddAsync(message, CancellationToken.None);
        }

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.AiMessages
            .AsNoTracking()
            .SingleAsync(row => row.Id == message.Id);
        Assert.Null(stored.UserId);
        Assert.Equal("Почему упала выручка?", stored.Question);
        Assert.Equal("weekly_digest", stored.Context);
        Assert.Equal("Ответ по данным.", stored.Answer);
        Assert.Equal("get_kpi,explain_variance", stored.Tools);
        Assert.Equal("deepseek-flash", stored.Model);
        Assert.Equal(100, stored.PromptTokens);
        Assert.Equal(40, stored.CompletionTokens);
        Assert.Equal(140, stored.TotalTokens);
        Assert.False(stored.Cached);
        Assert.False(stored.Fallback);
        Assert.Equal(850, stored.DurationMs);
        Assert.Equal(new DateOnly(2026, 12, 14), stored.PeriodFrom);
        Assert.Equal(new DateOnly(2026, 12, 20), stored.PeriodTo);
        Assert.Equal(Marketplace.Wb, stored.Marketplace);
        Assert.Equal(message.CreatedAt, stored.CreatedAt);
    }

    private async Task<AiUsageConsumeResult> ConsumeAsync(
        Guid userId,
        DateOnly day,
        int dailyLimit,
        DateTimeOffset now)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAiUsageRepository>();
        return await repository.TryConsumeQuestionAsync(
            userId,
            day,
            dailyLimit,
            now,
            CancellationToken.None);
    }
}
