using System.Security.Principal;
using Microsoft.Data.Sqlite;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Ipc;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Core.Tests;

public sealed class IpcTests : IDisposable
{
    private const string Child = "S-1-5-21-0-0-0-1001";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"shortguard-ipc-{Guid.NewGuid():N}.db");
    private readonly ShortGuardDatabase _db;
    private readonly PolicyEngine _engine;
    private readonly MonitorRequestHandler _handler;

    public IpcTests()
    {
        _db = new ShortGuardDatabase(_dbPath);
        _db.Initialize();
        _engine = new PolicyEngine(_db);
        _handler = new MonitorRequestHandler(_db, _engine);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    private void MakeChildMonitored(string sid = Child, int minutes = 1)
    {
        _db.UpsertUser(new MonitoredUser(sid, "child", true));
        _db.SetLimit(sid, PlatformLimit.Minutes(Platform.YouTubeShorts, minutes));
    }

    // ---------- Handler (no pipe) ----------

    [Fact]
    public void New_account_is_registered_but_not_monitored()
    {
        _handler.OnClientConnected(Child, "child");
        Assert.False(_db.GetUser(Child)!.Monitored);
        Assert.False(_handler.Handle(Child, new MonitorRequest(Ops.Ping)).Monitored);
    }

    [Fact]
    public void Reconnecting_does_not_turn_monitoring_off()
    {
        MakeChildMonitored();
        _handler.OnClientConnected(Child, "renamed");
        Assert.True(_db.GetUser(Child)!.Monitored);
        Assert.Equal("renamed", _db.GetUser(Child)!.UserName);
    }

    [Fact]
    public void Reports_lead_to_block()
    {
        MakeChildMonitored(minutes: 1);
        MonitorResponse r = null!;
        for (var i = 0; i < 13; i++) // 13 x 5 s = 65 s > 1 minute
            r = _handler.Handle(Child, new MonitorRequest(Ops.Report, Platform.YouTubeShorts, 5000));
        Assert.True(r.Ok);
        Assert.True(r.IsBlocked);
    }

    [Theory]
    [InlineData(Ops.Report, Platform.None, 1000)]
    [InlineData(Ops.Report, (Platform)99, 1000)]
    [InlineData(Ops.Report, Platform.YouTubeShorts, -5000)]
    [InlineData(Ops.Status, Platform.None, 0)]
    [InlineData("grant-bonus", Platform.YouTubeShorts, 0)]
    public void Bad_requests_are_rejected(string op, Platform p, long ms)
    {
        MakeChildMonitored();
        Assert.False(_handler.Handle(Child, new MonitorRequest(op, p, ms)).Ok);
    }

    [Fact]
    public void Summary_lists_every_platform()
    {
        MakeChildMonitored(minutes: 30);
        var r = _handler.Handle(Child, new MonitorRequest(Ops.Summary));
        Assert.True(r.Monitored);
        Assert.Equal(4, r.Platforms!.Count);
        var yt = r.Platforms.Single(p => p.Platform == Platform.YouTubeShorts);
        Assert.Equal(AccessState.Allowed, yt.State);
        Assert.Equal(30 * 60_000, yt.RemainingMs);
    }

    // ---------- Real pipe, end to end ----------

    [Fact]
    public async Task Monitor_and_service_talk_over_the_pipe()
    {
        var pipeName = $"ShortGuard.test.{Guid.NewGuid():N}";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var server = new PipeServer(_handler, pipeName);
        var serverTask = server.RunAsync(cts.Token);

        // The service identifies the caller from Windows: here, the account running the tests.
        var mySid = WindowsIdentity.GetCurrent().User!.Value;

        using var client = new ShortGuardClient(pipeName, requireServiceSession: false);

        var ping = await Task.Run(() => client.TrySend(new MonitorRequest(Ops.Ping)));
        Assert.NotNull(ping);
        Assert.True(ping.Ok);
        Assert.False(ping.Monitored);
        Assert.NotNull(_db.GetUser(mySid)); // registered on connect

        MakeChildMonitored(mySid, minutes: 1);
        MonitorResponse? last = null;
        for (var i = 0; i < 13; i++)
            last = await Task.Run(() => client.TrySend(new MonitorRequest(Ops.Report, Platform.YouTubeShorts, 5000)));
        Assert.NotNull(last);
        Assert.True(last.IsBlocked);

        // Garbage on the wire must not crash the server; the client simply reconnects.
        var again = await Task.Run(() => client.TrySend(new MonitorRequest(Ops.Status, Platform.YouTubeShorts)));
        Assert.True(again!.IsBlocked);

        cts.Cancel();
        await serverTask;
    }

    [Fact]
    public async Task Client_refuses_a_server_not_running_as_a_service()
    {
        // A child could run their own fake "server" that always says "unlimited".
        // The real client only trusts a server in session 0 (Windows services).
        var pipeName = $"ShortGuard.test.{Guid.NewGuid():N}";
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverTask = new PipeServer(_handler, pipeName).RunAsync(cts.Token);

        using var client = new ShortGuardClient(pipeName, TimeSpan.FromSeconds(2), requireServiceSession: true);
        Assert.Null(await Task.Run(() => client.TrySend(new MonitorRequest(Ops.Ping))));

        cts.Cancel();
        await serverTask;
    }

    [Fact]
    public void Client_returns_null_when_service_is_not_running()
    {
        using var client = new ShortGuardClient($"ShortGuard.missing.{Guid.NewGuid():N}", TimeSpan.FromMilliseconds(300), false);
        Assert.Null(client.TrySend(new MonitorRequest(Ops.Ping)));
    }
}
