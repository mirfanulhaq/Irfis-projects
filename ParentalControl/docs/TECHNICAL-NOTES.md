# ShortGuard: Technical Notes

For a developer maintaining or extending ShortGuard. For end-user instructions, see [USER-GUIDE.md](USER-GUIDE.md).

## 1. Architecture

```
 Session 0 (SYSTEM)                         Each monitored user's session
┌──────────────────────────┐   named pipe  ┌─────────────────────────────┐
│ ShortGuard.Service       │◄─────────────►│ ShortGuard.Monitor          │
│  • SQLite DB (ProgramData)│ "ShortGuard.v1"│  • reads browser URL (UIA)  │
│  • PolicyEngine (limits) │  JSON lines   │  • reports time every tick  │
│  • SessionLauncher       │──launches────►│  • redirects when blocked   │
│  • Housekeeping (6 h)    │               │  • tray icon + warnings     │
└──────────────────────────┘               └─────────────────────────────┘
            ▲ same DB file (admin only)
┌──────────────────────────┐
│ ShortGuard.Dashboard     │  WPF, requireAdministrator + app password
└──────────────────────────┘
```

- **The Service** (`src/ShortGuard.Service`) is a .NET worker running as LocalSystem. It owns all rules and data.
  - `SessionLauncher` checks every 3 s and starts the monitor (`CreateProcessAsUser`) in each active session whose user is monitored.
  - `PipeHost` answers monitor requests.
  - `Housekeeping` deletes history older than the configured retention.
  - The service's recovery settings make Windows restart it 5 s after a crash.
- **The Monitor** (`src/ShortGuard.Monitor`) has no rules of its own. Once per second, `MonitorEngine` reads the foreground browser's address bar:
  - If the URL is a short-video page, it reports the elapsed time (`report`). The service answers with the state.
  - If the answer is *blocked*, it navigates the tab to `UrlClassifier.HomeUrl` and shows a notice.
  - It exits after the service twice says "not monitored".
  - If a child kills it, `SessionLauncher` starts it again within about 3 s.
- **The Dashboard** (`src/ShortGuard.Dashboard`) is a WPF app built with MVVM (CommunityToolkit.Mvvm) and the .NET 10 Fluent theme.
  - It opens the same SQLite DB directly. Only admins can do that: the folder is ACL-protected.
  - It pings the service every 10 s for the "Protection active" indicator.
- **Core** (`src/ShortGuard.Core`) holds all logic shared by the three programs above. It is fully unit-tested.

## 2. Key design decisions
| Topic | Decision | Reason |
|---|---|---|
| URL detection | Windows UI Automation on the address bar. Firefox: `urlbar-input`. Chromium: first Edit with a ValuePattern. | No browser extension needed, and it works for every common browser. |
| Popups | `GetAncestor(GA_ROOTOWNER)` plus the last main window per process | Translation and permission popups would otherwise hide the URL. |
| Redirect | `ValuePattern.SetValue` plus Enter | Works without an extension. Only the current tab changes. |
| Who is asking | `GetNamedPipeClientProcessId` → process token → SID | Children cannot pretend to be someone else, and no impersonation is needed. |
| Fake service | The client requires the pipe server to be in session 0 | Stops a child from running a fake "unlimited" server. |
| Pipe ACL | Authenticated Users read/write; NETWORK denied; `FirstPipeInstance` | Local only, and the pipe name cannot be squatted. |
| Data folder | `C:\ProgramData\ShortGuard`, SYSTEM and Administrators only (`FolderSecurity`) | Children cannot read or edit the DB. |
| Password | PBKDF2-SHA256, 600,000 iterations, salted, constant-time compare. Lockout after 5 failures, 30 s doubling up to 15 min. | Current OWASP guidance. |
| Forgot password | "Forgot password?" on the login screen clears the hash. Limits are kept. | The dashboard is already behind UAC, so only a Windows admin gets there. |
| Time accounting | Each report is capped at 15 s. Nothing is counted while blocked. The day is the local date, so it resets at midnight. | Sleep or resume cannot add huge chunks of time. |
| Packaging | Self-contained win-x64 publish | The target PC needs no .NET runtime. |

