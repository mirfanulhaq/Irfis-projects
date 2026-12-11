using ShortGuard.Core.Browsers;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Ipc;

namespace ShortGuard.Core.Monitoring;

public enum NoticeKind { Info, Warning, Blocked }

/// <summary>Reads and controls the browser in front. Implemented by <see cref="BrowserUrlReader"/>.</summary>
public interface IForegroundBrowser
{
    BrowserSnapshot? ReadForeground();
    bool Navigate(IntPtr windowHandle, string url);
}

/// <summary>Talks to the ShortGuard service. Implemented by <see cref="ShortGuardClient"/>.</summary>
public interface IServiceChannel
{
    MonitorResponse? TrySend(MonitorRequest request);
}

/// <summary>What the monitor shows the user. Implemented by the monitor app (tray icon, pop-ups).</summary>
public interface IMonitorUi
{
    void UpdateSummary(MonitorResponse? summary);
    void ShowNotice(string title, string message, NoticeKind kind);
    void RequestExit();
    void LogError(string context, Exception error);
}

/// <summary>
/// The monitor's decisions, separated from timers and threads so they can be tested:
/// once per tick, look at the browser in front; if it shows short videos, report the time
/// to the service and act on the answer (warn or redirect).
/// </summary>
public sealed class MonitorEngine(IForegroundBrowser browser, IServiceChannel service, IMonitorUi ui)
{
    public static readonly TimeSpan MaxTick = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan SummaryInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan RedirectPause = TimeSpan.FromSeconds(2);

    private TimeSpan? _lastTick;
    private TimeSpan? _lastSummary;
    private int _notMonitoredCount;

    public bool Exited { get; private set; }

    /// <summary>
    /// Runs one check. <paramref name="now"/> is time since the monitor started.
    /// Returns how long to pause before the next tick (zero normally).
    /// </summary>
    public TimeSpan Tick(TimeSpan now)
    {
        if (Exited)
            return TimeSpan.Zero;

        var elapsed = _lastTick is { } last ? now - last : TimeSpan.Zero;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        if (elapsed > MaxTick) elapsed = MaxTick;
        _lastTick = now;

        // Each part is protected separately: a problem with one must never stop the other.
        if (_lastSummary is null || now - _lastSummary.Value >= SummaryInterval)
        {
            _lastSummary = now;
            try
            {
                RefreshSummary();
            }
            catch (Exception ex)
            {
                ui.LogError("summary", ex);
            }
            if (Exited)
                return TimeSpan.Zero;
        }

        try
        {
            return CheckForeground(elapsed);
        }
        catch (Exception ex)
        {
            ui.LogError("foreground check", ex);
            return TimeSpan.Zero;
        }
    }

    /// <summary>Call after pausing, so the pause is not counted as viewing time.</summary>
    public void ResumeAt(TimeSpan now) => _lastTick = now;

    private void RefreshSummary()
    {
        var summary = service.TrySend(new MonitorRequest(Ops.Summary));
        if (summary is { Ok: true, Monitored: false })
        {
            // Two answers in a row, to be sure before exiting.
            if (++_notMonitoredCount >= 2)
            {
                Exited = true;
                ui.RequestExit();
                return;
            }
        }
        else
        {
            _notMonitoredCount = 0;
        }
        ui.UpdateSummary(summary);
    }

    private TimeSpan CheckForeground(TimeSpan elapsed)
    {
        var snap = browser.ReadForeground();
        if (snap is null || snap.AddressBarHasFocus)
            return TimeSpan.Zero;

        var platform = UrlClassifier.Classify(snap.Url);
        if (platform == Platform.None)
            return TimeSpan.Zero;

        var response = service.TrySend(new MonitorRequest(Ops.Report, platform, (long)elapsed.TotalMilliseconds));
        if (response is null || !response.Ok)
            return TimeSpan.Zero; // service unreachable: do not disrupt browsing

        if (response.IsBlocked)
        {
            if (browser.Navigate(snap.WindowHandle, UrlClassifier.HomeUrl(platform)))
            {
                service.TrySend(new MonitorRequest(Ops.Redirected, platform, Browser: snap.ProcessName));
                ui.ShowNotice("Time's up",
                    $"You have used all your {UrlClassifier.DisplayName(platform)} time for today. " +
                    "You can keep using the rest of the site. Your time resets at midnight.",
                    NoticeKind.Blocked);
                _lastSummary = null; // refresh the tray icon straight away
            }
            return RedirectPause;
        }

        if (response.Warning is int minutes)
        {
            ui.ShowNotice(minutes == 1 ? "1 minute left" : $"{minutes} minutes left",
                $"{minutes} minute{(minutes == 1 ? "" : "s")} of {UrlClassifier.DisplayName(platform)} time left for today.",
                NoticeKind.Warning);
            _lastSummary = null;
        }
        return TimeSpan.Zero;
    }
}
