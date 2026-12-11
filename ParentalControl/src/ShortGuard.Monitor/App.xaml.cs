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

        DispatcherUnhandledException += (_, args) =>
        {
            MonitorUi.Log($"ERROR (UI): {args.Exception}");
            args.Handled = true; // keep running
        };

        MonitorUi.Log("Monitor started.");
        _tray = new TrayIcon();
        _loop = new MonitorLoop(new MonitorUi(Dispatcher, _tray, () => Shutdown()));
        _loop.Start();
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        MonitorUi.Log("Monitor stopped.");
        _loop?.Stop();
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
