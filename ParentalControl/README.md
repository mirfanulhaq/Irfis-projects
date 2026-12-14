# ShortGuard: short-video time limits for Windows

ShortGuard is a Windows parental-control app. It limits how long each child spends on
**YouTube Shorts, Instagram Reels, TikTok and Dailymotion** in their web browser.
Normal browsing of those sites keeps working.

- Daily limits per child (one Windows account each) and per platform: *Blocked*, 5 minutes to 3 hours, any custom number of minutes, or *Unlimited*.
- Warnings 5 minutes and 1 minute before the limit. When time is up, the browser goes back to the site's home page.
- Works in Edge, Chrome, Firefox and Opera, plus Opera GX, Brave and Vivaldi. No browser extension needed.
- A password-protected admin dashboard with overview, 7-day reports and "15 extra minutes".
- Limits reset at midnight. Runs as a Windows service the child can't stop. Fully offline.
- A standard Windows installer (Inno Setup).

> Built with an AI coding assistant, following a full development lifecycle:
> requirements → design → proof of concept → build → test → release.

## Documents
| Document | For |
|---|---|
| [docs/USER-GUIDE.md](docs/USER-GUIDE.md) | Parents: install, set limits, reset the password, uninstall |
| [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) | What the app must do, known limitations, decisions |
| [docs/TEST-REPORT.md](docs/TEST-REPORT.md) | How each requirement was tested, and the results |
| [docs/TECHNICAL-NOTES.md](docs/TECHNICAL-NOTES.md) | Developers: architecture, security design, building, extending |
| [docs/dashboard-mockup.html](docs/dashboard-mockup.html) | The approved design mock-up |

## Build
Requires Windows 10/11 x64, the [.NET 10 SDK](https://dotnet.microsoft.com/) and [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
# → artifacts\installer\ShortGuard-Setup-1.1.0.exe
```

## Project layout
```
src/ShortGuard.Core        shared logic: URL detection, limits, storage, security, pipe protocol
src/ShortGuard.Service     Windows service (SYSTEM): rules, data, starts the monitor in each session
src/ShortGuard.Monitor     per-user background app: reads the browser URL, redirects, tray icon
src/ShortGuard.Dashboard   admin dashboard (WPF)
tests/                     automated tests (xUnit)
installer/                 Inno Setup script
tools/, poc/, scripts/     developer tools (not shipped)
```
