namespace ShortGuard.Service;

internal static class ServiceInfo
{
    public const string ServiceName = "ShortGuard";
    public const string MonitorExeName = "ShortGuard.Monitor.exe";
    public const string MonitorProcessName = "ShortGuard.Monitor";

    /// <summary>The monitor is installed next to the service.</summary>
    public static string MonitorPath => Path.Combine(AppContext.BaseDirectory, MonitorExeName);
}
