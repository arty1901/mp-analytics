using MpAnalytics.Core.Wb;

namespace MpAnalytics.Core.Accounts;

public sealed class WbTokenService(
    IAccountRepository accounts,
    IWbTokenValidator tokenValidator,
    IAccountCredentialProtector protector,
    TimeProvider timeProvider)
{
    public Task<WbTokenUpdateResult> SetTokenAsync(
        string? token,
        CancellationToken cancellationToken)
        => SetTokenAsync(token, actorUserId: null, cancellationToken);

    public async Task<WbTokenUpdateResult> SetTokenAsync(
        string? token,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var trimmedToken = token?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedToken))
        {
            return new WbTokenUpdateResult(WbTokenUpdateStatus.EmptyToken, null, false);
        }

        var isValid = await tokenValidator.ValidateTokenAsync(trimmedToken, cancellationToken);
        if (!isValid)
        {
            return new WbTokenUpdateResult(WbTokenUpdateStatus.Rejected, null, false);
        }

        var now = timeProvider.GetUtcNow();
        var account = await accounts.GetOrCreateDefaultAsync(Marketplace.Wb, now, cancellationToken);
        var envelope = protector.Protect(
            account.WorkspaceId,
            account.Id,
            account.Marketplace,
            WbCredentialsCodec.Serialize(trimmedToken));
        account.SetCredentials(envelope, now, actorUserId);
        await accounts.SaveAsync(account, cancellationToken);

        return new WbTokenUpdateResult(
            WbTokenUpdateStatus.Updated,
            account.CredentialsUpdatedAt,
            account.IsActive);
    }

    public async Task<WbAccountStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var account = await accounts.FindDefaultAsync(Marketplace.Wb, cancellationToken);

        return new WbAccountStatus(
            account?.HasCredentials == true,
            account?.IsActive == true,
            account?.CredentialsUpdatedAt);
    }

    public async Task RemoveTokenAsync(CancellationToken cancellationToken)
    {
        var account = await accounts.FindDefaultAsync(Marketplace.Wb, cancellationToken);
        if (account is null)
        {
            return;
        }

        account.RemoveCredentials(timeProvider.GetUtcNow());
        await accounts.SaveAsync(account, cancellationToken);
    }
}
