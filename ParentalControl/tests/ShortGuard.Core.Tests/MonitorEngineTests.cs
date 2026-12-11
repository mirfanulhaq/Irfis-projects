using Microsoft.Data.Sqlite;
using ShortGuard.Core.Browsers;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Ipc;
using ShortGuard.Core.Monitoring;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Core.Tests;

internal sealed class FakeBrowser : IForegroundBrowser
{
    public string? Url { get; set; }
    public bool Typing { get; set; }
    public List<string> Navigations { get; } = [];

    public BrowserSnapshot? ReadForeground() =>
        Url is null ? null : new BrowserSnapshot(new IntPtr(42), "msedge", "Microsoft Edge", Url, Typing);

    public bool Navigate(IntPtr windowHandle, string url)
    {
        Navigations.Add(url);
        Url = url; // the browser now shows the home page
        return true;
    }
}

internal sealed class FakeUi : IMonitorUi
{
    public List<MonitorResponse?> Summaries { get; } = [];
    public List<(string Title, NoticeKind Kind)> Notices { get; } = [];
    public List<Exception> Errors { get; } = [];
    public bool ExitRequested { get; private set; }

    public void UpdateSummary(MonitorResponse? summary) => Summaries.Add(summary);
    public void ShowNotice(string title, string message, NoticeKind kind) => Notices.Add((title, kind));
    public void RequestExit() => ExitRequested = true;
    public void LogError(string context, Exception error) => Errors.Add(error);
}

/// <summary>Scripted service answers, recording every request.</summary>
internal sealed class FakeService(Func<MonitorRequest, MonitorResponse?> answer) : IServiceChannel
{
    public List<MonitorRequest> Requests { get; } = [];
    public MonitorResponse? TrySend(MonitorRequest request)
    {
        Requests.Add(request);
        return answer(request);
    }
}

/// <summary>Sends requests straight to the real handler, as if over the pipe.</summary>
internal sealed class InProcessService(MonitorRequestHandler handler, string sid) : IServiceChannel
{
    public MonitorResponse? TrySend(MonitorRequest request) => handler.Handle(sid, request);
}

public sealed class MonitorEngineTests : IDisposable
{
    private const string ShortUrl = "https://www.youtube.com/shorts/abc";
    private static readonly MonitorResponse Allowed = new(true, Monitored: true, State: AccessState.Allowed, RemainingMs: 600_000);
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private readonly FakeBrowser _browser = new();
    private readonly FakeUi _ui = new();
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"shortguard-mon-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    [Fact]
    public void First_tick_updates_the_tray_icon()
    {
        // Regression test: the first version crashed here on every tick, so the tray icon
        // stayed on "Checking your time..." and no time was ever counted.
        var service = new FakeService(_ => Allowed);
        var engine = new MonitorEngine(_browser, service, _ui);

        engine.Tick(S(0));

        Assert.Single(_ui.Summaries);
        Assert.Empty(_ui.Errors);
    }

