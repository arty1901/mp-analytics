namespace MpAnalytics.Core.Ozon;

public interface IOzonCredentialsValidator
{
    Task<bool> ValidateCredentialsAsync(
        OzonCredentials credentials,
        CancellationToken cancellationToken);
}
