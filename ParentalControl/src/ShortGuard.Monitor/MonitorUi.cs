using System.IO;
using System.Windows.Threading;
using ShortGuard.Core.Ipc;
using ShortGuard.Core.Monitoring;

namespace ShortGuard.Monitor;

/// <summary>
/// Connects the monitor engine (background thread) to the tray icon and pop-ups (UI thread),
/// and writes errors to %LOCALAPPDATA%\ShortGuard\monitor.log for troubleshooting.
/// </summary>
internal sealed class MonitorUi(Dispatcher dispatcher, TrayIcon tray, Action exit) : IMonitorUi
{
    private const long MaxLogBytes = 512 * 1024;
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShortGuard", "monitor.log");
    private static readonly object LogLock = new();

    public void UpdateSummary(MonitorResponse? summary) => dispatcher.BeginInvoke(() => tray.Update(summary));

    public void ShowNotice(string title, string message, NoticeKind kind) =>
        dispatcher.BeginInvoke(() => Notice.Show(title, message, kind));

    public void RequestExit() => dispatcher.BeginInvoke(exit);

    public void LogError(string context, Exception error) => Log($"ERROR in {context}: {error}");

    public static void Log(string message)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxLogBytes)
                    File.Move(LogPath, LogPath + ".old", overwrite: true);
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
            // Logging must never break the monitor.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
