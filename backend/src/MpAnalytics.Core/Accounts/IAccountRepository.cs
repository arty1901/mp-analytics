namespace MpAnalytics.Core.Accounts;

public interface IAccountRepository
{
    Task<Account?> FindDefaultAsync(Marketplace marketplace, CancellationToken cancellationToken);

    Task<Account?> FindByIdAsync(Guid accountId, CancellationToken cancellationToken);

    Task<Account> GetOrCreateDefaultAsync(
        Marketplace marketplace,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task SaveAsync(Account account, CancellationToken cancellationToken);
}
