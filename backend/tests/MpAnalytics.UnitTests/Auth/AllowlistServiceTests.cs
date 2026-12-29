using MpAnalytics.Core.Auth;

namespace MpAnalytics.UnitTests.Auth;

public sealed class AllowlistServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);

    [Fact]
    public async Task AuthorizeAsync_UserBoundByIdAndActive_Allows()
    {
        var allowed = AllowedUser.Create("alice", 100, Now);
        var repository = new FakeAllowlistRepository { ByTelegramUserId = allowed };
        var service = CreateService(repository);

        var decision = await service.AuthorizeAsync(
            new TelegramUser(100, "alice", null, null),
            CancellationToken.None);

        Assert.True(decision.IsAllowed);
        Assert.Same(allowed, decision.User);
        Assert.Equal(0, repository.TryBindCalls);
    }

    [Fact]
    public async Task AuthorizeAsync_UserBoundByIdButInactive_DeniesAsDisabled()
    {
        var allowed = AllowedUser.Create("alice", 100, Now, isActive: false);
        var repository = new FakeAllowlistRepository { ByTelegramUserId = allowed };
        var service = CreateService(repository);

        var decision = await service.AuthorizeAsync(
            new TelegramUser(100, "alice", null, null),
            CancellationToken.None);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AllowlistDenyReason.Disabled, decision.DenyReason);
        Assert.Null(decision.User);
        Assert.Equal(0, repository.TryBindCalls);
    }

    [Fact]
    public async Task AuthorizeAsync_UnboundAllowlistedUsername_BindsWithNormalizedUsernameAndClock()
    {
        var bound = AllowedUser.Create("alice", 100, Now);
        var repository = new FakeAllowlistRepository
        {
            BindableUsername = "alice",
            BoundUser = bound,
        };
        var service = CreateService(repository);

        var decision = await service.AuthorizeAsync(
            new TelegramUser(100, "@Alice", null, null),
            CancellationToken.None);

        Assert.True(decision.IsAllowed);
        Assert.Same(bound, decision.User);
        Assert.Equal(1, repository.TryBindCalls);
        Assert.Equal("alice", repository.LastTryBindUsername);
        Assert.Equal(100, repository.LastTryBindTelegramUserId);
        Assert.Equal(Now, repository.LastTryBindNow);
    }

    [Fact]
    public async Task AuthorizeAsync_UnboundUsernameNotInAllowlist_Denies()
    {
        var repository = new FakeAllowlistRepository();
        var service = CreateService(repository);

        var decision = await service.AuthorizeAsync(
            new TelegramUser(100, "unknown", null, null),
            CancellationToken.None);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AllowlistDenyReason.NotAllowlisted, decision.DenyReason);
        Assert.Equal(1, repository.TryBindCalls);
    }

    [Fact]
    public async Task AuthorizeAsync_UnboundUserWithoutUsername_DeniesWithoutBinding()
    {
        var repository = new FakeAllowlistRepository();
        var service = CreateService(repository);

        var decision = await service.AuthorizeAsync(
            new TelegramUser(100, null, null, null),
            CancellationToken.None);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AllowlistDenyReason.NotAllowlisted, decision.DenyReason);
        Assert.Equal(0, repository.TryBindCalls);
    }

    [Fact]
    public async Task AuthorizeAsync_BoundUserWithDifferentUsername_AllowsByTelegramId()
    {
        var allowed = AllowedUser.Create("old_name", 100, Now);
        var repository = new FakeAllowlistRepository { ByTelegramUserId = allowed };
        var service = CreateService(repository);

        var decision = await service.AuthorizeAsync(
            new TelegramUser(100, "new_name", null, null),
            CancellationToken.None);

        Assert.True(decision.IsAllowed);
        Assert.Same(allowed, decision.User);
        Assert.Equal(0, repository.TryBindCalls);
    }

    private static AllowlistService CreateService(FakeAllowlistRepository repository)
        => new(repository, new FixedTimeProvider(Now));

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeAllowlistRepository : IAllowlistRepository
    {
        public AllowedUser? ByTelegramUserId { get; init; }

        public string? BindableUsername { get; init; }

        public AllowedUser? BoundUser { get; init; }

        public int TryBindCalls { get; private set; }

        public string? LastTryBindUsername { get; private set; }

        public long? LastTryBindTelegramUserId { get; private set; }

        public DateTimeOffset? LastTryBindNow { get; private set; }

        public Task<IReadOnlyList<AllowedUser>> ListActiveTelegramRecipientsAsync(
            Guid workspaceId,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AllowedUser>>([]);

        public Task<AllowedUser?> FindByIdAsync(
            Guid id,
            CancellationToken cancellationToken)
            => Task.FromResult<AllowedUser?>(
                ByTelegramUserId?.Id == id ? ByTelegramUserId : null);

        public Task<AllowedUser?> FindByTelegramUserIdAsync(
            long telegramUserId,
            CancellationToken cancellationToken)
            => Task.FromResult(ByTelegramUserId);

        public Task<IReadOnlyList<AllowedUser>> ListActiveWithTelegramUserIdAsync(
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AllowedUser>>([]);

        public Task<AllowedUser?> TryBindTelegramUserAsync(
            string normalizedUsername,
            long telegramUserId,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            TryBindCalls++;
            LastTryBindUsername = normalizedUsername;
            LastTryBindTelegramUserId = telegramUserId;
            LastTryBindNow = now;

            return Task.FromResult(normalizedUsername == BindableUsername ? BoundUser : null);
        }

        public Task<AllowedUser> GetOrCreateAsync(
            string normalizedUsername,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> RevokeTokensAsync(
            Guid userId,
            DateTimeOffset now,
            CancellationToken cancellationToken)
            => Task.FromResult(false);
    }
}
