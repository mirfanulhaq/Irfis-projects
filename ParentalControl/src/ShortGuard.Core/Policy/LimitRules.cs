namespace ShortGuard.Core.Policy;

/// <summary>
/// The core limit rules. Pure functions (no database, no clock) so they can be tested exhaustively.
/// </summary>
public static class LimitRules
{
    /// <summary>Warnings are shown when the remaining time drops past these points.</summary>
    public static readonly int[] WarningMinutes = [5, 1];

    /// <summary>The largest daily limit a parent can type in (a whole day).</summary>
    public const int MaxDailyMinutes = 24 * 60;

    /// <summary>Checks a typed-in daily limit. Returns an error message, or null if it is fine.</summary>
    public static string? ValidateMinutes(int minutes) =>
        minutes is < 1 or > MaxDailyMinutes ? $"Enter a number of minutes between 1 and {MaxDailyMinutes}." : null;

    /// <summary>The calendar day that usage is counted against. Resets at 12:00 AM local time.</summary>
    public static DateOnly UsageDay(DateTimeOffset localNow) => DateOnly.FromDateTime(localNow.DateTime);

    /// <summary>Works out whether the user may keep watching.</summary>
    /// <param name="limit">The rule; null means no rule set (unlimited).</param>
    /// <param name="usedToday">Time already watched today on this platform.</param>
    /// <param name="bonusToday">Extra time the parent granted for today.</param>
    public static AccessStatus Evaluate(PlatformLimit? limit, TimeSpan usedToday, TimeSpan bonusToday)
    {
        if (limit is null || (limit.Allowed && limit.DailyMinutes is null))
            return new AccessStatus(AccessState.Unlimited, null);

        if (!limit.Allowed)
            return new AccessStatus(AccessState.Blocked, TimeSpan.Zero);

        var allowance = TimeSpan.FromMinutes(limit.DailyMinutes!.Value) + bonusToday;
        var remaining = allowance - usedToday;
        return remaining > TimeSpan.Zero
            ? new AccessStatus(AccessState.Allowed, remaining)
            : new AccessStatus(AccessState.Blocked, TimeSpan.Zero);
    }

    /// <summary>
    /// Returns the warning to show if the remaining time just crossed a warning point
    /// (e.g. went from 5:10 to 4:59), otherwise null. Each warning fires once.
    /// </summary>
    public static int? CrossedWarning(TimeSpan? remainingBefore, TimeSpan? remainingAfter)
    {
        if (remainingBefore is null || remainingAfter is null || remainingAfter <= TimeSpan.Zero)
            return null;

        // Check the smallest threshold first, so that a big jump (e.g. 6:00 -> 0:30)
        // shows the most urgent warning.
        foreach (var minutes in WarningMinutes.OrderBy(m => m))
        {
            var point = TimeSpan.FromMinutes(minutes);
            if (remainingBefore > point && remainingAfter <= point)
                return minutes;
        }
        return null;
    }
}
