using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using ShortGuard.Core.Admin;
using ShortGuard.Core.Ipc;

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

        // Keep the overview and the protection status up to date while the dashboard is open.
        _refresh.Tick += (_, _) =>
        {
            if (Selected is OverviewViewModel) Selected.Refresh();
            _ = CheckProtectionAsync();
        };
        _refresh.Start();
        _ = CheckProtectionAsync();
    }

    /// <summary>True while the background service answers. Starts true to avoid a false alarm on opening.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProtectionText))]
    private bool _protectionActive = true;

    public string ProtectionText => ProtectionActive
        ? "Protection active"
        : "Protection NOT active: restart the PC";

    private async Task CheckProtectionAsync()
    {
        // Asks the background service "are you there?" off the UI thread (it can take a few seconds if not).
        ProtectionActive = await Task.Run(() =>
        {
            using var client = new ShortGuardClient(timeout: TimeSpan.FromSeconds(2));
            return client.TrySend(new MonitorRequest(Ops.Ping))?.Ok == true;
        });
    }

    public IReadOnlyList<PageViewModel> Pages { get; }

    partial void OnSelectedChanged(PageViewModel value) => value?.Refresh();

    public void Select(string title)
    {
        var page = Pages.FirstOrDefault(p => p.Title.StartsWith(title, StringComparison.OrdinalIgnoreCase));
        if (page is not null) Selected = page;
    }
}
