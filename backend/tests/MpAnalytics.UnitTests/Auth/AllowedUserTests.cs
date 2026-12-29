using MpAnalytics.Core.Auth;

namespace MpAnalytics.UnitTests.Auth;

public sealed class AllowedUserTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("@alice")]
    [InlineData("Alice")]
    [InlineData("alice ")]
    public void Create_WithNonNormalizedUsername_Throws(string username)
    {
        Assert.Throws<ArgumentException>(() => AllowedUser.Create(username, null, Now));
    }

    [Fact]
    public void Create_UsesActiveByDefaultAndVersion7Identifier()
    {
        var user = AllowedUser.Create("alice", null, Now);

        Assert.True(user.IsActive);
        Assert.Equal(7, user.Id.Version);
        Assert.Equal(Now, user.CreatedAt);
        Assert.Equal(Now, user.UpdatedAt);
        Assert.Equal(1, user.TokenVersion);
    }

    [Fact]
    public void RevokeTokens_IncrementsVersionAndUpdatesTimestamp()
    {
        var user = AllowedUser.Create("alice", null, Now);
        var later = Now.AddMinutes(5);

        user.RevokeTokens(later);

        Assert.Equal(2, user.TokenVersion);
        Assert.Equal(later, user.UpdatedAt);
        Assert.Equal(Now, user.CreatedAt);
    }

    [Fact]
    public void BindTelegramUserId_WhenUnbound_BindsIdAndUpdatesTimestamp()
    {
        var user = AllowedUser.Create("alice", null, Now);
        var later = Now.AddMinutes(5);

        user.BindTelegramUserId(100, later);

        Assert.Equal(100, user.TelegramUserId);
        Assert.Equal(Now, user.CreatedAt);
        Assert.Equal(later, user.UpdatedAt);
    }

    [Fact]
    public void BindTelegramUserId_WhenAlreadyBound_Throws()
    {
        var user = AllowedUser.Create("alice", 100, Now);

        Assert.Throws<InvalidOperationException>(() => user.BindTelegramUserId(200, Now));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void BindTelegramUserId_WithNonPositiveId_Throws(long telegramUserId)
    {
        var user = AllowedUser.Create("alice", null, Now);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => user.BindTelegramUserId(telegramUserId, Now));
    }
}
