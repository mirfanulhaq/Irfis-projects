using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Ipc;
using ShortGuard.Core.Monitoring;
using ShortGuard.Core.Policy;
using Forms = System.Windows.Forms;

namespace ShortGuard.Monitor;

/// <summary>
/// The ShortGuard icon in the notification area. Hovering shows the time left today;
/// clicking shows it in a pop-up. There is deliberately no "Exit" option.
/// </summary>
internal sealed partial class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Icon _image;
    private string _details = "Checking your time…";

    public TrayIcon()
    {
        _image = CreateShieldIcon();
        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "ShortGuard",
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip(),
        };
        _icon.ContextMenuStrip.Items.Add("Time left today", null, (_, _) => ShowDetails());
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ShowDetails();
        };
    }

    public void Update(MonitorResponse? summary)
    {
        // The parent can choose to hide the icon (Dashboard > Settings).
        _icon.Visible = summary?.ShowTray != false;

        if (summary?.Platforms is null)
        {
            _icon.Text = "ShortGuard";
            _details = "ShortGuard is starting…";
            return;
        }

        var limited = summary.Platforms.Where(p => p.State != AccessState.Unlimited).ToList();
        if (limited.Count == 0)
        {
            _icon.Text = "ShortGuard: no limits today";
            _details = "No short-video limits are set for you.";
            return;
        }

        _details = string.Join(Environment.NewLine, limited.Select(p => $"{UrlClassifier.DisplayName(p.Platform)}: {Describe(p)}"));
        var tip = "ShortGuard – " + string.Join(", ", limited.Select(p => $"{ShortName(p.Platform)} {Compact(p)}"));
        _icon.Text = tip.Length <= 127 ? tip : tip[..127]; // Windows limit for tray tooltips
    }

    private void ShowDetails() => Notice.Show("Your short-video time today", _details, NoticeKind.Info);

    private static string Describe(PlatformStatus p) => p.State switch
    {
        AccessState.Blocked when p.RemainingMs is null or 0 => "no time left today",
        AccessState.Allowed => $"{FormatMinutes(p.RemainingMs)} left",
        _ => "unlimited",
    };

    private static string Compact(PlatformStatus p) => p.State == AccessState.Allowed ? FormatMinutes(p.RemainingMs) : "0m";

    private static string FormatMinutes(long? ms)
    {
        var minutes = (int)Math.Ceiling((ms ?? 0) / 60000.0);
        return minutes >= 60 ? $"{minutes / 60}h {minutes % 60}m" : $"{minutes}m";
    }

    private static string ShortName(Platform p) => p switch
    {
        Platform.YouTubeShorts => "Shorts",
        Platform.InstagramReels => "Reels",
        Platform.TikTok => "TikTok",
        Platform.Dailymotion => "Dailymotion",
        _ => p.ToString(),
    };

    /// <summary>Draws a small blue shield, so no image file is needed.</summary>
    private static Icon CreateShieldIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = new GraphicsPath();
            path.AddLines(new[]
            {
                new PointF(16, 2), new PointF(28, 6), new PointF(28, 15),
                new PointF(16, 30), new PointF(4, 15), new PointF(4, 6),
            });
            path.CloseFigure();
            using var fill = new SolidBrush(Color.FromArgb(0x2F, 0x5B, 0xEA));
            g.FillPath(fill, path);
            using var pen = new Pen(Color.White, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(pen, new[] { new PointF(10, 15), new PointF(14.5f, 19.5f), new PointF(22, 11) });
        }
        var handle = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr handle);
}
