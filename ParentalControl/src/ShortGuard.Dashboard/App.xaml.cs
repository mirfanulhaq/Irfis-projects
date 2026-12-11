using System.IO;
using System.Security.Principal;
using System.Windows;
using ShortGuard.Core.Admin;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;
using ShortGuard.Dashboard.ViewModels;

namespace ShortGuard.Dashboard;

/// <summary>
/// The ShortGuard admin dashboard.
/// Normal use: opened by an administrator (Windows asks for permission), works on the real data.
/// Developer use: "--dev" works on a separate test database and may skip straight to a page.
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"Something went wrong:\n\n{args.Exception.Message}", "ShortGuard",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var dev = e.Args.Contains("--dev");
        string dbPath;
        if (dev)
        {
            dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ShortGuard-dev", "dashboard-dev.db");
        }
        else
        {
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            {
                MessageBox.Show("The ShortGuard dashboard can only be opened by a Windows administrator.",
                    "ShortGuard", MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown();
                return;
            }
            dbPath = ShortGuardDatabase.DefaultPath;
            FolderSecurity.ProtectDataFolder(Path.GetDirectoryName(dbPath)!);
        }

        var db = new ShortGuardDatabase(dbPath);
        db.Initialize();
        var admin = new AdminService(db, new PolicyEngine(db), new LocalAccounts());

        var main = new MainViewModel(admin, devMode: dev);
        if (dev)
        {
            // Developer shortcut for screenshots: --dev --page users
            var i = Array.IndexOf(e.Args, "--page");
            if (i >= 0 && i + 1 < e.Args.Length)
                main.DevOpenPage(e.Args[i + 1]);
        }

        MainWindow = new MainWindow { DataContext = main };
        MainWindow.Show();

        // Developer shortcut: --dev --snapshot file.png draws the window into an image and exits.
        var s = Array.IndexOf(e.Args, "--snapshot");
        if (dev && s >= 0 && s + 1 < e.Args.Length)
            SaveSnapshotAndExit(e.Args[s + 1]);
    }

    private void SaveSnapshotAndExit(string file)
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var root = (FrameworkElement)MainWindow.Content;
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var bg = new System.Windows.Shapes.Rectangle { Width = root.ActualWidth, Height = root.ActualHeight, Fill = MainWindow.Background };
            bg.Measure(new Size(root.ActualWidth, root.ActualHeight));
            bg.Arrange(new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            bmp.Render(bg);
            bmp.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var stream = File.Create(file))
                encoder.Save(stream);
            Shutdown();
        };
        timer.Start();
    }
}
