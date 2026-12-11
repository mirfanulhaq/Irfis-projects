using Microsoft.Data.Sqlite;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Core.Tests;

/// <summary>A clock the tests can move forward by hand.</summary>
internal sealed class FakeClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>End-to-end tests of the rules with a real (temporary) database file.</summary>
public sealed class PolicyEngineTests : IDisposable
{
    private const string Child = "S-1-5-21-0-0-0-1001";
    private const string Parent = "S-1-5-21-0-0-0-1000";
    private static readonly Platform Yt = Platform.YouTubeShorts;

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"shortguard-test-{Guid.NewGuid():N}.db");
    private readonly ShortGuardDatabase _db;
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 11, 18, 0, 0, TimeSpan.Zero));
    private readonly PolicyEngine _engine;

    public PolicyEngineTests()
    {
        _db = new ShortGuardDatabase(_dbPath);
        _db.Initialize();
        _db.UpsertUser(new MonitoredUser(Child, "ahmed", Monitored: true));
        _db.UpsertUser(new MonitoredUser(Parent, "mirfa", Monitored: false));
        _db.SetLimit(Child, PlatformLimit.Minutes(Yt, 30));
        _db.SetLimit(Child, PlatformLimit.Blocked(Platform.TikTok));
        _engine = new PolicyEngine(_db, _clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    /// <summary>Simulates watching for some minutes, reporting every 5 seconds like the monitor.</summary>
    private List<UsageDecision> Watch(Platform p, double minutes, string sid = Child)
    {
        var decisions = new List<UsageDecision>();
        var step = TimeSpan.FromSeconds(5);
        for (var t = TimeSpan.Zero; t < TimeSpan.FromMinutes(minutes); t += step)
        {
            _clock.Advance(step);
            decisions.Add(_engine.RecordViewing(sid, p, step));
        }
        return decisions;
    }

    [Fact]
    public void Child_is_blocked_after_30_minutes()
    {
        var d = Watch(Yt, 29.9);
        Assert.False(d[^1].Status.IsBlocked);

        d = Watch(Yt, 0.2);
        Assert.True(d[^1].Status.IsBlocked);
        Assert.True(_engine.GetStatus(Child, Yt).IsBlocked);
    }

    [Fact]
    public void Warnings_at_5_and_1_minutes_are_given_once_each()
    {
        var warnings = Watch(Yt, 30).Where(x => x.WarningMinutesLeft is not null)
                                    .Select(x => x.WarningMinutesLeft!.Value).ToList();
        Assert.Equal([5, 1], warnings);
    }

    [Fact]
    public void Platform_not_allowed_is_blocked_immediately()
    {
        Assert.True(_engine.GetStatus(Child, Platform.TikTok).IsBlocked);
    }

    [Fact]
    public void Other_platforms_are_tracked_separately()
    {
        Watch(Yt, 31);
        // No rule for Instagram: unlimited even though YouTube is used up.
        Assert.Equal(AccessState.Unlimited, _engine.GetStatus(Child, Platform.InstagramReels).State);
    }

    [Fact]
    public void Unmonitored_parent_is_never_limited_or_recorded()
    {
        _db.SetLimit(Parent, PlatformLimit.Minutes(Yt, 1));
        Watch(Yt, 5, Parent);
        Assert.Equal(AccessState.Unlimited, _engine.GetStatus(Parent, Yt).State);
        Assert.Equal(TimeSpan.Zero, _db.GetUsage(Parent, _engine.Today, Yt));
    }

    [Fact]
    public void Unknown_account_is_not_limited()
    {
        Assert.Equal(AccessState.Unlimited, _engine.GetStatus("S-1-5-21-unknown", Yt).State);
    }

    [Fact]
    public void Limit_resets_at_midnight()
    {
        _clock.Now = new DateTimeOffset(2026, 12, 11, 23, 20, 0, TimeSpan.Zero);
        Watch(Yt, 31);
        Assert.True(_engine.GetStatus(Child, Yt).IsBlocked);

        _clock.Now = new DateTimeOffset(2026, 12, 12, 0, 0, 1, TimeSpan.Zero);
        var s = _engine.GetStatus(Child, Yt);
        Assert.Equal(AccessState.Allowed, s.State);
        Assert.Equal(TimeSpan.FromMinutes(30), s.Remaining);
    }

    [Fact]
    public void Bonus_unblocks_for_today_only()
    {
        Watch(Yt, 31);
        _engine.GrantBonus(Child, 15);
        Assert.Equal(AccessState.Allowed, _engine.GetStatus(Child, Yt).State);

        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(TimeSpan.FromMinutes(30), _engine.GetStatus(Child, Yt).Remaining);
    }

    [Fact]
    public void Huge_report_after_sleep_is_capped()
    {
        _engine.RecordViewing(Child, Yt, TimeSpan.FromHours(3));
        Assert.Equal(PolicyEngine.MaxReportLength, _db.GetUsage(Child, _engine.Today, Yt));
    }

    [Fact]
    public void Time_is_not_counted_once_blocked()
    {
        Watch(Yt, 35);
        Assert.Equal(TimeSpan.FromMinutes(30), _db.GetUsage(Child, _engine.Today, Yt));
    }

    [Fact]
    public void Events_are_logged()
    {
        Watch(Yt, 31);
        _engine.RecordRedirect(Child, Yt, "msedge");

        var kinds = _db.GetRecentEvents(10, Child).Select(e => e.Kind).ToList();
        Assert.Equal([EventKind.Redirected, EventKind.LimitReached, EventKind.Warning, EventKind.Warning], kinds);
    }

    [Fact]
    public void Data_survives_reopening_the_database()
    {
        Watch(Yt, 10);
        var reopened = new PolicyEngine(new ShortGuardDatabase(_dbPath), _clock);
        Assert.Equal(TimeSpan.FromMinutes(20), reopened.GetStatus(Child, Yt).Remaining);
    }

    [Fact]
    public void Old_history_is_deleted()
    {
        Watch(Yt, 5);
        _db.DeleteHistoryBefore(_engine.Today.AddDays(1));
        Assert.Equal(TimeSpan.Zero, _db.GetUsage(Child, _engine.Today, Yt));
        Assert.Empty(_db.GetRecentEvents(10));
    }

    [Fact]
    public void Settings_round_trip()
    {
        _db.SetSetting("admin_password", "x");
        _db.SetSetting("admin_password", "y");
        Assert.Equal("y", _db.GetSetting("admin_password"));
        Assert.Null(_db.GetSetting("missing"));
    }
}
