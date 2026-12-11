using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ShortGuard.Core.Admin;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;

namespace ShortGuard.Dashboard.ViewModels;

public sealed record UserTodayRow(string Name, string Initials, string UsedText, double Progress, Brush BarBrush,
    string Status, Brush StatusBrush, Brush StatusBackground);

public sealed record EventRow(string Time, string User, string Platform, Brush PlatformBrush, string Description);

public sealed partial class OverviewViewModel(AdminService admin) : PageViewModel
{
    public override string Title => "Overview";
    public override string Icon => "";

    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _totalToday = "0";
    [ObservableProperty] private int _limitsReached;
    [ObservableProperty] private int _redirectsToday;
    [ObservableProperty] private int _monitoredCount;
    [ObservableProperty] private bool _hasMonitoredUsers;

    public ObservableCollection<UserTodayRow> Users { get; } = [];
    public ObservableCollection<EventRow> Events { get; } = [];

    public override void Refresh()
    {
        var users = admin.GetUsers().Where(u => u.Monitored).ToList();
        MonitoredCount = users.Count;
        HasMonitoredUsers = users.Count > 0;
        Subtitle = $"Today, {DateTime.Now:dddd d MMMM} · {users.Count} user{(users.Count == 1 ? "" : "s")} monitored";
        TotalToday = PlatformLook.Minutes(users.Aggregate(TimeSpan.Zero, (s, u) => s + u.TotalToday));
        LimitsReached = users.Sum(u => u.Platforms.Count(p => p.Limit is { Allowed: true, DailyMinutes: > 0 } && p.Status.IsBlocked));

        Users.Clear();
        foreach (var u in users)
            Users.Add(ToRow(u));

        var events = admin.GetRecentEvents(30);
        RedirectsToday = events.Count(e => e.Kind == EventKind.Redirected && e.Time.LocalDateTime.Date == DateTime.Today);
        Events.Clear();
        foreach (var e in events.Take(12))
        {
            Events.Add(new EventRow(
                e.Time.LocalDateTime.Date == DateTime.Today ? e.Time.LocalDateTime.ToString("h:mm tt") : e.Time.LocalDateTime.ToString("d MMM h:mm tt"),
                e.UserName, PlatformLook.NameFor(e.Platform), PlatformLook.BrushFor(e.Platform), e.Description));
        }
    }

    private static UserTodayRow ToRow(UserOverview u)
    {
        // The bar shows the platform closest to its limit.
        var limited = u.Platforms.Where(p => p.Limit is { Allowed: true, DailyMinutes: > 0 }).ToList();
        var progress = limited.Count == 0 ? 0 : limited.Max(p =>
            Math.Min(1, p.UsedToday.TotalMinutes / (p.Limit!.DailyMinutes!.Value + u.BonusToday.TotalMinutes)));

        var reached = limited.Where(p => p.Status.IsBlocked).Select(p => PlatformLook.NameFor(p.Platform)).ToList();
        var app = (Brush)System.Windows.Application.Current.Resources[reached.Count > 0 ? "Bad" : progress >= 0.75 ? "Warn" : "Ok"];
        var soft = (Brush)System.Windows.Application.Current.Resources[reached.Count > 0 ? "BadSoft" : progress >= 0.75 ? "WarnSoft" : "OkSoft"];
        var status = reached.Count > 0 ? $"Limit reached: {string.Join(", ", reached)}"
                   : progress >= 0.75 ? "Close to a limit"
                   : "Within limits";

        return new UserTodayRow(u.Name, PlatformLook.Initials(u.Name), $"{PlatformLook.Minutes(u.TotalToday)} today",
            progress, app, status, app, soft);
    }
}
