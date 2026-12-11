using Microsoft.Extensions.Hosting.WindowsServices;
using ShortGuard.Core.Ipc;
using ShortGuard.Core.Policy;
using ShortGuard.Core.Storage;
using ShortGuard.Service;
using FolderSecurity = ShortGuard.Core.Storage.FolderSecurity;

// ShortGuard background service.
//  - Installed as a Windows service, it runs as SYSTEM from Windows start-up.
//  - Started by hand (for development), it runs in a console window with a separate test database
//    and does not launch monitors into other users' sessions.

var runningAsService = WindowsServiceHelpers.IsWindowsService();

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = ServiceInfo.ServiceName);

var dbPath = runningAsService
    ? ShortGuardDatabase.DefaultPath
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShortGuard-dev", "shortguard.db");

if (runningAsService)
    FolderSecurity.ProtectDataFolder(Path.GetDirectoryName(dbPath)!);

var db = new ShortGuardDatabase(dbPath);
db.Initialize();

builder.Services.AddSingleton(db);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PolicyEngine>();
builder.Services.AddSingleton<MonitorRequestHandler>();
builder.Services.AddHostedService<PipeHost>();
builder.Services.AddHostedService<Housekeeping>();
if (runningAsService)
    builder.Services.AddHostedService<SessionLauncher>();

var host = builder.Build();
host.Services.GetRequiredService<ILogger<Program>>().LogInformation(
    "ShortGuard service starting ({Mode}). Database: {Path}",
    runningAsService ? "Windows service" : "console test mode", dbPath);
host.Run();
