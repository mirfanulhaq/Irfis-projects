using System.Globalization;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Security;
using ShortGuard.Core.Storage;

namespace ShortGuard.Core.Admin;

public sealed record PlatformUsage(Platform Platform, PlatformLimit? Limit, TimeSpan UsedToday, AccessStatus Status);

public sealed record UserOverview(
    string Sid, string Name, bool IsAdmin, bool Monitored, TimeSpan BonusToday, IReadOnlyList<PlatformUsage> Platforms)
{
    public TimeSpan TotalToday => Platforms.Aggregate(TimeSpan.Zero, (sum, p) => sum + p.UsedToday);
}

public sealed record EventView(DateTimeOffset Time, string UserName, Platform Platform, EventKind Kind, string Description);

public sealed record DayUsage(DateOnly Day, IReadOnlyDictionary<Platform, TimeSpan> Watched)
{
    public TimeSpan Total => Watched.Values.Aggregate(TimeSpan.Zero, (a, b) => a + b);
}

public enum LoginResult { Ok, WrongPassword, LockedOut, NoPasswordSet }

/// <summary>
/// Everything the admin dashboard does, without any user interface, so it can be tested.
/// </summary>
public sealed class AdminService(ShortGuardDatabase db, PolicyEngine engine, ILocalAccounts accounts, TimeProvider? clock = null)
{
    public static readonly Platform[] Platforms = Enum.GetValues<Platform>().Where(p => p != Platform.None).ToArray();
    public const int FreeAttempts = 5;
    public static readonly TimeSpan MaxLockout = TimeSpan.FromMinutes(15);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private int _failedAttempts;
    private DateTimeOffset _lockedUntil = DateTimeOffset.MinValue;

    // ---------- Password ----------

    public bool IsPasswordSet => !string.IsNullOrEmpty(db.GetSetting(SettingKeys.AdminPassword));

