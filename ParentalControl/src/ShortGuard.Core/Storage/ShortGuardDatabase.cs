using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;

namespace ShortGuard.Core.Storage;

public enum EventKind
{
    Warning,
    LimitReached,
    Redirected,
    BonusGranted,
}

public sealed record ActivityEvent(DateTimeOffset Time, string Sid, Platform Platform, EventKind Kind, string? Detail);

public sealed record DailyUsage(DateOnly Day, Platform Platform, TimeSpan Watched);

/// <summary>
/// All saved data: settings, users, limits, daily usage and the activity log.
/// Stored in a single SQLite file (by default C:\ProgramData\ShortGuard\shortguard.db).
/// Safe to use from several threads: every call opens its own short-lived connection.
/// </summary>
public sealed class ShortGuardDatabase
{
    public const int SchemaVersion = 1;
    private readonly string _connectionString;

    public ShortGuardDatabase(string filePath)
    {
        FilePath = filePath;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = filePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 10, // seconds to wait if another connection is writing
        }.ToString();
    }

    public string FilePath { get; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ShortGuard", "shortguard.db");

    /// <summary>Creates the file and tables if they do not exist yet.</summary>
    public void Initialize()
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        using var c = Open();
        Execute(c, "PRAGMA journal_mode=WAL;"); // survives crashes, allows reading while writing
        Execute(c, """
            CREATE TABLE IF NOT EXISTS settings (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS users (
                sid       TEXT PRIMARY KEY,
                name      TEXT NOT NULL,
                monitored INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS limits (
                sid           TEXT NOT NULL,
                platform      INTEGER NOT NULL,
                allowed       INTEGER NOT NULL,
                daily_minutes INTEGER NULL,
                PRIMARY KEY (sid, platform));
            CREATE TABLE IF NOT EXISTS usage (
                sid      TEXT NOT NULL,
                day      TEXT NOT NULL,
                platform INTEGER NOT NULL,
                ms       INTEGER NOT NULL,
                PRIMARY KEY (sid, day, platform));
            CREATE TABLE IF NOT EXISTS bonus (
                sid     TEXT NOT NULL,
                day     TEXT NOT NULL,
                minutes INTEGER NOT NULL,
                PRIMARY KEY (sid, day));
            CREATE TABLE IF NOT EXISTS events (
                id       INTEGER PRIMARY KEY AUTOINCREMENT,
                time     TEXT NOT NULL,
                sid      TEXT NOT NULL,
                platform INTEGER NOT NULL,
                kind     TEXT NOT NULL,
                detail   TEXT NULL);
            CREATE INDEX IF NOT EXISTS ix_events_time ON events(time);
            """);
        Execute(c, "INSERT OR IGNORE INTO settings(key, value) VALUES ('schema_version', $v);",
            ("$v", SchemaVersion.ToString(CultureInfo.InvariantCulture)));
    }

    // ---------- Settings ----------

    public string? GetSetting(string key)
    {
        using var c = Open();
        return Scalar(c, "SELECT value FROM settings WHERE key = $k;", ("$k", key)) as string;
    }

    public void SetSetting(string key, string value)
    {
        using var c = Open();
        Execute(c, "INSERT INTO settings(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value;",
            ("$k", key), ("$v", value));
    }

    // ---------- Users ----------

    public void UpsertUser(MonitoredUser user)
    {
        using var c = Open();
        Execute(c, """
            INSERT INTO users(sid, name, monitored) VALUES ($s, $n, $m)
            ON CONFLICT(sid) DO UPDATE SET name = excluded.name, monitored = excluded.monitored;
            """, ("$s", user.Sid), ("$n", user.UserName), ("$m", user.Monitored ? 1 : 0));
    }

    /// <summary>
    /// Records a Windows account the first time it is seen (not monitored by default)
    /// and keeps its name up to date. Never changes the monitored setting.
    /// </summary>
    public void EnsureUser(string sid, string userName)
    {
        using var c = Open();
        Execute(c, """
            INSERT INTO users(sid, name, monitored) VALUES ($s, $n, 0)
            ON CONFLICT(sid) DO UPDATE SET name = excluded.name;
            """, ("$s", sid), ("$n", userName));
    }

    public MonitoredUser? GetUser(string sid)
    {
        using var c = Open();
        using var cmd = Command(c, "SELECT sid, name, monitored FROM users WHERE sid = $s;", ("$s", sid));
        using var r = cmd.ExecuteReader();
        return r.Read() ? new MonitoredUser(r.GetString(0), r.GetString(1), r.GetInt64(2) != 0) : null;
    }

    public IReadOnlyList<MonitoredUser> GetUsers()
    {
        using var c = Open();
        using var cmd = Command(c, "SELECT sid, name, monitored FROM users ORDER BY name COLLATE NOCASE;");
        using var r = cmd.ExecuteReader();
        var list = new List<MonitoredUser>();
        while (r.Read())
            list.Add(new MonitoredUser(r.GetString(0), r.GetString(1), r.GetInt64(2) != 0));
        return list;
    }

    // ---------- Limits ----------

    public void SetLimit(string sid, PlatformLimit limit)
    {
        using var c = Open();
        Execute(c, """
            INSERT INTO limits(sid, platform, allowed, daily_minutes) VALUES ($s, $p, $a, $d)
            ON CONFLICT(sid, platform) DO UPDATE SET allowed = excluded.allowed, daily_minutes = excluded.daily_minutes;
            """, ("$s", sid), ("$p", (int)limit.Platform), ("$a", limit.Allowed ? 1 : 0),
            ("$d", limit.DailyMinutes is int m ? m : DBNull.Value));
    }

    public IReadOnlyDictionary<Platform, PlatformLimit> GetLimits(string sid)
    {
        using var c = Open();
        using var cmd = Command(c, "SELECT platform, allowed, daily_minutes FROM limits WHERE sid = $s;", ("$s", sid));
        using var r = cmd.ExecuteReader();
        var result = new Dictionary<Platform, PlatformLimit>();
        while (r.Read())
        {
            var p = (Platform)r.GetInt32(0);
            result[p] = new PlatformLimit(p, r.GetInt64(1) != 0, r.IsDBNull(2) ? null : r.GetInt32(2));
        }
        return result;
    }

    // ---------- Usage ----------

    public void AddUsage(string sid, DateOnly day, Platform platform, TimeSpan watched)
    {
        using var c = Open();
        Execute(c, """
            INSERT INTO usage(sid, day, platform, ms) VALUES ($s, $d, $p, $ms)
            ON CONFLICT(sid, day, platform) DO UPDATE SET ms = ms + excluded.ms;
            """, ("$s", sid), ("$d", DayKey(day)), ("$p", (int)platform), ("$ms", (long)watched.TotalMilliseconds));
    }

    public TimeSpan GetUsage(string sid, DateOnly day, Platform platform)
    {
        using var c = Open();
        var v = Scalar(c, "SELECT ms FROM usage WHERE sid = $s AND day = $d AND platform = $p;",
            ("$s", sid), ("$d", DayKey(day)), ("$p", (int)platform));
        return v is long ms ? TimeSpan.FromMilliseconds(ms) : TimeSpan.Zero;
    }

    /// <summary>Usage per day and platform, from <paramref name="from"/> to <paramref name="to"/> inclusive.</summary>
    public IReadOnlyList<DailyUsage> GetUsageRange(string sid, DateOnly from, DateOnly to)
    {
        using var c = Open();
        using var cmd = Command(c, """
            SELECT day, platform, ms FROM usage
            WHERE sid = $s AND day >= $f AND day <= $t ORDER BY day, platform;
            """, ("$s", sid), ("$f", DayKey(from)), ("$t", DayKey(to)));
        using var r = cmd.ExecuteReader();
        var list = new List<DailyUsage>();
        while (r.Read())
            list.Add(new DailyUsage(ParseDay(r.GetString(0)), (Platform)r.GetInt32(1), TimeSpan.FromMilliseconds(r.GetInt64(2))));
        return list;
    }

    // ---------- Bonus time ----------

    public void AddBonus(string sid, DateOnly day, int minutes)
    {
        using var c = Open();
        Execute(c, """
            INSERT INTO bonus(sid, day, minutes) VALUES ($s, $d, $m)
            ON CONFLICT(sid, day) DO UPDATE SET minutes = minutes + excluded.minutes;
            """, ("$s", sid), ("$d", DayKey(day)), ("$m", minutes));
    }

    public TimeSpan GetBonus(string sid, DateOnly day)
    {
        using var c = Open();
        var v = Scalar(c, "SELECT minutes FROM bonus WHERE sid = $s AND day = $d;", ("$s", sid), ("$d", DayKey(day)));
        return v is long m ? TimeSpan.FromMinutes(m) : TimeSpan.Zero;
    }

    // ---------- Activity log ----------

    public void LogEvent(ActivityEvent e)
    {
        using var c = Open();
        Execute(c, "INSERT INTO events(time, sid, platform, kind, detail) VALUES ($t, $s, $p, $k, $d);",
            ("$t", e.Time.ToString("o", CultureInfo.InvariantCulture)), ("$s", e.Sid), ("$p", (int)e.Platform),
            ("$k", e.Kind.ToString()), ("$d", (object?)e.Detail ?? DBNull.Value));
    }

    /// <summary>Most recent events first. Pass a SID to see only that user's events.</summary>
    public IReadOnlyList<ActivityEvent> GetRecentEvents(int count, string? sid = null)
    {
        using var c = Open();
        using var cmd = Command(c, """
            SELECT time, sid, platform, kind, detail FROM events
            WHERE $s IS NULL OR sid = $s ORDER BY id DESC LIMIT $n;
            """, ("$s", (object?)sid ?? DBNull.Value), ("$n", count));
        using var r = cmd.ExecuteReader();
        var list = new List<ActivityEvent>();
        while (r.Read())
        {
            list.Add(new ActivityEvent(
                DateTimeOffset.Parse(r.GetString(0), CultureInfo.InvariantCulture),
                r.GetString(1), (Platform)r.GetInt32(2),
                Enum.Parse<EventKind>(r.GetString(3)),
                r.IsDBNull(4) ? null : r.GetString(4)));
        }
        return list;
    }

    // ---------- Housekeeping ----------

    /// <summary>Deletes usage, bonus and events older than <paramref name="keepFrom"/>.</summary>
    public void DeleteHistoryBefore(DateOnly keepFrom)
    {
        using var c = Open();
        var key = DayKey(keepFrom);
        Execute(c, "DELETE FROM usage WHERE day < $d;", ("$d", key));
        Execute(c, "DELETE FROM bonus WHERE day < $d;", ("$d", key));
        // Event times are ISO-8601 strings, which sort the same way as dates.
        Execute(c, "DELETE FROM events WHERE time < $d;", ("$d", key));
    }

    // ---------- Helpers ----------

    private static string DayKey(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly ParseDay(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        return c;
    }

    private static SqliteCommand Command(SqliteConnection c, string sql, params (string Name, object Value)[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }

    private static void Execute(SqliteConnection c, string sql, params (string, object)[] args)
    {
        using var cmd = Command(c, sql, args);
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection c, string sql, params (string, object)[] args)
    {
        using var cmd = Command(c, sql, args);
        return cmd.ExecuteScalar();
    }
}
