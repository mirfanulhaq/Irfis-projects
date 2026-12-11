using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;

namespace ShortGuard.Monitor;

internal enum NoticeKind { Info, Warning, Blocked }

/// <summary>
/// A small message card in the bottom-right corner of the screen. It never takes keyboard
/// focus (so it does not interrupt typing) and closes itself after a few seconds.
/// </summary>
internal static class Notice
{
    private static Window? _current;

    public static void Show(string title, string message, NoticeKind kind)
    {
        _current?.Close();

        var accent = kind switch
        {
            NoticeKind.Warning => Color.FromRgb(0xD9, 0x8A, 0x00),
            NoticeKind.Blocked => Color.FromRgb(0xD6, 0x45, 0x45),
            _ => Color.FromRgb(0x2F, 0x5B, 0xEA),
        };

        var content = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(10),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xE3, 0xE7, 0xEF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, Opacity = 0.25, ShadowDepth = 3 },
            Child = new DockPanel
            {
                Children =
                {
                    new Border { Width = 6, Background = new SolidColorBrush(accent), CornerRadius = new CornerRadius(10, 0, 0, 10) },
                    new StackPanel
                    {
                        Margin = new Thickness(16, 14, 16, 14),
                        Children =
                        {
                            new TextBlock { Text = "ShortGuard", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85)) },
                            new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 4),
                                            Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x23, 0x33)) },
                            new TextBlock { Text = message, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                                            Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x23, 0x33)) },
                        },
                    },
                },
            },
        };

        var window = new Window
        {
            Width = 360,
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false, // do not steal focus from the browser
            FontFamily = new FontFamily("Segoe UI"),
            Content = new Border { Padding = new Thickness(12), Child = content },
        };

        window.Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            window.Left = area.Right - window.ActualWidth - 8;
            window.Top = area.Bottom - window.ActualHeight - 8;
        };
        window.MouseLeftButtonUp += (_, _) => window.Close();
        window.Closed += (_, _) => { if (_current == window) _current = null; };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(kind == NoticeKind.Blocked ? 10 : 7) };
        timer.Tick += (_, _) => { timer.Stop(); window.Close(); };
        timer.Start();

        _current = window;
        window.Show();
    }
}
