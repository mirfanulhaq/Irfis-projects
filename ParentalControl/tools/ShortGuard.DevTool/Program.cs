// DEVELOPMENT ONLY. Usage (as administrator):
//   ShortGuard.DevTool monitor <windows-user> [Platform=minutes ...]   minutes: number, 0 = blocked, "unlimited"
//   ShortGuard.DevTool unmonitor <windows-user>
//   ShortGuard.DevTool show
using System.Security.Principal;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

//   ShortGuard.DevTool --db <path> seed-demo <windows-user>           fills a TEST database with sample data
var dbPath = ShortGuardDatabase.DefaultPath;
if (args.Length >= 2 && args[0] == "--db")
{
    dbPath = args[1];
    args = args[2..];
}
var db = new ShortGuardDatabase(dbPath);
db.Initialize();

switch (args.FirstOrDefault())
{
    case "seed-demo" when args.Length >= 2 && dbPath != ShortGuardDatabase.DefaultPath:
    {
        var sid = SidOf(args[1]);
        db.UpsertUser(new MonitoredUser(sid, args[1], true));
        db.SetLimit(sid, PlatformLimit.Minutes(Platform.YouTubeShorts, 30));
        db.SetLimit(sid, PlatformLimit.Minutes(Platform.InstagramReels, 20));
        db.SetLimit(sid, PlatformLimit.Blocked(Platform.TikTok));
        db.SetLimit(sid, PlatformLimit.Minutes(Platform.Dailymotion, 15));
        var today = DateOnly.FromDateTime(DateTime.Today);
        int[][] week = [[25, 10, 0, 5], [30, 15, 0, 0], [18, 6, 0, 2], [30, 20, 0, 0], [12, 8, 0, 4], [30, 5, 0, 0], [22, 4, 0, 0]];
        for (var d = 0; d < 7; d++)
            for (var p = 0; p < 4; p++)
                if (week[d][p] > 0)
                    db.AddUsage(sid, today.AddDays(d - 6), (Platform)(p + 1), TimeSpan.FromMinutes(week[d][p]));
        var now = DateTimeOffset.Now;
        db.LogEvent(new ActivityEvent(now.AddMinutes(-50), sid, Platform.TikTok, EventKind.Redirected, "msedge"));
        db.LogEvent(new ActivityEvent(now.AddMinutes(-20), sid, Platform.YouTubeShorts, EventKind.Warning, "5 minute(s) left"));
        db.LogEvent(new ActivityEvent(now.AddMinutes(-16), sid, Platform.YouTubeShorts, EventKind.Warning, "1 minute(s) left"));
        db.SetSetting(SettingKeys.AdminPassword, ShortGuard.Core.Security.PasswordHasher.Hash("demo123"));
        Console.WriteLine($"Demo data written to {dbPath} (password: demo123).");
        return 0;
    }
    case "monitor" when args.Length >= 2:
    {
        var sid = SidOf(args[1]);
        db.UpsertUser(new MonitoredUser(sid, args[1], true));
        foreach (var spec in args.Skip(2))
        {
            var (name, value) = (spec.Split('=')[0], spec.Split('=')[1]);
            var platform = Enum.Parse<Platform>(name, ignoreCase: true);
            var limit = value.Equals("unlimited", StringComparison.OrdinalIgnoreCase) ? PlatformLimit.Unlimited(platform)
                      : int.Parse(value) == 0 ? PlatformLimit.Blocked(platform)
                      : PlatformLimit.Minutes(platform, int.Parse(value));
            db.SetLimit(sid, limit);
        }
        Console.WriteLine($"Monitoring {args[1]} ({sid}).");
        Show();
        break;
    }
    case "unmonitor" when args.Length >= 2:
        db.UpsertUser(new MonitoredUser(SidOf(args[1]), args[1], false));
        Show();
        break;
    case "show":
        Show();
        break;
    default:
        Console.WriteLine("Usage: monitor <user> [Platform=minutes ...] | unmonitor <user> | show");
        return 1;
}
return 0;

static string SidOf(string user) =>
    ((SecurityIdentifier)new NTAccount(user).Translate(typeof(SecurityIdentifier))).Value;

void Show()
{
    var engine = new PolicyEngine(db);
    foreach (var u in db.GetUsers())
    {
        Console.WriteLine($"- {u.UserName}: {(u.Monitored ? "MONITORED" : "not monitored")}");
        if (!u.Monitored) continue;
        foreach (var p in Enum.GetValues<Platform>().Where(p => p != Platform.None))
        {
            var s = engine.GetStatus(u.Sid, p);
            Console.WriteLine($"    {p,-15} {s.State,-9} {(s.Remaining is { } r ? $"{r.TotalMinutes:0.0} min left" : "")}");
        }
    }
}
