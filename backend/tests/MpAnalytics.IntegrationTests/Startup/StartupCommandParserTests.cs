using MpAnalytics.Api.Startup;

namespace MpAnalytics.IntegrationTests.Startup;

public sealed class StartupCommandParserTests
{
    [Fact]
    public void TryParse_Migrate_ReturnsMigrateCommand()
    {
        var parsed = StartupCommand.TryParse(["--migrate"], out var command);

        Assert.True(parsed);
        Assert.NotNull(command);
        Assert.Equal(StartupCommandKind.Migrate, command.Kind);
        Assert.Null(command.AllowlistUsername);
    }

    [Fact]
    public void TryParse_AllowUser_NormalizesUsername()
    {
        var parsed = StartupCommand.TryParse(
            ["--allow-user", "@Artysh"],
            out var command);

        Assert.True(parsed);
        Assert.NotNull(command);
        Assert.Equal(StartupCommandKind.EnsureAllowlistUser, command.Kind);
        Assert.Equal("artysh", command.AllowlistUsername);
    }

    [Fact]
    public void TryParse_NoCommand_ReturnsFalse()
    {
        var parsed = StartupCommand.TryParse(["--urls", "http://0.0.0.0:8080"], out var command);

        Assert.False(parsed);
        Assert.Null(command);
    }

    [Fact]
    public void TryParse_AllowUserWithoutValue_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            StartupCommand.TryParse(["--allow-user"], out _));
    }

    [Fact]
    public void TryParse_InvalidUsername_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            StartupCommand.TryParse(["--allow-user", "@"], out _));
    }

    [Fact]
    public void TryParse_BothCommands_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            StartupCommand.TryParse(["--migrate", "--allow-user", "artysh"], out _));
    }
}
