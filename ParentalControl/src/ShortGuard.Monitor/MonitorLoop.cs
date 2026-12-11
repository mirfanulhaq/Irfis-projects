using System.Diagnostics;
using ShortGuard.Core.Browsers;
using ShortGuard.Core.Ipc;
using ShortGuard.Core.Monitoring;

namespace ShortGuard.Monitor;

/// <summary>
/// Runs <see cref="MonitorEngine"/> once a second on a background thread, so that reading the
/// browser never freezes the tray icon or pop-ups. All decisions live in MonitorEngine.
/// </summary>
internal sealed class MonitorLoop(IMonitorUi ui)
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private readonly CancellationTokenSource _cts = new();
    private readonly ShortGuardClient _client = new();
    private Thread? _thread;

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
        var engine = new MonitorEngine(new BrowserUrlReader(), _client, ui);
        var clock = Stopwatch.StartNew();

        while (!_cts.IsCancellationRequested && !engine.Exited)
        {
            var pause = engine.Tick(clock.Elapsed);
            if (pause > TimeSpan.Zero)
            {
                _cts.Token.WaitHandle.WaitOne(pause);
                engine.ResumeAt(clock.Elapsed);
            }
            _cts.Token.WaitHandle.WaitOne(Tick);
        }
    }
}
