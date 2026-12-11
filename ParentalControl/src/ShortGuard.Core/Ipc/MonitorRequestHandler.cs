using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Core.Ipc;

/// <summary>
/// Answers monitor requests. The caller's identity (SID) comes from Windows, never from the
/// message, so a child cannot report time against, or ask about, another account.
/// Nothing a monitor can send reduces recorded time or grants extra time.
/// </summary>
public sealed class MonitorRequestHandler(ShortGuardDatabase db, PolicyEngine engine)
{
    private static readonly Platform[] AllPlatforms =
        Enum.GetValues<Platform>().Where(p => p != Platform.None).ToArray();

    /// <summary>Called once per connection with the identity Windows reports for the client.</summary>
    public void OnClientConnected(string sid, string userName) => db.EnsureUser(sid, userName);

    public MonitorResponse Handle(string sid, MonitorRequest request)
    {
        switch (request.Op)
        {
            case Ops.Ping:
                return new MonitorResponse(true, Monitored: engine.IsMonitored(sid));

            case Ops.Status:
            {
                if (!IsValid(request.Platform)) return Invalid("platform");
                var s = engine.GetStatus(sid, request.Platform);
                return new MonitorResponse(true, Monitored: engine.IsMonitored(sid), State: s.State, RemainingMs: Ms(s.Remaining));
            }

            case Ops.Report:
            {
                if (!IsValid(request.Platform)) return Invalid("platform");
                if (request.Ms < 0) return Invalid("ms");
                var d = engine.RecordViewing(sid, request.Platform, TimeSpan.FromMilliseconds(request.Ms));
                return new MonitorResponse(true, Monitored: engine.IsMonitored(sid), State: d.Status.State,
                    RemainingMs: Ms(d.Status.Remaining), Warning: d.WarningMinutesLeft);
            }

            case Ops.Redirected:
            {
                if (!IsValid(request.Platform)) return Invalid("platform");
                var browser = request.Browser ?? "";
                if (browser.Length > 32) browser = browser[..32];
                if (engine.IsMonitored(sid))
                    engine.RecordRedirect(sid, request.Platform, browser);
                return new MonitorResponse(true);
            }

            case Ops.Summary:
            {
                var monitored = engine.IsMonitored(sid);
                var list = AllPlatforms.Select(p =>
                {
                    var s = engine.GetStatus(sid, p);
                    return new PlatformStatus(p, s.State, Ms(s.Remaining));
                }).ToList();
                return new MonitorResponse(true, Monitored: monitored, Platforms: list,
                    ShowTray: db.GetSetting(SettingKeys.ShowTrayToChild) != "0");
            }

            default:
                return new MonitorResponse(false, $"Unknown operation '{request.Op}'.");
        }
    }

    private static bool IsValid(Platform p) => p != Platform.None && Enum.IsDefined(p);
    private static long? Ms(TimeSpan? t) => t is { } v ? (long)v.TotalMilliseconds : null;
    private static MonitorResponse Invalid(string field) => new(false, $"Invalid {field}.");
}
