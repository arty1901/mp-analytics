using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Api.Startup;

public enum StartupCommandKind
{
    Migrate,
    EnsureAllowlistUser,
    BindAllowlistUser,
}

public sealed class StartupCommand
{
    public StartupCommand(
        StartupCommandKind kind,
        string? allowlistUsername = null,
        long? telegramUserId = null)
    {
        Kind = kind;
        AllowlistUsername = allowlistUsername;
        TelegramUserId = telegramUserId;
    }

    public StartupCommandKind Kind { get; }

    public string? AllowlistUsername { get; }

    public long? TelegramUserId { get; }

    public const string MigrateArgument = "--migrate";
    public const string AllowUserArgument = "--allow-user";
    public const string BindUserArgument = "--bind-user";

    public static bool TryParse(
        string[] args,
        [NotNullWhen(true)] out StartupCommand? command)
    {
        ArgumentNullException.ThrowIfNull(args);

        var migrateIndex = Array.FindIndex(
            args,
            argument => string.Equals(argument, MigrateArgument, StringComparison.OrdinalIgnoreCase));
        var allowUserIndex = Array.FindIndex(
            args,
            argument => string.Equals(argument, AllowUserArgument, StringComparison.OrdinalIgnoreCase));
        var bindUserIndex = Array.FindIndex(
            args,
            argument => string.Equals(argument, BindUserArgument, StringComparison.OrdinalIgnoreCase));

        var selectedCommands = new[] { migrateIndex, allowUserIndex, bindUserIndex }
            .Count(index => index >= 0);
        if (selectedCommands > 1)
        {
            throw new ArgumentException(
                $"Use only one of {MigrateArgument}, {AllowUserArgument} <username> "
                + $"or {BindUserArgument} <username> <telegram_id>.");
        }

        if (bindUserIndex >= 0)
        {
            if (bindUserIndex + 2 >= args.Length)
            {
                throw new ArgumentException(
                    $"{BindUserArgument} requires a username and a Telegram user ID.");
            }

            var username = TelegramUsername.Normalize(args[bindUserIndex + 1]);
            if (username is null)
            {
                throw new ArgumentException(
                    $"{BindUserArgument} requires a valid username.");
            }

            if (!long.TryParse(
                    args[bindUserIndex + 2],
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var telegramUserId)
                || telegramUserId <= 0)
            {
                throw new ArgumentException(
                    $"{BindUserArgument} requires a positive Telegram user ID.");
            }

            command = new StartupCommand(
                StartupCommandKind.BindAllowlistUser,
                username,
                telegramUserId);
            return true;
        }

        if (allowUserIndex >= 0)
        {
            if (allowUserIndex + 1 >= args.Length)
            {
                throw new ArgumentException($"{AllowUserArgument} requires a username.");
            }

            var username = TelegramUsername.Normalize(args[allowUserIndex + 1]);
            if (username is null)
            {
                throw new ArgumentException($"{AllowUserArgument} requires a valid username.");
            }

            command = new StartupCommand(StartupCommandKind.EnsureAllowlistUser, username);
            return true;
        }

        if (migrateIndex >= 0)
        {
            command = new StartupCommand(StartupCommandKind.Migrate);
            return true;
        }

        command = null;
        return false;
    }

    public static async Task ExecuteAsync(
        IServiceProvider services,
        StartupCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(command);

        await using var scope = services.CreateAsyncScope();
        var logger = scope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(nameof(StartupCommand));

        switch (command.Kind)
        {
            case StartupCommandKind.Migrate:
                await MigrateAsync(scope.ServiceProvider, logger, cancellationToken);
                break;
            case StartupCommandKind.EnsureAllowlistUser:
                await EnsureAllowlistUserAsync(
                    scope.ServiceProvider,
                    command.AllowlistUsername,
                    logger,
                    cancellationToken);
                break;
            case StartupCommandKind.BindAllowlistUser:
                await BindAllowlistUserAsync(
                    scope.ServiceProvider,
                    command.AllowlistUsername,
                    command.TelegramUserId
                        ?? throw new InvalidOperationException("Telegram user ID is required."),
                    logger,
                    cancellationToken);
                break;
            default:
                throw new InvalidOperationException(
                    $"Unknown startup command '{command.Kind}'.");
        }
    }

