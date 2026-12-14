using Microsoft.Data.Sqlite;
using ShortGuard.Core.Admin;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Ipc;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Core.Tests;

internal sealed class FakeAccounts(params AccountInfo[] accounts) : ILocalAccounts
{
    public IReadOnlyList<AccountInfo> GetAccounts() => accounts;
}

public sealed class AdminServiceTests : IDisposable
{
    private const string Child = "S-1-5-21-0-0-0-1002";
    private const string Parent = "S-1-5-21-0-0-0-1001";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"shortguard-admin-{Guid.NewGuid():N}.db");
    private readonly ShortGuardDatabase _db;
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 11, 18, 0, 0, TimeSpan.Zero));
    private readonly PolicyEngine _engine;
    private readonly AdminService _admin;

    public AdminServiceTests()
    {
        _db = new ShortGuardDatabase(_dbPath);
        _db.Initialize();
        _engine = new PolicyEngine(_db, _clock);
        _admin = new AdminService(_db, _engine,
            new FakeAccounts(new AccountInfo(Parent, "mirfa", true), new AccountInfo(Child, "Test", false)), _clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    // ---------- Password ----------

    [Fact]
    public void First_launch_sets_password_then_login_works()
    {
        Assert.False(_admin.IsPasswordSet);
        Assert.Equal(LoginResult.NoPasswordSet, _admin.TryLogin("anything"));

        Assert.Null(_admin.SetInitialPassword("Parent#1", "Parent#1"));
        Assert.True(_admin.IsPasswordSet);
        Assert.Equal(LoginResult.Ok, _admin.TryLogin("Parent#1"));
        Assert.Equal(LoginResult.WrongPassword, _admin.TryLogin("parent#1"));
    }

    [Theory]
    [InlineData("abc", "abc")]          // too short
    [InlineData("Parent#1", "Parent#2")] // mismatch
    public void Bad_initial_password_is_refused(string pw, string confirm)
    {
        Assert.NotNull(_admin.SetInitialPassword(pw, confirm));
        Assert.False(_admin.IsPasswordSet);
    }

    [Fact]
    public void Initial_password_cannot_be_set_twice()
    {
        _admin.SetInitialPassword("Parent#1", "Parent#1");
        Assert.NotNull(_admin.SetInitialPassword("Hacker#1", "Hacker#1"));
        Assert.Equal(LoginResult.Ok, _admin.TryLogin("Parent#1"));
    }

    [Fact]
    public void Too_many_wrong_passwords_lock_out_for_a_while()
    {
        _admin.SetInitialPassword("Parent#1", "Parent#1");
        for (var i = 0; i < AdminService.FreeAttempts; i++)
            Assert.Equal(LoginResult.WrongPassword, _admin.TryLogin("guess" + i));

        // Even the right password is refused during the lockout.
        Assert.Equal(LoginResult.LockedOut, _admin.TryLogin("Parent#1"));
        Assert.True(_admin.LockoutRemaining > TimeSpan.Zero);

        _clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(LoginResult.Ok, _admin.TryLogin("Parent#1"));
    }

    [Fact]
    public void Change_password_needs_the_current_one()
    {
        _admin.SetInitialPassword("Parent#1", "Parent#1");
        Assert.NotNull(_admin.ChangePassword("wrong", "NewPass#2", "NewPass#2"));
        Assert.Null(_admin.ChangePassword("Parent#1", "NewPass#2", "NewPass#2"));
        Assert.Equal(LoginResult.WrongPassword, _admin.TryLogin("Parent#1"));
        Assert.Equal(LoginResult.Ok, _admin.TryLogin("NewPass#2"));
    }

    [Fact]
    public void Forgotten_password_can_be_reset_and_limits_are_kept()
    {
        _admin.SetInitialPassword("Parent#1", "Parent#1");
        _admin.SaveUser(Child, "Test", true, [PlatformLimit.Blocked(Platform.TikTok)]);
        for (var i = 0; i < AdminService.FreeAttempts; i++) _admin.TryLogin("guess" + i);

        _admin.ResetPassword();

        Assert.False(_admin.IsPasswordSet);
        Assert.Equal(TimeSpan.Zero, _admin.LockoutRemaining);
        Assert.Equal(LoginResult.NoPasswordSet, _admin.TryLogin("Parent#1"));
        Assert.Null(_admin.SetInitialPassword("Fresh#123", "Fresh#123"));
        Assert.Equal(LoginResult.Ok, _admin.TryLogin("Fresh#123"));
        Assert.True(_engine.GetStatus(Child, Platform.TikTok).IsBlocked);
    }

    // ---------- Users & limits ----------

    [Fact]
    public void Lists_windows_accounts_unmonitored_by_default()
    {
        var users = _admin.GetUsers();
        Assert.Equal(["mirfa", "Test"], users.Select(u => u.Name));
        Assert.All(users, u => Assert.False(u.Monitored));
        Assert.True(users[0].IsAdmin);
        Assert.Equal(4, users[1].Platforms.Count);
    }

    [Fact]
    public void Saved_limits_are_enforced()
    {
        _admin.SaveUser(Child, "Test", true,
        [
            PlatformLimit.Minutes(Platform.YouTubeShorts, 30),
            PlatformLimit.Blocked(Platform.TikTok),
            PlatformLimit.Unlimited(Platform.InstagramReels),
        ]);

        var test = _admin.GetUsers().Single(u => u.Sid == Child);
        Assert.True(test.Monitored);
        Assert.Equal(30, test.Platforms.Single(p => p.Platform == Platform.YouTubeShorts).Limit!.DailyMinutes);
        Assert.True(_engine.GetStatus(Child, Platform.TikTok).IsBlocked);
        Assert.Equal(AccessState.Unlimited, _engine.GetStatus(Child, Platform.InstagramReels).State);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(25)]
    [InlineData(1440)]
    public void Custom_limits_from_1_minute_to_a_whole_day_are_accepted(int minutes)
    {
        _admin.SaveUser(Child, "Test", true, [PlatformLimit.Minutes(Platform.YouTubeShorts, minutes)]);
        var status = _engine.GetStatus(Child, Platform.YouTubeShorts);
        Assert.Equal(TimeSpan.FromMinutes(minutes), status.Remaining);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1441)]
    public void Custom_limits_outside_the_range_are_refused(int minutes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _admin.SaveUser(Child, "Test", true, [PlatformLimit.Minutes(Platform.YouTubeShorts, minutes)]));
        Assert.Null(_admin.GetUsers().Single(u => u.Sid == Child).Platforms
            .Single(p => p.Platform == Platform.YouTubeShorts).Limit);
    }

    [Fact]
    public void Turning_monitoring_off_lifts_all_limits()
    {
        _admin.SaveUser(Child, "Test", true, [PlatformLimit.Blocked(Platform.TikTok)]);
        _admin.SaveUser(Child, "Test", false, []);
        Assert.Equal(AccessState.Unlimited, _engine.GetStatus(Child, Platform.TikTok).State);
    }

    [Fact]
    public void Extra_time_shows_in_overview_and_activity()
    {
        _admin.SaveUser(Child, "Test", true, [PlatformLimit.Minutes(Platform.YouTubeShorts, 10)]);
        _admin.GrantBonus(Child, 15);

        var test = _admin.GetUsers().Single(u => u.Sid == Child);
        Assert.Equal(TimeSpan.FromMinutes(15), test.BonusToday);
        Assert.Equal(TimeSpan.FromMinutes(25), test.Platforms.Single(p => p.Platform == Platform.YouTubeShorts).Status.Remaining);

        var e = Assert.Single(_admin.GetRecentEvents(10));
        Assert.Equal("Test", e.UserName);
        Assert.Equal(EventKind.BonusGranted, e.Kind);
    }

    [Fact]
    public void History_has_seven_days_with_today_last()
    {
        _admin.SaveUser(Child, "Test", true, [PlatformLimit.Minutes(Platform.YouTubeShorts, 60)]);
        _db.AddUsage(Child, _engine.Today.AddDays(-2), Platform.YouTubeShorts, TimeSpan.FromMinutes(12));
        _db.AddUsage(Child, _engine.Today, Platform.InstagramReels, TimeSpan.FromMinutes(3));

        var week = _admin.GetHistory(Child);
        Assert.Equal(7, week.Count);
        Assert.Equal(_engine.Today, week[^1].Day);
        Assert.Equal(TimeSpan.FromMinutes(12), week[^3].Watched[Platform.YouTubeShorts]);
        Assert.Equal(TimeSpan.FromMinutes(3), week[^1].Total);
        Assert.Equal(TimeSpan.Zero, week[0].Total);
    }

    // ---------- Settings ----------

    [Fact]
    public void Settings_have_sensible_defaults_and_limits()
    {
        Assert.Equal(90, _admin.HistoryDays);
        Assert.True(_admin.ShowTrayToChild);

        _admin.HistoryDays = 1; // too small: clamped
        Assert.Equal(7, _admin.HistoryDays);
        _admin.ShowTrayToChild = false;
        Assert.False(_admin.ShowTrayToChild);
    }

    [Fact]
    public void Hidden_tray_setting_reaches_the_monitor()
    {
        _admin.ShowTrayToChild = false;
        var summary = new MonitorRequestHandler(_db, _engine).Handle(Child, new MonitorRequest(Ops.Summary));
        Assert.False(summary.ShowTray);
    }
}
