using ShortGuard.Core.Detection;

namespace ShortGuard.Core.Policy;

/// <summary>The rule for one platform for one user.</summary>
/// <param name="Allowed">False = platform completely blocked.</param>
/// <param name="DailyMinutes">Daily allowance in minutes; null = unlimited.</param>
public sealed record PlatformLimit(Platform Platform, bool Allowed, int? DailyMinutes)
{
    public static PlatformLimit Unlimited(Platform p) => new(p, true, null);
    public static PlatformLimit Blocked(Platform p) => new(p, false, null);
    public static PlatformLimit Minutes(Platform p, int minutes) => new(p, true, minutes);
}

/// <summary>A Windows account known to ShortGuard and its rules.</summary>
/// <param name="Sid">Windows security identifier: stays the same even if the account is renamed.</param>
public sealed record MonitoredUser(string Sid, string UserName, bool Monitored);

/// <summary>Where a user stands for one platform today.</summary>
public enum AccessState
{
    /// <summary>Not monitored, or no limit set.</summary>
    Unlimited,
    /// <summary>Time is left.</summary>
    Allowed,
    /// <summary>Limit reached, or platform not allowed.</summary>
    Blocked,
}

public sealed record AccessStatus(AccessState State, TimeSpan? Remaining)
{
    public bool IsBlocked => State == AccessState.Blocked;
}

/// <summary>What the monitor should do after reporting viewing time.</summary>
/// <param name="WarningMinutesLeft">Set when a warning should be shown now (e.g. 5 or 1).</param>
public sealed record UsageDecision(AccessStatus Status, int? WarningMinutesLeft);
