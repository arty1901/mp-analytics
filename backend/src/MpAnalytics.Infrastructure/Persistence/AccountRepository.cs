using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using Npgsql;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AccountRepository(AppDbContext dbContext) : IAccountRepository
{
    public Task<Account?> FindDefaultAsync(
        Marketplace marketplace,
        CancellationToken cancellationToken)
        => dbContext.Accounts.FirstOrDefaultAsync(
            account => account.Marketplace == marketplace
                && account.Name == Account.DefaultName,
            cancellationToken);

    public Task<Account?> FindByIdAsync(
        Guid accountId,
        CancellationToken cancellationToken)
        => dbContext.Accounts.FirstOrDefaultAsync(
            account => account.Id == accountId,
            cancellationToken);

    public async Task<Account> GetOrCreateDefaultAsync(
        Marketplace marketplace,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existing = await FindDefaultAsync(marketplace, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var created = Account.Create(marketplace, Account.DefaultName, now);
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
        if (dbContext.Entry(account).State == EntityState.Detached)
        {
            dbContext.Accounts.Update(account);
        }

        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
