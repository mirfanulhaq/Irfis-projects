using CommunityToolkit.Mvvm.ComponentModel;
using ShortGuard.Core.Admin;

namespace ShortGuard.Dashboard.ViewModels;

/// <summary>Decides which screen is shown: first-time setup, login, or the dashboard itself.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private object _current;

    public MainViewModel(AdminService admin, bool devMode)
    {
        Admin = admin;
        DevMode = devMode;
        _current = admin.IsPasswordSet ? new LoginViewModel(this) : new SetupViewModel(this);
    }

    public AdminService Admin { get; }
    public bool DevMode { get; }
    public string WindowTitle => DevMode ? "ShortGuard — Parental Control  [DEVELOPER TEST DATA]" : "ShortGuard — Parental Control";

    public void Unlock() => Current = new ShellViewModel(Admin);

    /// <summary>Forgotten password: clear it and show the "create a password" screen again.</summary>
    public void ResetPassword()
    {
        Admin.ResetPassword();
        Current = new SetupViewModel(this);
    }

    /// <summary>Developer mode only (separate test database): open a page without logging in.</summary>
    public void DevOpenPage(string page)
    {
        if (!DevMode) return;
        var shell = new ShellViewModel(Admin);
        shell.Select(page);
        Current = shell;
    }
}

public sealed partial class SetupViewModel(MainViewModel main) : ObservableObject
{
    [ObservableProperty]
    private string? _error;

    public void Create(string password, string confirm)
    {
        Error = main.Admin.SetInitialPassword(password, confirm);
        if (Error is null)
            main.Unlock();
    }
}

public sealed partial class LoginViewModel(MainViewModel main) : ObservableObject
{
    [ObservableProperty]
    private string? _error;

    public void Login(string password)
    {
        switch (main.Admin.TryLogin(password))
        {
            case LoginResult.Ok:
                main.Unlock();
                break;
            case LoginResult.LockedOut:
                Error = $"Too many wrong attempts. Please wait {Math.Ceiling(main.Admin.LockoutRemaining.TotalSeconds)} seconds.";
                break;
            default:
                Error = "That password is not correct.";
                break;
        }
    }

    public void ResetPassword() => main.ResetPassword();
}
