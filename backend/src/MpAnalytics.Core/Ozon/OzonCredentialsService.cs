using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Ozon;

public sealed class OzonCredentialsService(
    IAccountRepository accounts,
    IOzonCredentialsValidator validator,
    IAccountCredentialProtector protector,
    TimeProvider timeProvider)
{
    public Task<OzonCredentialsUpdateResult> SetCredentialsAsync(
        string? clientId,
        string? apiKey,
        string? performanceApiKey,
        CancellationToken cancellationToken)
        => SetCredentialsAsync(clientId, apiKey, performanceApiKey, actorUserId: null, cancellationToken);

    public async Task<OzonCredentialsUpdateResult> SetCredentialsAsync(
        string? clientId,
        string? apiKey,
        string? performanceApiKey,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var trimmedClientId = clientId?.Trim();
        var trimmedApiKey = apiKey?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedClientId) || string.IsNullOrWhiteSpace(trimmedApiKey))
        {
            return new OzonCredentialsUpdateResult(
                OzonCredentialsUpdateStatus.EmptyCredentials,
                null,
                false,
                false);
        }

        var trimmedPerformanceApiKey = string.IsNullOrWhiteSpace(performanceApiKey)
            ? null
            : performanceApiKey.Trim();
        var credentials = new OzonCredentials(trimmedClientId, trimmedApiKey, trimmedPerformanceApiKey);
        var isValid = await validator.ValidateCredentialsAsync(credentials, cancellationToken);
        if (!isValid)
        {
            return new OzonCredentialsUpdateResult(
                OzonCredentialsUpdateStatus.Rejected,
                null,
                false,
                false);
        }

        var now = timeProvider.GetUtcNow();
        var account = await accounts.GetOrCreateDefaultAsync(Marketplace.Ozon, now, cancellationToken);
        var envelope = protector.Protect(
            account.WorkspaceId,
            account.Id,
            account.Marketplace,
            OzonCredentialsCodec.Serialize(credentials));
        account.SetCredentials(envelope, now, actorUserId);
        await accounts.SaveAsync(account, cancellationToken);

        return new OzonCredentialsUpdateResult(
            OzonCredentialsUpdateStatus.Updated,
            account.CredentialsUpdatedAt,
            account.IsActive,
            credentials.PerformanceApiKey is not null);
    }

    public async Task<OzonAccountStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var account = await accounts.FindDefaultAsync(Marketplace.Ozon, cancellationToken);
        var hasPerformanceKey = false;
        if (account?.HasCredentials == true
            && AccountCredentialAccess.TryUnprotect(protector, account, out var credentialsJson))
        {
            hasPerformanceKey = OzonCredentialsCodec.TryParse(credentialsJson)?.PerformanceApiKey is not null;
        }

        return new OzonAccountStatus(
            account?.HasCredentials == true,
            account?.IsActive == true,
            hasPerformanceKey,
            account?.CredentialsUpdatedAt);
    }

    public async Task RemoveCredentialsAsync(CancellationToken cancellationToken)
    {
        var account = await accounts.FindDefaultAsync(Marketplace.Ozon, cancellationToken);
        if (account is null)
        {
            return;
        }

        account.RemoveCredentials(timeProvider.GetUtcNow());
        await accounts.SaveAsync(account, cancellationToken);
    }
}
