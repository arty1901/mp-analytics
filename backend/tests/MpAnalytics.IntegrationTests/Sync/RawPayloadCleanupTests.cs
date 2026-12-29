using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Raw;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.IntegrationTests.Sync;

[Collection(ApiTestGroup.Name)]
public sealed class RawPayloadCleanupTests(ApiFactory factory)
{
    [Fact]
    public async Task DeleteExpiredAsync_RemovesOnlyExpiredPayloads()
    {
        var now = DateTimeOffset.UtcNow;
        Guid expiredId;
        Guid activeId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var workspaceId = await TestWorkspaces.GetDevWorkspaceIdAsync(factory);
            var account = await db.Accounts.SingleAsync(candidate =>
                candidate.WorkspaceId == workspaceId
                && candidate.Marketplace == Marketplace.Wb
                && candidate.Name == Account.DefaultName);
            var expired = RawPayload.Create(
                account.Id,
                syncRunId: null,
                "test.cleanup",
                "expired",
                """{"expired":true}""",
                now.AddDays(-100),
                now.AddDays(-10));
            var active = RawPayload.Create(
                account.Id,
                syncRunId: null,
                "test.cleanup",
                "active",
                """{"expired":false}""",
                now,
                now.AddDays(90));
            db.RawPayloads.AddRange(expired, active);
            await db.SaveChangesAsync();
            expiredId = expired.Id;
            activeId = active.Id;
        }

        try
        {
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRawPayloadRepository>();
                var deleted = await repository.DeleteExpiredAsync(now, CancellationToken.None);
                Assert.True(deleted >= 1);
            }

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.False(await db.RawPayloads.AnyAsync(payload => payload.Id == expiredId));
                Assert.True(await db.RawPayloads.AnyAsync(payload => payload.Id == activeId));
            }
        }
        finally
        {
            await using var cleanupScope = factory.Services.CreateAsyncScope();
            var db = cleanupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.RawPayloads
                .Where(payload => payload.Id == activeId)
                .ExecuteDeleteAsync();
        }
    }
}
