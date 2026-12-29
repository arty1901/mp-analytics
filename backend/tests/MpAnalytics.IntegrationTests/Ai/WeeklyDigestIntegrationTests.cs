using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Workspaces;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Ai;

[Collection(ApiTestGroup.Name)]
public sealed class WeeklyDigestIntegrationTests(ApiFactory factory)
{
    [Fact]
    public async Task ScheduleWeeklyReportsAsync_CreatesJobsAndSendsDigestWithMockAiInsight()
    {
        var alice = AllowedUser.Create("weekly_alice", 7001, DateTimeOffset.UtcNow);
        var bob = AllowedUser.Create("weekly_bob", 7002, DateTimeOffset.UtcNow);
        var allowlist = new FakeDigestAllowlistRepository(factory, [alice, bob]);
        var messenger = new RecordingDigestMessenger();
        var queue = new RecordingReportQueue();
        using var digestHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Ai:Mode"] = "Mock",
                }))
            .ConfigureTestServices(services =>
            {
                services.RemoveAll<IAllowlistRepository>();
                services.AddSingleton<IAllowlistRepository>(allowlist);
                services.RemoveAll<ITelegramMessenger>();
                services.AddSingleton<ITelegramMessenger>(messenger);
                services.RemoveAll<IReportJobEnqueuer>();
                services.AddSingleton<IReportJobEnqueuer>(queue);
            }));
        var startedAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        Guid workspaceId;
        try
        {
            int created;
            await using (var scope = digestHost.Services.CreateAsyncScope())
            {
                workspaceId = (await scope.ServiceProvider
                    .GetRequiredService<IWorkspaceRepository>()
                    .ListActiveWorkspaceIdsAsync(CancellationToken.None))[0];
                scope.ServiceProvider.GetRequiredService<IWorkspaceContext>().EnterSystem(workspaceId);
                var digestService = scope.ServiceProvider.GetRequiredService<TelegramDigestService>();
                created = await digestService.ScheduleWeeklyReportsAsync(CancellationToken.None);
            }

            Assert.Equal(2, created);
            Assert.Equal(2, queue.Enqueued.Count);
            Assert.Equal(2, messenger.Messages.Count);
            Assert.All(messenger.Messages, message =>
            {
                Assert.Contains("Недельный дайджест за", message.Text, StringComparison.Ordinal);
                Assert.Contains("Сводка за", message.Text, StringComparison.Ordinal);
                Assert.Contains("ИИ-комментарий:", message.Text, StringComparison.Ordinal);
                Assert.Contains("Изменения за", message.Text, StringComparison.Ordinal);
            });
            Assert.Contains(messenger.Messages, message => message.ChatId == 7001);
            Assert.Contains(messenger.Messages, message => message.ChatId == 7002);

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var journal = await db.AiMessages
                .AsNoTracking()
                .Where(row =>
                    row.WorkspaceId == workspaceId
                    && row.Context == "weekly_digest"
                    && row.CreatedAt >= startedAt)
                .ToListAsync();
            var message = Assert.Single(journal);
            Assert.Equal(workspaceId, message.WorkspaceId);
            Assert.Null(message.UserId);
            Assert.False(message.Cached);
            Assert.False(message.Fallback);
            Assert.Equal(100, message.TotalTokens);
            Assert.Equal(
                "explain_variance,get_ads_efficiency,get_stock_health,get_funnel,get_reviews_summary",
                message.Tools);
            Assert.Equal("deepseek-flash", message.Model);
        }
        finally
        {
            await CleanupAsync(startedAt, queue.Enqueued);
        }
    }

    private async Task CleanupAsync(DateTimeOffset startedAt, List<Guid> jobIds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.AiMessages
            .Where(row => row.Context == "weekly_digest" && row.CreatedAt >= startedAt)
            .ExecuteDeleteAsync();
        if (jobIds.Count > 0)
        {
            await db.ReportJobs
                .Where(job => jobIds.Contains(job.Id))
                .ExecuteDeleteAsync();
        }
    }

    private sealed class FakeDigestAllowlistRepository(
        ApiFactory factory,
        IReadOnlyList<AllowedUser> recipients)
        : IAllowlistRepository
    {
        public Task<IReadOnlyList<AllowedUser>> ListActiveTelegramRecipientsAsync(
            Guid workspaceId,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AllowedUser>>(
                recipients.Where(user => user.IsActive && user.TelegramUserId != null).ToList());

        public Task<AllowedUser?> FindByIdAsync(
            Guid id,
            CancellationToken cancellationToken)
            => Task.FromResult<AllowedUser?>(recipients.FirstOrDefault(user => user.Id == id));

        public Task<AllowedUser?> FindByTelegramUserIdAsync(
            long telegramUserId,
            CancellationToken cancellationToken)
            => Task.FromResult<AllowedUser?>(recipients.FirstOrDefault(user => user.TelegramUserId == telegramUserId));

        public Task<IReadOnlyList<AllowedUser>> ListActiveWithTelegramUserIdAsync(
            CancellationToken cancellationToken)
            => Task.FromResult(recipients);

        public Task<AllowedUser?> TryBindTelegramUserAsync(
            string normalizedUsername,
            long telegramUserId,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => Task.FromResult<AllowedUser?>(null);

        public async Task<AllowedUser> GetOrCreateAsync(
            string normalizedUsername,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            return await db.AllowedUsers.SingleAsync(
                user => user.Username == normalizedUsername,
                cancellationToken);
        }

        public Task<bool> RevokeTokensAsync(
            Guid userId,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => Task.FromResult(false);
    }

    private sealed class RecordingDigestMessenger : ITelegramMessenger
    {
        public List<(long ChatId, string Text)> Messages { get; } = [];

        public Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken)
        {
            Messages.Add((chatId, text));
            return Task.CompletedTask;
        }

        public Task SendDocumentAsync(
            long chatId,
            string fileName,
            byte[] content,
            string? caption,
            CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class RecordingReportQueue : IReportJobEnqueuer
    {
        public List<Guid> Enqueued { get; } = [];

        public bool TryEnqueue(Guid reportId)
        {
            Enqueued.Add(reportId);
            return true;
        }
    }
}
