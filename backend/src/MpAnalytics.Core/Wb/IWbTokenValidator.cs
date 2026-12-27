namespace MpAnalytics.Core.Wb;

public interface IWbTokenValidator
{
    Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken);
}
