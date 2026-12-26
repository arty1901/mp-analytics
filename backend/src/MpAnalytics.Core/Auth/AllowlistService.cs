namespace MpAnalytics.Core.Auth;

public sealed class AllowlistService(IAllowlistRepository repository, TimeProvider timeProvider)
{
    public async Task<AllowlistDecision> AuthorizeAsync(
        TelegramUser user,
        CancellationToken cancellationToken)
    {
        var boundUser = await repository.FindByTelegramUserIdAsync(user.Id, cancellationToken);
        if (boundUser is not null)
        {
            return boundUser.IsActive
                ? AllowlistDecision.Allow(boundUser)
                : AllowlistDecision.Deny(AllowlistDenyReason.Disabled);
        }

        var username = TelegramUsername.Normalize(user.Username);
        if (username is null)
        {
            return AllowlistDecision.Deny(AllowlistDenyReason.NotAllowlisted);
        }

        var newlyBoundUser = await repository.TryBindTelegramUserAsync(
            username,
            user.Id,
            timeProvider.GetUtcNow(),
            cancellationToken);

        return newlyBoundUser is not null
            ? AllowlistDecision.Allow(newlyBoundUser)
            : AllowlistDecision.Deny(AllowlistDenyReason.NotAllowlisted);
    }
}
