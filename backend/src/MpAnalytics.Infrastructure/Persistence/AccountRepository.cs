using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Workspaces;
using Npgsql;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AccountRepository(
    AppDbContext dbContext,
    IWorkspaceContext workspaceContext) : IAccountRepository
{
    public Task<Account?> FindDefaultAsync(
        Marketplace marketplace,
        CancellationToken cancellationToken)
    {
        var workspaceId = RequireWorkspaceId();
        return dbContext.Accounts.FirstOrDefaultAsync(
            account => account.WorkspaceId == workspaceId
                && account.Marketplace == marketplace
                && account.Name == Account.DefaultName,
            cancellationToken);
    }

    public Task<Account?> FindByIdAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var workspaceId = RequireWorkspaceId();
        return dbContext.Accounts.FirstOrDefaultAsync(
            account => account.Id == accountId && account.WorkspaceId == workspaceId,
            cancellationToken);
    }

    public async Task<Account> GetOrCreateDefaultAsync(
        Marketplace marketplace,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var workspaceId = RequireWorkspaceId();
        var existing = await FindDefaultAsync(marketplace, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var created = Account.Create(
            marketplace,
            Account.DefaultName,
            now,
            workspaceId: workspaceId);
        dbContext.Accounts.Add(created);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            dbContext.Entry(created).State = EntityState.Detached;
            return await FindDefaultAsync(marketplace, cancellationToken)
                ?? throw new InvalidOperationException(
                    "Failed to create or load the default account.",
                    exception);
        }
    }

    public Task SaveAsync(Account account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var workspaceId = RequireWorkspaceId();
        if (account.WorkspaceId != workspaceId)
        {
            throw new InvalidOperationException(
                "Account does not belong to the current workspace.");
        }

        if (dbContext.Entry(account).State == EntityState.Detached)
        {
            dbContext.Accounts.Update(account);
        }

        return dbContext.SaveChangesAsync(cancellationToken);
    }

    private Guid RequireWorkspaceId()
    {
        if (!workspaceContext.IsScoped
            || workspaceContext.WorkspaceId is not { } workspaceId
            || workspaceId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "Workspace context is required to access marketplace accounts.");
        }

        return workspaceId;
    }
}
