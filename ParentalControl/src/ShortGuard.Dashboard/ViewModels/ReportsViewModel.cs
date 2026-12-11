using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ShortGuard.Core.Admin;
using ShortGuard.Core.Detection;

namespace ShortGuard.Dashboard.ViewModels;

public sealed record BarSegment(double Height, Brush Brush, string Tip);
public sealed record DayBar(string Day, string Total, double Height, IReadOnlyList<BarSegment> Segments);
public sealed record LegendItem(string Name, Brush Brush);

public sealed partial class ReportsViewModel(AdminService admin) : PageViewModel
{
    private const double ChartHeight = 170;

    public override string Title => "Reports";
    public override string Icon => "";

    public ObservableCollection<UserOverview> Users { get; } = [];
    public ObservableCollection<DayBar> Bars { get; } = [];
    public IReadOnlyList<LegendItem> Legend { get; } =
        AdminService.Platforms.Select(p => new LegendItem(PlatformLook.NameFor(p), PlatformLook.BrushFor(p))).ToList();

    [ObservableProperty] private UserOverview? _selected;
    [ObservableProperty] private string _weekTotal = "—";
    [ObservableProperty] private string _dailyAverage = "—";
    [ObservableProperty] private string _topPlatform = "—";
    [ObservableProperty] private bool _hasUsers;

    public override void Refresh()
    {
        var keep = Selected?.Sid;
        Users.Clear();
        foreach (var u in admin.GetUsers().Where(u => u.Monitored))
            Users.Add(u);
        HasUsers = Users.Count > 0;
        Selected = Users.FirstOrDefault(u => u.Sid == keep) ?? Users.FirstOrDefault();
        if (Selected is null)
            Bars.Clear();
    }

    partial void OnSelectedChanged(UserOverview? value)
    {
        Bars.Clear();
        if (value is null) return;

        var week = admin.GetHistory(value.Sid);
        var max = Math.Max(30, week.Max(d => d.Total.TotalMinutes)); // at least a 30-minute scale
        foreach (var day in week)
        {
            var segments = day.Watched.Where(kv => kv.Value > TimeSpan.Zero)
                .Select(kv => new BarSegment(kv.Value.TotalMinutes / max * ChartHeight, PlatformLook.BrushFor(kv.Key),
                    $"{PlatformLook.NameFor(kv.Key)}: {PlatformLook.Minutes(kv.Value)}"))
                .ToList();
            var label = day.Day == DateOnly.FromDateTime(DateTime.Today) ? "Today" : day.Day.ToString("ddd d");
            Bars.Add(new DayBar(label, day.Total > TimeSpan.Zero ? PlatformLook.Minutes(day.Total) : "",
                day.Total.TotalMinutes / max * ChartHeight, segments));
        }

        var total = week.Aggregate(TimeSpan.Zero, (s, d) => s + d.Total);
        WeekTotal = PlatformLook.Minutes(total);
        DailyAverage = PlatformLook.Minutes(total / 7);
        var top = AdminService.Platforms
            .Select(p => (p, week.Aggregate(TimeSpan.Zero, (s, d) => s + d.Watched[p])))
            .OrderByDescending(x => x.Item2).First();
        TopPlatform = top.Item2 > TimeSpan.Zero ? PlatformLook.NameFor(top.p) : "—";
    }
}
