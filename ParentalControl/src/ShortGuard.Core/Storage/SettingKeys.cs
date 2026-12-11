namespace ShortGuard.Core.Storage;

/// <summary>Names of the values kept in the settings table.</summary>
public static class SettingKeys
{
    /// <summary>Salted hash of the admin password (see PasswordHasher).</summary>
    public const string AdminPassword = "admin_password";
    /// <summary>Days of history to keep. Default 90.</summary>
    public const string HistoryDays = "history_days";
    /// <summary>"1" (default) = children see the tray icon with their remaining time; "0" = hidden.</summary>
    public const string ShowTrayToChild = "show_tray_to_child";

    public const int DefaultHistoryDays = 90;
}
