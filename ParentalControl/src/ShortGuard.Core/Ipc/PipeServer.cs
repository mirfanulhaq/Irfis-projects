using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace ShortGuard.Core.Ipc;

/// <summary>
/// The service side of the pipe. Accepts many monitors at once (one per logged-in user).
/// </summary>
public sealed class PipeServer(
    MonitorRequestHandler handler,
    string pipeName = PipeProtocol.PipeName,
    Action<string, Exception?>? log = null)
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public async Task RunAsync(CancellationToken ct)
    {
        var first = true;
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = CreatePipe(first);
                first = false;
            }
            catch (UnauthorizedAccessException ex) when (first)
            {
                // Another program already owns this pipe name: possibly an attempt to impersonate us.
                log?.Invoke($"Pipe '{pipeName}' is already in use by another program.", ex);
                throw;
            }

            try
            {
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                break;
            }

            _ = Task.Run(() => HandleClientAsync(pipe, ct), CancellationToken.None);
        }
    }

    private NamedPipeServerStream CreatePipe(bool firstInstance)
    {
        // Who may connect: any signed-in user on this PC (each child's monitor).
        // Remote computers are refused.
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        // The account running the server (SYSTEM for the real service) needs full rights
        // to create further instances of its own pipe.
        using (var me = WindowsIdentity.GetCurrent())
            security.AddAccessRule(new PipeAccessRule(me.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));

        var options = PipeOptions.Asynchronous | (firstInstance ? PipeOptions.FirstPipeInstance : 0);
        return NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, options,
            inBufferSize: 0, outBufferSize: 0, security);
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using var _ = pipe.ConfigureAwait(false);
        try
        {
            // Ask Windows who is on the other end of the pipe.
            var who = PipeClientIdentity.Get(pipe.SafePipeHandle);
            if (who is null)
                return;
            var (sid, name) = who.Value;

            handler.OnClientConnected(sid, StripDomain(name));

            using var reader = new StreamReader(pipe, Utf8, false, 1024, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, Utf8, 1024, leaveOpen: true) { AutoFlush = true };

            while (!ct.IsCancellationRequested && pipe.IsConnected)
            {
                var line = await ReadLineAsync(reader, ct).ConfigureAwait(false);
                if (line is null)
                    break; // client closed the pipe, or sent something too long

                MonitorResponse response;
                try
                {
                    var request = System.Text.Json.JsonSerializer.Deserialize<MonitorRequest>(line, PipeProtocol.Json);
                    response = request is null
                        ? new MonitorResponse(false, "Empty request.")
                        : handler.Handle(sid, request);
                }
                catch (System.Text.Json.JsonException)
                {
                    response = new MonitorResponse(false, "Malformed request.");
                }
                catch (Exception ex)
                {
                    log?.Invoke("Error while handling a monitor request.", ex);
                    response = new MonitorResponse(false, "Internal error.");
                }

                var json = System.Text.Json.JsonSerializer.Serialize(response, PipeProtocol.Json);
                await writer.WriteLineAsync(json.AsMemory(), ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Client went away or service is stopping: normal.
        }
        catch (Exception ex)
        {
            log?.Invoke("Unexpected error in a monitor connection.", ex);
        }
    }

    /// <summary>Reads one line, refusing lines longer than the protocol allows.</summary>
    private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var buffer = new char[1];
        while (true)
        {
            var n = await reader.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (n == 0)
                return null;
            if (buffer[0] == '\n')
                return sb.ToString().TrimEnd('\r');
            if (sb.Length >= PipeProtocol.MaxMessageLength)
                return null;
            sb.Append(buffer[0]);
        }
    }

    private static string StripDomain(string name)
    {
        var i = name.LastIndexOf('\\');
        return i >= 0 ? name[(i + 1)..] : name;
    }
}
