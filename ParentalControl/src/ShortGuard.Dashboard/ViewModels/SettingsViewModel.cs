using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShortGuard.Core.Admin;

namespace ShortGuard.Dashboard.ViewModels;

public sealed record HistoryOption(int Days, string Label);

public sealed partial class SettingsViewModel(AdminService admin) : PageViewModel
{
    public override string Title => "Settings";
    public override string Icon => "";

    public IReadOnlyList<HistoryOption> HistoryOptions { get; } =
    [
        new(30, "30 days"), new(90, "90 days"), new(180, "6 months"), new(365, "1 year"),
    ];

    [ObservableProperty] private HistoryOption? _history;
    [ObservableProperty] private bool _showTray;
    [ObservableProperty] private string? _settingsMessage;
    [ObservableProperty] private string? _passwordError;
    [ObservableProperty] private string? _passwordMessage;

    public override void Refresh()
    {
        History = HistoryOptions.FirstOrDefault(o => o.Days == admin.HistoryDays) ?? HistoryOptions[1];
        ShowTray = admin.ShowTrayToChild;
        SettingsMessage = null;
    }

    [RelayCommand]
    private void SaveSettings()
    {
        if (History is not null) admin.HistoryDays = History.Days;
        admin.ShowTrayToChild = ShowTray;
        SettingsMessage = "Settings saved.";
    }

    /// <returns>True if the password was changed (so the boxes can be cleared).</returns>
    public bool ChangePassword(string current, string newPassword, string confirm)
    {
        PasswordMessage = null;
        PasswordError = admin.ChangePassword(current, newPassword, confirm);
        if (PasswordError is null)
            PasswordMessage = "Password changed.";
        return PasswordError is null;
    }
}
