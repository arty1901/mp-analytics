namespace MpAnalytics.Core.Auth;

public enum AllowlistDenyReason
{
    NotAllowlisted,
    Disabled,
}

public sealed record AllowlistDecision
{
    private AllowlistDecision()
    {
    }

    public bool IsAllowed { get; init; }

    public AllowedUser? User { get; init; }

    public AllowlistDenyReason? DenyReason { get; init; }

    public static AllowlistDecision Allow(AllowedUser user)
        => new() { IsAllowed = true, User = user };

    public static AllowlistDecision Deny(AllowlistDenyReason reason)
        => new() { IsAllowed = false, DenyReason = reason };
}
