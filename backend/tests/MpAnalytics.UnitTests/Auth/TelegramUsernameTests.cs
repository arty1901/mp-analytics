using MpAnalytics.Core.Auth;

namespace MpAnalytics.UnitTests.Auth;

public sealed class TelegramUsernameTests
{
    [Theory]
    [InlineData("@Alice", "alice")]
    [InlineData("  @Bob ", "bob")]
    [InlineData("JOHN", "john")]
    [InlineData("john_doe", "john_doe")]
    [InlineData("@", null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Normalize_TrimsStripsLeadingAtAndLowercases(string? username, string? expected)
    {
        Assert.Equal(expected, TelegramUsername.Normalize(username));
    }
}
