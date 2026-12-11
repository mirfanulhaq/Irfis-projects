namespace ShortGuard.Monitor;

/// <summary>
/// The ShortGuard monitor. Started by the ShortGuard service inside each monitored user's
/// Windows session. Has no main window: only a tray icon and short pop-up messages.
/// </summary>
public partial class App : System.Windows.Application
{
    private Mutex? _singleInstance;
    private MonitorLoop? _loop;
    private TrayIcon? _tray;

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        // Only one monitor per Windows session.
        _singleInstance = new Mutex(true, @"Local\ShortGuard.Monitor", out var isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        _tray = new TrayIcon();
        _loop = new MonitorLoop(Dispatcher, _tray);
        _loop.NotMonitored += () => Dispatcher.BeginInvoke(() => Shutdown());
        _loop.Start();
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        _loop?.Stop();
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