    [Fact]
    public void Shorts_time_is_reported_from_the_first_tick()
    {
        _browser.Url = ShortUrl;
        var service = new FakeService(_ => Allowed);
        var engine = new MonitorEngine(_browser, service, _ui);

        engine.Tick(S(0));
        engine.Tick(S(1));

        var reports = service.Requests.Where(r => r.Op == Ops.Report).ToList();
        Assert.Equal(2, reports.Count);
        Assert.Equal(Platform.YouTubeShorts, reports[1].Platform);
        Assert.Equal(1000, reports[1].Ms);
        Assert.Empty(_ui.Errors);
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abc")]
    [InlineData("https://www.google.com/")]
    public void Normal_pages_are_not_reported(string url)
    {
        _browser.Url = url;
        var service = new FakeService(_ => Allowed);
        var engine = new MonitorEngine(_browser, service, _ui);
        engine.Tick(S(0));
        engine.Tick(S(1));
        Assert.DoesNotContain(service.Requests, r => r.Op == Ops.Report);
    }

    [Fact]
    public void Nothing_is_reported_while_typing_in_the_address_bar()
    {
        _browser.Url = ShortUrl;
        _browser.Typing = true;
        var service = new FakeService(_ => Allowed);
        new MonitorEngine(_browser, service, _ui).Tick(S(0));
        Assert.DoesNotContain(service.Requests, r => r.Op == Ops.Report);
    }

    [Fact]
    public void Blocked_answer_redirects_and_tells_the_child()
    {
        _browser.Url = ShortUrl;
        var service = new FakeService(r => r.Op == Ops.Report
            ? new MonitorResponse(true, Monitored: true, State: AccessState.Blocked, RemainingMs: 0)
            : new MonitorResponse(true, Monitored: true));
        var pause = new MonitorEngine(_browser, service, _ui).Tick(S(0));

        Assert.Equal(["https://www.youtube.com/"], _browser.Navigations);
        Assert.Contains(service.Requests, r => r.Op == Ops.Redirected && r.Platform == Platform.YouTubeShorts);
        Assert.Contains(_ui.Notices, n => n.Kind == NoticeKind.Blocked);
        Assert.Equal(MonitorEngine.RedirectPause, pause);
    }

    [Fact]
    public void Service_unreachable_does_not_disrupt_browsing()
    {
        _browser.Url = ShortUrl;
        var engine = new MonitorEngine(_browser, new FakeService(_ => null), _ui);
        engine.Tick(S(0));
        Assert.Empty(_browser.Navigations);
    }

    [Fact]
    public void A_failing_summary_does_not_stop_monitoring()
    {
        _browser.Url = ShortUrl;
        var service = new FakeService(r => r.Op == Ops.Summary ? throw new InvalidOperationException("boom") : Allowed);
        new MonitorEngine(_browser, service, _ui).Tick(S(0));

        Assert.Single(_ui.Errors);
        Assert.Contains(service.Requests, r => r.Op == Ops.Report);
    }

    [Fact]
    public void Exits_when_account_is_not_monitored()
    {
        var service = new FakeService(_ => new MonitorResponse(true, Monitored: false));
        var engine = new MonitorEngine(_browser, service, _ui);
        engine.Tick(S(0));
        Assert.False(_ui.ExitRequested); // first answer: wait to be sure
        engine.Tick(MonitorEngine.SummaryInterval);
        Assert.True(_ui.ExitRequested);
        Assert.True(engine.Exited);
    }

    [Fact]
    public void Full_simulation_six_minute_limit()
    {
        // Real rules and a real (temporary) database; only the browser and clock are simulated.
        const string sid = "S-1-5-21-0-0-0-1002";
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 11, 18, 0, 0, TimeSpan.Zero));
        var db = new ShortGuardDatabase(_dbPath);
        db.Initialize();
        db.UpsertUser(new MonitoredUser(sid, "Test", true));
        db.SetLimit(sid, PlatformLimit.Minutes(Platform.YouTubeShorts, 6));
        var engine = new PolicyEngine(db, clock);
        var monitor = new MonitorEngine(_browser, new InProcessService(new MonitorRequestHandler(db, engine), sid), _ui);

        _browser.Url = ShortUrl;
        var redirectedAtSecond = -1;
        var t = TimeSpan.Zero;
        for (var second = 1; second <= 7 * 60; second++)
        {
            t += S(1);
            clock.Advance(S(1));
            monitor.Tick(t);
            if (_browser.Navigations.Count > 0) { redirectedAtSecond = second; break; }
        }

        Assert.Empty(_ui.Errors);
        Assert.Equal(["5 minutes left", "1 minute left", "Time's up"], _ui.Notices.Select(n => n.Title));
        Assert.InRange(redirectedAtSecond, 6 * 60, 6 * 60 + 2);
        Assert.True(engine.GetStatus(sid, Platform.YouTubeShorts).IsBlocked);

        // Coming back to a Short later is redirected straight away.
        _browser.Navigations.Clear();
        _browser.Url = ShortUrl;
        monitor.ResumeAt(t);
        monitor.Tick(t + S(1));
        Assert.Single(_browser.Navigations);

        // Normal YouTube still works.
        _browser.Navigations.Clear();
        _browser.Url = "https://www.youtube.com/watch?v=abc";
        monitor.Tick(t + S(5));
        Assert.Empty(_browser.Navigations);
    }
}
