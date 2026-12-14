using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;

namespace ShortGuard.Dashboard.ViewModels;

/// <summary>A page in the left-hand menu.</summary>
public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
    /// <summary>Glyph from the Segoe Fluent Icons font.</summary>
    public abstract string Icon { get; }
    /// <summary>Reloads the page's data from the database.</summary>
    public abstract void Refresh();
}

/// <summary>Colours and names used for each platform throughout the dashboard.</summary>
public static class PlatformLook
{
    public static Brush BrushFor(Platform p) => p switch
    {
        Platform.YouTubeShorts => Frozen(0xE5, 0x39, 0x35),
        Platform.InstagramReels => Frozen(0xC1, 0x35, 0x84),
        Platform.TikTok => Frozen(0x11, 0x11, 0x11),
        Platform.Dailymotion => Frozen(0x00, 0x66, 0xDC),
        _ => Frozen(0x6B, 0x73, 0x85),
    };

    public static string NameFor(Platform p) => p == Platform.None ? "—" : UrlClassifier.DisplayName(p);

    public static string Minutes(TimeSpan t)
    {
        var m = (int)Math.Round(t.TotalMinutes);
        return m >= 60 ? $"{m / 60} h {m % 60} min" : $"{m} min";
    }

    public static string Initials(string name)
    {
        var parts = name.Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant(),
            _ => $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}",
        };
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>One choice in a "daily limit" drop-down.</summary>
public sealed record LimitOption(string Label, bool Allowed, int? Minutes)
{
    public static readonly LimitOption Blocked = new("Blocked", false, null);
    public static readonly LimitOption Unlimited = new("Unlimited", true, null);
    /// <summary>"Custom…": the parent types the number of minutes in a box next to the list.</summary>
    public static readonly LimitOption Custom = new("Custom…", true, null) { IsCustom = true };

    public bool IsCustom { get; init; }

    public static IReadOnlyList<LimitOption> Standard { get; } =
    [
        Blocked,
        .. new[] { 5, 10, 15, 20, 30, 45, 60, 90, 120, 180 }.Select(OfMinutes),
        Unlimited,
        Custom,
    ];

    public static LimitOption OfMinutes(int m) =>
        new(m >= 60 && m % 60 == 0 ? $"{m / 60} hour{(m == 60 ? "" : "s")} a day" : $"{m} minutes a day", true, m);

    public static LimitOption From(PlatformLimit? limit) => limit switch
    {
        null => Unlimited,
        { Allowed: false } => Blocked,
        { DailyMinutes: null } => Unlimited,
        { DailyMinutes: int m } => m == 0 ? Blocked : OfMinutes(m),
    };

    public PlatformLimit ToLimit(Platform p) => new(p, Allowed, Minutes);

    public override string ToString() => Label;
}
