using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace ShortGuard.Core.Ipc;

/// <summary>
/// The monitor side of the pipe. Reconnects automatically if the service restarts.
/// Not thread-safe: use from one thread.
/// </summary>
public sealed partial class ShortGuardClient : Monitoring.IServiceChannel, IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _pipeName;
    private readonly TimeSpan _timeout;
    private readonly bool _requireServiceSession;
    private NamedPipeClientStream? _pipe;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    /// <param name="requireServiceSession">
    /// Only talk to a server running as a Windows service (session 0). Stops a child from
    /// running a fake server that answers "unlimited". Disabled only in tests.
    /// </param>
    public ShortGuardClient(string pipeName = PipeProtocol.PipeName, TimeSpan? timeout = null, bool requireServiceSession = true)
    {
        _pipeName = pipeName;
        _timeout = timeout ?? TimeSpan.FromSeconds(3);
        _requireServiceSession = requireServiceSession;
    }

    public bool IsConnected => _pipe?.IsConnected == true;

    /// <summary>Sends a request. Returns null if the service could not be reached.</summary>
    public MonitorResponse? TrySend(MonitorRequest request)
    {
        // One retry: the first attempt may fail on a stale connection after a service restart.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (!IsConnected && !Connect())
                    return null;

                using var cts = new CancellationTokenSource(_timeout);
                var json = JsonSerializer.Serialize(request, PipeProtocol.Json);
                _writer!.WriteLineAsync(json.AsMemory(), cts.Token).GetAwaiter().GetResult();
                var line = _reader!.ReadLineAsync(cts.Token).AsTask().GetAwaiter().GetResult();
                if (line is null)
                    throw new IOException("Service closed the connection.");
                return JsonSerializer.Deserialize<MonitorResponse>(line, PipeProtocol.Json);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException
                                           or ObjectDisposedException or InvalidOperationException)
            {
                Disconnect();
            }
        }
        return null;
    }

    private bool Connect()
    {
        Disconnect();
        var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        try
        {
            pipe.Connect((int)_timeout.TotalMilliseconds);
            if (_requireServiceSession && !ServerIsService(pipe.SafePipeHandle))
            {
                pipe.Dispose();
                return false;
            }
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            pipe.Dispose();
            return false;
        }

        _pipe = pipe;
        _reader = new StreamReader(pipe, Utf8, false, 1024, leaveOpen: true);
        _writer = new StreamWriter(pipe, Utf8, 1024, leaveOpen: true) { AutoFlush = true };
        return true;
    }

    private static bool ServerIsService(SafePipeHandle handle)
    {
        if (!GetNamedPipeServerProcessId(handle, out var pid))
            return false;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.SessionId == 0; // Windows services run in session 0; user programs never do.
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private void Disconnect()
    {
        // Disposing a writer on a broken pipe tries to flush and can throw: ignore that.
        try { _writer?.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
        try { _reader?.Dispose(); } catch (IOException) { }
        try { _pipe?.Dispose(); } catch (IOException) { }
        _reader = null;
        _writer = null;
        _pipe = null;
    }

    public void Dispose() => Disconnect();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);
}
