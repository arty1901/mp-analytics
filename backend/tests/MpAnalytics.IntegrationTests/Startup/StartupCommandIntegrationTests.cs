using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MpAnalytics.Api.Startup;
using MpAnalytics.Core.Audit;
using MpAnalytics.Infrastructure.Persistence;
using Npgsql;

namespace MpAnalytics.IntegrationTests.Startup;

[Collection(ApiTestGroup.Name)]
public sealed class StartupCommandIntegrationTests(ApiFactory factory)
{
    [Fact]
    public async Task Migrate_AppliesAllMigrationsToFreshDatabase()
    {
        var databaseName = $"mp_cli_{Guid.NewGuid():N}";
        await using (var adminConnection = new NpgsqlConnection(factory.ConnectionString))
        {
            await adminConnection.OpenAsync();
            await using var create = new NpgsqlCommand(
                $"CREATE DATABASE \"{databaseName}\"",
                adminConnection);
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var connectionString = new NpgsqlConnectionStringBuilder(factory.ConnectionString)
            {
                Database = databaseName,
            }.ConnectionString;
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
            await using (var provider = services.BuildServiceProvider())
            {
                await StartupCommand.ExecuteAsync(
                    provider,
                    new StartupCommand(StartupCommandKind.Migrate),
                    CancellationToken.None);

                await using var scope = provider.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
                Assert.Equal(0, await db.AuditLogEntries.CountAsync());
                Assert.True(await db.Database.CanConnectAsync());
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var adminConnection = new NpgsqlConnection(factory.ConnectionString);
            await adminConnection.OpenAsync();
            await using var drop = new NpgsqlCommand(
                $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)",
                adminConnection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task EnsureAllowlistUser_CreatesUserOnceAndAudits()
    {
        var username = $"cli_{Guid.NewGuid():N}";
        var command = StartupCommand.TryParse(["--allow-user", username], out var parsed)
            ? parsed
            : throw new InvalidOperationException("Expected --allow-user command.");

        await StartupCommand.ExecuteAsync(factory.Services, command, CancellationToken.None);
        await StartupCommand.ExecuteAsync(factory.Services, command, CancellationToken.None);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = await db.AllowedUsers
            .AsNoTracking()
            .Where(user => user.Username == username)
            .ToListAsync();
        var user = Assert.Single(users);
        Assert.True(user.IsActive);
        Assert.Null(user.TelegramUserId);
        var auditEntries = await db.AuditLogEntries
            .AsNoTracking()
            .Where(entry => entry.Action == AuditActions.AllowlistUserEnsured
                && entry.EntityId == user.Id.ToString())
            .ToListAsync();
        Assert.NotEmpty(auditEntries);
        Assert.All(auditEntries, entry =>
        {
            Assert.Null(entry.ActorUserId);
            Assert.Equal("allowed_user", entry.EntityType);
            Assert.Equal("cli", entry.CorrelationId);
        });
    }
    [Fact]
    public async Task BindAllowlistUser_CreatesBindsIdempotentlyAndRejectsOtherId()
    {
        var username = $"bind_{Guid.NewGuid():N}"[..24];
        var telegramUserId = 8_800_000_000L + Random.Shared.Next(1, 1_000_000);
        Assert.True(StartupCommand.TryParse(
            ["--bind-user", username, telegramUserId.ToString(
                System.Globalization.CultureInfo.InvariantCulture)],
            out var command));

        await StartupCommand.ExecuteAsync(factory.Services, command!, CancellationToken.None);
        await StartupCommand.ExecuteAsync(factory.Services, command!, CancellationToken.None);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.AllowedUsers
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Username == username);
        Assert.True(user.IsActive);
        Assert.Equal(telegramUserId, user.TelegramUserId);
        var auditEntries = await db.AuditLogEntries
            .AsNoTracking()
            .Where(entry => entry.Action == AuditActions.AllowlistUserBound
                && entry.EntityId == user.Id.ToString())
            .ToListAsync();
        Assert.Equal(2, auditEntries.Count);
        Assert.All(auditEntries, entry =>
        {
            Assert.Equal("allowed_user", entry.EntityType);
            Assert.Equal("cli", entry.CorrelationId);
            Assert.Contains(telegramUserId.ToString(System.Globalization.CultureInfo.InvariantCulture), entry.Details);
        });

        var otherTelegramUserId = telegramUserId + 1;
        Assert.True(StartupCommand.TryParse(
            ["--bind-user", username, otherTelegramUserId.ToString(
                System.Globalization.CultureInfo.InvariantCulture)],
            out var conflicting));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            StartupCommand.ExecuteAsync(factory.Services, conflicting!, CancellationToken.None));
    }

}
