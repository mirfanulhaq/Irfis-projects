using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using ShortGuard.Core.Admin;

namespace ShortGuard.Dashboard.ViewModels;

/// <summary>The dashboard after login: left-hand menu and the selected page.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(10) };

    [ObservableProperty]
    private PageViewModel _selected;

    public ShellViewModel(AdminService admin)
    {
        Pages =
        [
            new OverviewViewModel(admin),
            new UsersViewModel(admin),
            new ReportsViewModel(admin),
            new SettingsViewModel(admin),
        ];
        _selected = Pages[0];
        _selected.Refresh();

        // Keep the overview up to date while it is on screen.
        _refresh.Tick += (_, _) =>
        {
            if (Selected is OverviewViewModel) Selected.Refresh();
        };
        _refresh.Start();
    }

    public IReadOnlyList<PageViewModel> Pages { get; }

    partial void OnSelectedChanged(PageViewModel value) => value?.Refresh();

    public void Select(string title)
    {
        var page = Pages.FirstOrDefault(p => p.Title.StartsWith(title, StringComparison.OrdinalIgnoreCase));
        if (page is not null) Selected = page;
    }
}
