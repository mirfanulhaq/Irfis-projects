// DEVELOPMENT ONLY. Usage (as administrator):
//   ShortGuard.DevTool monitor <windows-user> [Platform=minutes ...]   minutes: number, 0 = blocked, "unlimited"
//   ShortGuard.DevTool unmonitor <windows-user>
//   ShortGuard.DevTool show
using System.Security.Principal;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

var db = new ShortGuardDatabase(ShortGuardDatabase.DefaultPath);
db.Initialize();

switch (args.FirstOrDefault())
{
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
