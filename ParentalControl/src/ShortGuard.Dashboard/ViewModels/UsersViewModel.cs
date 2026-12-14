using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShortGuard.Core.Admin;
using ShortGuard.Core.Detection;

namespace ShortGuard.Dashboard.ViewModels;

public sealed partial class UsersViewModel(AdminService admin) : PageViewModel
{
    public override string Title => "Users & limits";
    public override string Icon => "";

    public ObservableCollection<UserEditViewModel> Users { get; } = [];

    [ObservableProperty]
    private UserEditViewModel? _selected;

    public override void Refresh()
    {
        var keep = Selected?.Sid;
        Users.Clear();
        foreach (var u in admin.GetUsers())
            Users.Add(new UserEditViewModel(admin, u, Refresh));

        // Default to the first monitored non-admin account (most likely a child).
        Selected = Users.FirstOrDefault(u => u.Sid == keep)
                   ?? Users.FirstOrDefault(u => u.Monitored)
                   ?? Users.FirstOrDefault(u => !u.IsAdmin)
                   ?? Users.FirstOrDefault();
    }
}

public sealed partial class UserEditViewModel : ObservableObject
{
    private readonly AdminService _admin;
    private readonly Action _reload;

    public UserEditViewModel(AdminService admin, UserOverview user, Action reload)
    {
        _admin = admin;
        _reload = reload;
        Sid = user.Sid;
        Name = user.Name;
        IsAdmin = user.IsAdmin;
        _monitored = user.Monitored;
        BonusToday = user.BonusToday;
        Rows = user.Platforms.Select(p => new PlatformRowViewModel(p)).ToList();
    }

    public string Sid { get; }
    public string Name { get; }
    public string Initials => PlatformLook.Initials(Name);
    public bool IsAdmin { get; }
    public string AccountType => IsAdmin ? "Administrator account" : "Standard account";
    public string ChipLabel => IsAdmin ? $"{Name} (admin)" : Name;
    public TimeSpan BonusToday { get; }
    public string BonusText => BonusToday > TimeSpan.Zero ? $"Extra time given today: {PlatformLook.Minutes(BonusToday)}" : "";
    public IReadOnlyList<PlatformRowViewModel> Rows { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAdminWarning))]
    private bool _monitored;

    public bool ShowAdminWarning => IsAdmin && Monitored;

    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _isDirty;

    partial void OnMonitoredChanged(bool value) => IsDirty = true;

    [ObservableProperty] private string? _error;

    [RelayCommand]
    private void Save()
    {
        Message = null;
        Error = null;
        var limits = new List<ShortGuard.Core.Policy.PlatformLimit>();
        foreach (var row in Rows)
        {
            if (!row.TryGetLimit(out var limit, out var error))
            {
                Error = $"{row.Name}: {error}";
                return;
            }
            limits.Add(limit);
        }
        _admin.SaveUser(Sid, Name, Monitored, limits);
        IsDirty = false;
        Message = Monitored
            ? $"Saved. {Name}'s new limits apply within a few seconds."
            : $"Saved. {Name} is not monitored.";
    }

    [RelayCommand]
    private void GiveExtraTime()
    {
        _admin.GrantBonus(Sid, 15);
        _reload();
    }
}

public sealed partial class PlatformRowViewModel : ObservableObject
{
    public PlatformRowViewModel(PlatformUsage usage)
    {
        Platform = usage.Platform;
        var current = LimitOption.From(usage.Limit);
        Options = LimitOption.Standard;
        if (Options.Contains(current))
        {
            _selected = current;
        }
        else
        {
            // A limit that is not in the list (e.g. 25 minutes) is shown as "Custom…" with its number.
            _selected = LimitOption.Custom;
            _customMinutes = current.Minutes?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "";
        }
        UsedText = usage.UsedToday > TimeSpan.Zero ? PlatformLook.Minutes(usage.UsedToday) : "—";
    }

    public Platform Platform { get; }
    public string Name => PlatformLook.NameFor(Platform);
    public Brush Brush => PlatformLook.BrushFor(Platform);
    public IReadOnlyList<LimitOption> Options { get; }
    public string UsedText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustom))]
    private LimitOption _selected;

    /// <summary>The minutes typed in the box shown when "Custom…" is chosen.</summary>
    [ObservableProperty]
    private string _customMinutes = "";

    public bool IsCustom => Selected.IsCustom;

    public bool TryGetLimit(out ShortGuard.Core.Policy.PlatformLimit limit, out string? error)
    {
        limit = Selected.ToLimit(Platform);
        error = null;
        if (!Selected.IsCustom)
            return true;

        if (!int.TryParse(CustomMinutes.Trim(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.CurrentCulture, out var minutes))
        {
            error = $"type the number of minutes for the custom limit (1 to {ShortGuard.Core.Policy.LimitRules.MaxDailyMinutes}).";
            return false;
        }
        if (ShortGuard.Core.Policy.LimitRules.ValidateMinutes(minutes) is { } invalid)
        {
            error = invalid;
            return false;
        }
        limit = ShortGuard.Core.Policy.PlatformLimit.Minutes(Platform, minutes);
        return true;
    }
}