## 3. Data
SQLite (WAL) at `%ProgramData%\ShortGuard\shortguard.db`. Schema in `Storage/ShortGuardDatabase.cs`:

| Table | Contents |
|---|---|
| `settings` | Key/value pairs: `admin_password` hash, `history_days`, `show_tray_to_child` |
| `users` | Windows SID, name, monitored flag |
| `limits` | SID, platform, allowed flag, daily minutes (null means unlimited) |
| `usage` | SID, day, platform, milliseconds watched |
| `bonus` | SID, day, extra minutes |
| `events` | Time, SID, platform, kind (Warning, LimitReached, Redirected, BonusGranted), detail |

Platform numbers are stored in the DB. **Never renumber `Platform`.**

Monitor log: `%LOCALAPPDATA%\ShortGuard\monitor.log` for each user, rolled over at 512 KB.

## 4. Pipe protocol
One JSON object per line, at most 4096 characters. Requests use `{"op": ..., "platform": ..., "ms": ..., "browser": ...}`.

| Op | Meaning |
|---|---|
| `ping` | Health check, used by the dashboard |
| `status` | Status for one platform |
| `report` | Add `ms` of viewing; returns state and any warning |
| `redirected` | Log a redirect event |
| `summary` | All platforms plus the tray visibility, for the tray tooltip |

## 5. Building
Requirements: .NET 10 SDK and Inno Setup 6.

```powershell
dotnet test tests\ShortGuard.Core.Tests          # unit + integration tests
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
# → artifacts\installer\ShortGuard-Setup-<version>.exe
```

`build-installer.ps1` does three things:
1. Runs the tests.
2. Publishes Service, Monitor and Dashboard self-contained into `artifacts\publish`.
3. Compiles `installer\ShortGuard.iss`.

**To release a new version:** raise `<Version>` in `Directory.Build.props`, then run the script.
Installing over an existing copy upgrades it: the service is stopped, the files are replaced, and the service is reconfigured and started. Data is kept.

### Developer tools (not shipped)
| Tool | Use |
|---|---|
| `dotnet run --project src\ShortGuard.Dashboard -- --dev` | Dashboard on a separate dev DB in `%LOCALAPPDATA%\ShortGuard-dev`, without admin rights. Add `--page users` to open a page, and `--snapshot file.png` to render a page to an image and exit. |
| `tools\ShortGuard.DevTool` | `seed-demo`, `monitor <user> [Platform=min]`, `unmonitor`, `show`. Edits the real DB, so run it elevated. |
| `poc\BrowserProbe` | Shows what URL ShortGuard reads from each browser. Useful when a browser update changes its address bar. |
| `scripts\dev-install-service.ps1` / `dev-uninstall-service.ps1` | Install or remove a local build without the installer (elevated). The uninstall script wipes all data. |

## 6. Adding a platform
1. Add a value to the end of `Platform` and give it a `Classify` rule, a `HomeUrl` and a `DisplayName` in `UrlClassifier`.
2. Add a colour in `PlatformLook.BrushFor` in the Dashboard.
3. Add `UrlClassifierTests` cases.

Everything else, such as the limits UI, reports and tray, picks it up automatically.

## 7. Adding a browser
Add its process name to `BrowserUrlReader.SupportedBrowsers`, then check it with `poc\BrowserProbe`.
Chromium-based browsers usually work as they are. Others may need a specific AutomationId.

## 8. Known limitations
See section 5 of [REQUIREMENTS.md](REQUIREMENTS.md) and the test report. Most importantly:
- Reels inside a feed are not detected, because the URL doesn't change.
- Store apps are not covered.
- Children must have Standard accounts.
- The installer is unsigned.
