using System.Diagnostics;
using System.Windows.Threading;
using ShortGuard.Core.Browsers;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Ipc;

namespace ShortGuard.Monitor;

/// <summary>
/// The heart of the monitor. Once a second: look at the browser in front, and if it shows
/// short videos, report the time to the service and act on its answer (warn or redirect).
/// Runs on its own background thread so the tray icon and pop-ups stay responsive.
/// </summary>
internal sealed class MonitorLoop(Dispatcher ui, TrayIcon tray)
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    /// <summary>Longest time counted for a single tick (e.g. if the PC was busy).</summary>
    private static readonly TimeSpan MaxTick = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SummaryInterval = TimeSpan.FromSeconds(15);
    /// <summary>After a redirect, give the browser time to load the home page.</summary>
    private static readonly TimeSpan RedirectPause = TimeSpan.FromSeconds(2);

    private readonly CancellationTokenSource _cts = new();
    private readonly BrowserUrlReader _reader = new();
    private readonly ShortGuardClient _client = new();
    private Thread? _thread;

    /// <summary>Raised when the service says this account is not monitored: the monitor exits.</summary>
    public event Action? NotMonitored;

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "ShortGuard monitor" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void Stop()
    {
        _cts.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(3));
        _client.Dispose();
    }

    private void Run()
    {
        var clock = Stopwatch.StartNew();
        var lastTick = clock.Elapsed;
        var lastSummary = TimeSpan.MinValue;
        var notMonitoredCount = 0;

        while (!_cts.IsCancellationRequested)
        {
            var now = clock.Elapsed;
            var elapsed = now - lastTick;
            lastTick = now;
            if (elapsed > MaxTick) elapsed = MaxTick;

            try
            {
                if (now - lastSummary >= SummaryInterval)
                {
                    lastSummary = now;
                    var summary = _client.TrySend(new MonitorRequest(Ops.Summary));
                    if (summary is { Ok: true, Monitored: false })
                    {
                        // Two checks in a row, to be sure before exiting.
                        if (++notMonitoredCount >= 2)
                        {
                            NotMonitored?.Invoke();
                            return;
                        }
                    }
                    else
                    {
                        notMonitoredCount = 0;
                    }
                    ui.BeginInvoke(() => tray.Update(summary));
                }

                var pause = CheckForeground(elapsed);
                if (pause > TimeSpan.Zero)
                {
                    _cts.Token.WaitHandle.WaitOne(pause);
                    lastTick = clock.Elapsed; // time spent pausing is not viewing time
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"ShortGuard monitor error: {ex}");
            }

            _cts.Token.WaitHandle.WaitOne(Tick);
        }
    }

    /// <summary>Returns how long to pause before the next check (zero normally).</summary>
    private TimeSpan CheckForeground(TimeSpan elapsed)
    {
        var snap = _reader.ReadForeground();
        if (snap is null || snap.AddressBarHasFocus)
            return TimeSpan.Zero;

        var platform = UrlClassifier.Classify(snap.Url);
        if (platform == Platform.None)
            return TimeSpan.Zero;

        var response = _client.TrySend(new MonitorRequest(Ops.Report, platform, (long)elapsed.TotalMilliseconds));
        if (response is null || !response.Ok)
            return TimeSpan.Zero; // service unreachable: do not disrupt browsing

        if (response.IsBlocked)
        {
            var home = UrlClassifier.HomeUrl(platform);
            if (_reader.Navigate(snap.WindowHandle, home))
            {
                _client.TrySend(new MonitorRequest(Ops.Redirected, platform, Browser: snap.ProcessName));
                ui.BeginInvoke(() => Notice.Show(
                    "Time's up",
                    $"You have used all your {UrlClassifier.DisplayName(platform)} time for today. " +
                    "You can keep using the rest of the site. Your time resets at midnight.",
                    NoticeKind.Blocked));
            }
            return RedirectPause;
        }

        if (response.Warning is int minutes)
        {
            ui.BeginInvoke(() => Notice.Show(
                minutes == 1 ? "1 minute left" : $"{minutes} minutes left",
                $"{minutes} minute{(minutes == 1 ? "" : "s")} of {UrlClassifier.DisplayName(platform)} time left for today.",
                NoticeKind.Warning));
        }
        return TimeSpan.Zero;
    }
}