    /// <summary>When locked out after too many wrong passwords, how long until the next try.</summary>
    public TimeSpan LockoutRemaining
    {
        get
        {
            var left = _lockedUntil - _clock.GetUtcNow();
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>First launch only. Returns an error message, or null on success.</summary>
    public string? SetInitialPassword(string password, string confirm)
    {
        if (IsPasswordSet) return "A password has already been set.";
        if (PasswordHasher.Validate(password) is { } error) return error;
        if (password != confirm) return "The two passwords do not match.";
        db.SetSetting(SettingKeys.AdminPassword, PasswordHasher.Hash(password));
        return null;
    }

    public LoginResult TryLogin(string password)
    {
        if (!IsPasswordSet) return LoginResult.NoPasswordSet;
        if (LockoutRemaining > TimeSpan.Zero) return LoginResult.LockedOut;

        if (PasswordHasher.Verify(password, db.GetSetting(SettingKeys.AdminPassword)))
        {
            _failedAttempts = 0;
            return LoginResult.Ok;
        }

        // After 5 wrong tries, wait 30 s, then 1 min, 2 min ... up to 15 min.
        if (++_failedAttempts >= FreeAttempts)
        {
            var seconds = 30 * Math.Pow(2, _failedAttempts - FreeAttempts);
            var wait = TimeSpan.FromSeconds(Math.Min(seconds, MaxLockout.TotalSeconds));
            _lockedUntil = _clock.GetUtcNow() + wait;
        }
        return LoginResult.WrongPassword;
    }

    /// <summary>Returns an error message, or null on success.</summary>
    public string? ChangePassword(string current, string newPassword, string confirm)
    {
        if (!PasswordHasher.Verify(current, db.GetSetting(SettingKeys.AdminPassword))) return "The current password is not correct.";
        if (PasswordHasher.Validate(newPassword) is { } error) return error;
        if (newPassword != confirm) return "The two new passwords do not match.";
        db.SetSetting(SettingKeys.AdminPassword, PasswordHasher.Hash(newPassword));
        return null;
    }

    /// <summary>
    /// "Forgot password": removes the ShortGuard password so a new one can be created.
    /// Limits and history are kept. Only reachable from the dashboard, which in a real
    /// installation always runs with Windows administrator rights, so a child cannot use it.
    /// </summary>
    public void ResetPassword()
    {
        db.SetSetting(SettingKeys.AdminPassword, "");
        _failedAttempts = 0;
        _lockedUntil = DateTimeOffset.MinValue;
    }

    // ---------- Users & limits ----------

    /// <summary>All Windows accounts on this PC with their rules and today's usage.</summary>
    public IReadOnlyList<UserOverview> GetUsers()
    {
        var today = engine.Today;
        var list = new List<UserOverview>();
        foreach (var account in accounts.GetAccounts())
        {
            db.EnsureUser(account.Sid, account.Name);
            var user = db.GetUser(account.Sid)!;
            var limits = db.GetLimits(account.Sid);
            var platforms = Platforms.Select(p => new PlatformUsage(
                p,
                limits.GetValueOrDefault(p),
                db.GetUsage(account.Sid, today, p),
                engine.GetStatus(account.Sid, p))).ToList();
            list.Add(new UserOverview(account.Sid, account.Name, account.IsAdmin, user.Monitored,
                db.GetBonus(account.Sid, today), platforms));
        }
        return list;
    }

    public void SaveUser(string sid, string name, bool monitored, IEnumerable<PlatformLimit> limits)
    {
        limits = limits.ToList();
        foreach (var l in limits)
            if (l is { Allowed: true, DailyMinutes: int m } && LimitRules.ValidateMinutes(m) is { } error)
                throw new ArgumentOutOfRangeException(nameof(limits), error);
        db.UpsertUser(new MonitoredUser(sid, name, monitored));
        foreach (var limit in limits)
            db.SetLimit(sid, limit);
    }

    public void GrantBonus(string sid, int minutes) => engine.GrantBonus(sid, minutes);

    // ---------- Activity & reports ----------

    public IReadOnlyList<EventView> GetRecentEvents(int count)
    {
        var names = db.GetUsers().ToDictionary(u => u.Sid, u => u.UserName);
        return db.GetRecentEvents(count)
            .Select(e => new EventView(e.Time, names.GetValueOrDefault(e.Sid, "Unknown user"), e.Platform, e.Kind, Describe(e)))
            .ToList();
    }

    /// <summary>The last <paramref name="days"/> days, oldest first, today last.</summary>
    public IReadOnlyList<DayUsage> GetHistory(string sid, int days = 7)
    {
        var today = engine.Today;
        var from = today.AddDays(-(days - 1));
        var rows = db.GetUsageRange(sid, from, today);
        return Enumerable.Range(0, days).Select(i =>
        {
            var day = from.AddDays(i);
            var watched = Platforms.ToDictionary(p => p, p => rows
                .Where(r => r.Day == day && r.Platform == p)
                .Aggregate(TimeSpan.Zero, (sum, r) => sum + r.Watched));
            return new DayUsage(day, watched);
        }).ToList();
    }

    // ---------- Settings ----------

    public int HistoryDays
    {
        get => int.TryParse(db.GetSetting(SettingKeys.HistoryDays), NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d > 0
            ? d
            : SettingKeys.DefaultHistoryDays;
        set => db.SetSetting(SettingKeys.HistoryDays,
            Math.Clamp(value, 7, 3650).ToString(CultureInfo.InvariantCulture));
    }

    public bool ShowTrayToChild
    {
        get => db.GetSetting(SettingKeys.ShowTrayToChild) != "0";
        set => db.SetSetting(SettingKeys.ShowTrayToChild, value ? "1" : "0");
    }

    private static string Describe(ActivityEvent e)
    {
        var platform = UrlClassifier.DisplayName(e.Platform);
        return e.Kind switch
        {
            EventKind.Warning => $"Warning shown: {e.Detail}",
            EventKind.LimitReached => "Daily limit reached",
            EventKind.Redirected => $"Sent back to the home page ({BrowserName(e.Detail)})",
            EventKind.BonusGranted => $"Extra time given ({e.Detail})",
            _ => e.Kind.ToString(),
        };
    }

    private static string BrowserName(string? process) =>
        process is not null && Browsers.BrowserUrlReader.SupportedBrowsers.TryGetValue(process, out var name) ? name : process ?? "browser";
}
