using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Service;

/// <summary>
/// Every few seconds, makes sure the monitor is running in the session of every logged-in
/// monitored user. If a child ends it in Task Manager, it is started again within seconds.
/// Only works when running as SYSTEM (a Windows service).
/// </summary>
internal sealed class SessionLauncher(ShortGuardDatabase db, PolicyEngine engine, ILogger<SessionLauncher> logger)
    : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(3);
    private bool _warnedMissingMonitor;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                CheckSessions();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Session check failed.");
            }
            await Task.Delay(CheckInterval, stoppingToken).ConfigureAwait(false);
        }
    }

    private void CheckSessions()
    {
        foreach (var sessionId in ActiveSessionIds())
        {
            if (!Native.WTSQueryUserToken(sessionId, out var token))
                continue; // nobody signed in to this session (e.g. the lock/logon screen)

            try
            {
                string sid, name;
                using (var identity = new WindowsIdentity(token))
                {
                    sid = identity.User!.Value;
                    name = identity.Name.Contains('\\') ? identity.Name[(identity.Name.LastIndexOf('\\') + 1)..] : identity.Name;
                }

                db.EnsureUser(sid, name);
                if (!engine.IsMonitored(sid) || MonitorRunningIn(sessionId))
                    continue;

                if (!File.Exists(ServiceInfo.MonitorPath))
                {
                    if (!_warnedMissingMonitor)
                        logger.LogWarning("Monitor not found at {Path}; cannot protect user {User}.", ServiceInfo.MonitorPath, name);
                    _warnedMissingMonitor = true;
                    continue;
                }

                var pid = StartAsUser(token, ServiceInfo.MonitorPath);
                logger.LogInformation("Started monitor for {User} in session {Session} (process {Pid}).", name, sessionId, pid);
            }
            finally
            {
                Native.CloseHandle(token);
            }
        }
    }

    private static List<int> ActiveSessionIds()
    {
        var result = new List<int>();
        if (!Native.WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var buffer, out var count))
            return result;
        try
        {
            var size = Marshal.SizeOf<Native.WTS_SESSION_INFO>();
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<Native.WTS_SESSION_INFO>(buffer + i * size);
                if (info.State == Native.WTSActive)
                    result.Add(info.SessionID);
            }
        }
        finally
        {
            Native.WTSFreeMemory(buffer);
        }
        return result;
    }

    private static bool MonitorRunningIn(int sessionId)
    {
        var processes = Process.GetProcessesByName(ServiceInfo.MonitorProcessName);
        try
        {
            return processes.Any(p => p.SessionId == sessionId);
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    /// <summary>Starts a program on the user's desktop, running with that user's own rights.</summary>
    private static int StartAsUser(IntPtr userToken, string exePath)
    {
        if (!Native.CreateEnvironmentBlock(out var env, userToken, false))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateEnvironmentBlock failed");
        try
        {
            var si = new Native.STARTUPINFO
            {
                cb = Marshal.SizeOf<Native.STARTUPINFO>(),
                lpDesktop = @"winsta0\default",
            };
            var cmd = new StringBuilder($"\"{exePath}\"");
            if (!Native.CreateProcessAsUser(userToken, exePath, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    Native.CREATE_UNICODE_ENVIRONMENT, env, Path.GetDirectoryName(exePath), ref si, out var pi))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessAsUser failed");

            Native.CloseHandle(pi.hThread);
            Native.CloseHandle(pi.hProcess);
            return pi.dwProcessId;
        }
        finally
        {
            Native.DestroyEnvironmentBlock(env);
        }
    }

    private static class Native
    {
        public const int WTSActive = 0;
        public const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;

        [StructLayout(LayoutKind.Sequential)]
        public struct WTS_SESSION_INFO
        {
            public int SessionID;
            public IntPtr pWinStationName;
            public int State;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct STARTUPINFO
        {
            public int cb;
            public string? lpReserved;
            public string? lpDesktop;
            public string? lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION
        {
            public IntPtr hProcess, hThread;
            public int dwProcessId, dwThreadId;
        }

        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSEnumerateSessions(IntPtr hServer, int reserved, int version, out IntPtr sessionInfo, out int count);

        [DllImport("wtsapi32.dll")]
        public static extern void WTSFreeMemory(IntPtr memory);

        [DllImport("wtsapi32.dll", SetLastError = true)]
        public static extern bool WTSQueryUserToken(int sessionId, out IntPtr token);

        [DllImport("userenv.dll", SetLastError = true)]
        public static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);

        [DllImport("userenv.dll", SetLastError = true)]
        public static extern bool DestroyEnvironmentBlock(IntPtr environment);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool CreateProcessAsUser(IntPtr token, string? applicationName, StringBuilder? commandLine,
            IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint creationFlags,
            IntPtr environment, string? currentDirectory, ref STARTUPINFO startupInfo, out PROCESS_INFORMATION processInfo);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);
    }
}