    private static async Task MigrateAsync(
        IServiceProvider services,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var dbContext = services.GetRequiredService<AppDbContext>();
        var pending = (await dbContext.Database
            .GetPendingMigrationsAsync(cancellationToken))
            .Count();
        await dbContext.Database.MigrateAsync(cancellationToken);
        StartupCommandLog.MigrationsApplied(logger, pending);
    }

    private static async Task BindAllowlistUserAsync(
        IServiceProvider services,
        string? username,
        long telegramUserId,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("Allowlist username is required.");
        }

        var timeProvider = services.GetRequiredService<TimeProvider>();
        var repository = services.GetRequiredService<IAllowlistRepository>();
        var now = timeProvider.GetUtcNow();
        var user = await repository.GetOrCreateAsync(username, now, cancellationToken);
        if (!user.IsActive)
        {
            throw new InvalidOperationException(
                $"Allowlist user '{username}' is inactive and cannot be bound.");
        }

        if (user.TelegramUserId is null)
        {
            var bound = await repository.TryBindTelegramUserAsync(
                username,
                telegramUserId,
                now,
                cancellationToken);
            if (bound is null)
            {
                throw new InvalidOperationException(
                    $"Allowlist user '{username}' cannot be bound to Telegram user ID {telegramUserId}.");
            }

            user = bound;
        }
        else if (user.TelegramUserId != telegramUserId)
        {
            throw new InvalidOperationException(
                $"Allowlist user '{username}' is already bound to another Telegram user ID.");
        }

        var auditRepository = services.GetRequiredService<IAuditLogRepository>();
        await auditRepository.AddAsync(
            AuditLogEntry.Create(
                actorUserId: null,
                AuditActions.AllowlistUserBound,
                timeProvider.GetUtcNow(),
                entityType: "allowed_user",
                entityId: user.Id.ToString(),
                details: $"telegram_user_id={telegramUserId}",
                correlationId: "cli"),
            cancellationToken);
        StartupCommandLog.AllowlistUserBound(logger, user.Id);
    }

    private static async Task EnsureAllowlistUserAsync(
        IServiceProvider services,
        string? username,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("Allowlist username is required.");
        }

        var timeProvider = services.GetRequiredService<TimeProvider>();
        var repository = services.GetRequiredService<IAllowlistRepository>();
        var user = await repository.GetOrCreateAsync(
            username,
            timeProvider.GetUtcNow(),
            cancellationToken);
        var auditRepository = services.GetRequiredService<IAuditLogRepository>();
        await auditRepository.AddAsync(
            AuditLogEntry.Create(
                actorUserId: null,
                AuditActions.AllowlistUserEnsured,
                timeProvider.GetUtcNow(),
                entityType: "allowed_user",
                entityId: user.Id.ToString(),
                correlationId: "cli"),
            cancellationToken);
        StartupCommandLog.AllowlistUserEnsured(logger, user.Id);
    }
}

internal static partial class StartupCommandLog
{
    [LoggerMessage(EventId = 3010, Level = LogLevel.Information,
        Message = "Database migrations applied: pending={PendingCount}")]
    public static partial void MigrationsApplied(ILogger logger, int pendingCount);

    [LoggerMessage(EventId = 3011, Level = LogLevel.Information,
        Message = "Allowlist user ensured: allowedUserId={AllowedUserId}")]
    public static partial void AllowlistUserEnsured(ILogger logger, Guid allowedUserId);

    [LoggerMessage(EventId = 3012, Level = LogLevel.Information,
        Message = "Allowlist user bound to Telegram ID: allowedUserId={AllowedUserId}")]
    public static partial void AllowlistUserBound(ILogger logger, Guid allowedUserId);
}
