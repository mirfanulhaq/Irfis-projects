using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using ShortGuard.Core.Browsers;
using ShortGuard.Core.Detection;

namespace BrowserProbe;

/// <summary>
/// Test program: once per second, reads the address of the browser the user is looking at,
/// shows what ShortGuard would detect, and counts time per platform.
/// </summary>
public partial class MainWindow : Window
{
    private readonly BrowserUrlReader _reader = new();
    private readonly Dictionary<Platform, TimeSpan> _totals = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly object _lock = new();
    private readonly object _readerLock = new();
    private BrowserSnapshot? _lastShortVideoTab;
    private Platform _lastShortVideoPlatform;
    private string? _lastLoggedUrl;

    public MainWindow()
    {
        InitializeComponent();
        foreach (var p in Enum.GetValues<Platform>().Where(p => p != Platform.None))
            _totals[p] = TimeSpan.Zero;
        RenderTotals();

        // UI Automation calls can take a moment, so they run on a background thread
        // to keep this window responsive.
        var thread = new Thread(PollLoop) { IsBackground = true, Name = "Probe" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        Closed += (_, _) => _cts.Cancel();
    }

    private void PollLoop()
    {
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed;
        while (!_cts.IsCancellationRequested)
        {
            var now = clock.Elapsed;
            var delta = now - last;
            last = now;

            BrowserSnapshot? snap = null;
            long readMs;
            var sw = Stopwatch.StartNew();
            try { lock (_readerLock) snap = _reader.ReadForeground(); }
            catch (Exception ex) { Log($"ERROR {ex.GetType().Name}: {ex.Message}"); }
            readMs = sw.ElapsedMilliseconds;

            if (snap is not null)
            {
                // While the child is typing in the address bar, the text is not a real page yet.
                var platform = snap.AddressBarHasFocus ? Platform.None : UrlClassifier.Classify(snap.Url);
                if (platform != Platform.None)
                {
                    lock (_lock)
                    {
                        _totals[platform] += delta;
                        _lastShortVideoTab = snap;
                        _lastShortVideoPlatform = platform;
                    }
                }

                if (snap.Url != _lastLoggedUrl && !snap.AddressBarHasFocus)
                {
                    _lastLoggedUrl = snap.Url;
                    Log($"{snap.ProcessName,-8} {UrlClassifier.DisplayName(platform),-17} {readMs,4}ms  {snap.Url ?? "(address not found)"}");
                }

                Dispatcher.BeginInvoke(() => Render(snap, platform));
            }

            _cts.Token.WaitHandle.WaitOne(1000);
        }
    }

    private void Render(BrowserSnapshot snap, Platform platform)
    {
        BrowserText.Text = snap.BrowserName;
        UrlText.Text = snap.AddressBarHasFocus
            ? "(typing in address bar…)"
            : snap.Url ?? "(could not read the address bar)";
        DetectedText.Text = platform == Platform.None ? "Normal browsing" : $"{UrlClassifier.DisplayName(platform)} detected";

        var isShort = platform != Platform.None;
        DetectedBadge.Background = new SolidColorBrush(isShort ? Color.FromRgb(0xFB, 0xE5, 0xE5) : Color.FromRgb(0xE3, 0xF5, 0xEE));
        DetectedText.Foreground = new SolidColorBrush(isShort ? Color.FromRgb(0xD6, 0x45, 0x45) : Color.FromRgb(0x1F, 0x9D, 0x6B));
        RenderTotals();
    }

    private void RenderTotals()
    {
        lock (_lock)
        {
            TotalsText.Text = string.Join(Environment.NewLine,
                _totals.Select(kv => $"{UrlClassifier.DisplayName(kv.Key),-18} {kv.Value:mm\\:ss}"));
        }
    }

    private void RedirectButton_Click(object sender, RoutedEventArgs e)
    {
        BrowserSnapshot? tab;
        Platform platform;
        lock (_lock)
        {
            tab = _lastShortVideoTab;
            platform = _lastShortVideoPlatform;
        }
        if (tab is null)
        {
            Log("No short-video tab seen yet. Open a YouTube Short first.");
            return;
        }

        var home = UrlClassifier.HomeUrl(platform);
        // Run off the UI thread: UI Automation must not be called from this window's own thread.
        Task.Run(() =>
        {
            bool ok;
            lock (_readerLock) ok = _reader.Navigate(tab.WindowHandle, home);
            Log(ok ? $"REDIRECT {tab.ProcessName} -> {home}" : $"REDIRECT FAILED ({tab.ProcessName})");
        });
    }

    private void Log(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {message}";
        Dispatcher.BeginInvoke(() =>
        {
            LogList.Items.Insert(0, line);
            if (LogList.Items.Count > 200)
                LogList.Items.RemoveAt(LogList.Items.Count - 1);
        });
    }
}
