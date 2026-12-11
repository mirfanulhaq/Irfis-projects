using ShortGuard.Core.Detection;
using ShortGuard.Core.Storage;

namespace ShortGuard.Core.Policy;

/// <summary>
/// Applies each user's rules: records viewing time, decides when to warn and when to block.
/// Used by the background service; the monitor in each user's session asks it what to do.
/// </summary>
public sealed class PolicyEngine
{
    /// <summary>
    /// The longest single report accepted. Protects against a huge jump in time after the PC
    /// wakes from sleep while a Short was on screen.
    /// </summary>
    public static readonly TimeSpan MaxReportLength = TimeSpan.FromSeconds(15);

    private readonly ShortGuardDatabase _db;
    private readonly TimeProvider _clock;
    private readonly object _lock = new();

    public PolicyEngine(ShortGuardDatabase db, TimeProvider? clock = null)
    {
        _db = db;
        _clock = clock ?? TimeProvider.System;
    }

    public DateOnly Today => LimitRules.UsageDay(_clock.GetLocalNow());

    /// <summary>Can this user watch this platform right now?</summary>
    public AccessStatus GetStatus(string sid, Platform platform)
    {
        if (platform == Platform.None || !IsMonitored(sid))
            return new AccessStatus(AccessState.Unlimited, null);

        lock (_lock)
            return Evaluate(sid, platform, Today);
    }

    /// <summary>
    /// Records that the user watched <paramref name="platform"/> for <paramref name="watched"/>
    /// and returns what the monitor should do next (continue, warn, or redirect).
    /// </summary>
    public UsageDecision RecordViewing(string sid, Platform platform, TimeSpan watched)
    {
        if (platform == Platform.None || !IsMonitored(sid))
            return new UsageDecision(new AccessStatus(AccessState.Unlimited, null), null);

        if (watched < TimeSpan.Zero) watched = TimeSpan.Zero;
        if (watched > MaxReportLength) watched = MaxReportLength;

        lock (_lock)
        {
            var now = _clock.GetLocalNow();
            var today = LimitRules.UsageDay(now);
            var before = Evaluate(sid, platform, today);

            // Already blocked: nothing more to count, the monitor just needs to redirect.
            if (before.IsBlocked)
                return new UsageDecision(before, null);

            _db.AddUsage(sid, today, platform, watched);
            var after = Evaluate(sid, platform, today);

            var warning = LimitRules.CrossedWarning(before.Remaining, after.Remaining);
            if (warning is int w)
                _db.LogEvent(new ActivityEvent(now, sid, platform, EventKind.Warning, $"{w} minute{(w == 1 ? "" : "s")} left"));

            if (after.IsBlocked)
                _db.LogEvent(new ActivityEvent(now, sid, platform, EventKind.LimitReached, null));

            return new UsageDecision(after, warning);
        }
    }

    /// <summary>Called by the monitor after it has sent the browser back to the home page.</summary>
    public void RecordRedirect(string sid, Platform platform, string browser)
    {
        _db.LogEvent(new ActivityEvent(_clock.GetLocalNow(), sid, platform, EventKind.Redirected, browser));
    }

    /// <summary>Gives the user extra minutes today on every platform that has a time limit.</summary>
    public void GrantBonus(string sid, int minutes)
    {
        if (minutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(minutes), "Bonus must be positive.");

        lock (_lock)
        {
            _db.AddBonus(sid, Today, minutes);
            _db.LogEvent(new ActivityEvent(_clock.GetLocalNow(), sid, Platform.None, EventKind.BonusGranted, $"+{minutes} min"));
        }
    }

    public bool IsMonitored(string sid) => _db.GetUser(sid)?.Monitored == true;

    private AccessStatus Evaluate(string sid, Platform platform, DateOnly day)
    {
        _db.GetLimits(sid).TryGetValue(platform, out var limit);
        return LimitRules.Evaluate(limit, _db.GetUsage(sid, day, platform), _db.GetBonus(sid, day));
    }
}
