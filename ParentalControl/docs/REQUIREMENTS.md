# Parental Control for Windows — Requirements (v1.0)

Product name: **ShortGuard** — version 1.0.0

## 1. Purpose
A Windows application that limits how much time each child spends watching short-form
videos (YouTube Shorts, Instagram Reels, TikTok, Dailymotion) in their web browser,
while leaving normal browsing of those sites untouched.

## 2. Users of the app
| Role | Description |
|---|---|
| Administrator (parent) | Installs the app, sets the admin password, creates rules for each child. |
| Monitored user (child) | A standard (non-admin) Windows account. Never sees settings; only sees notifications. |

## 3. Functional requirements

### 3.1 Access & security
- FR-1  The admin dashboard opens only after entering the administrator password.
- FR-2  The password is set during first launch and stored only as a salted hash (never readable).
- FR-3  The admin can change the password (old password required).
- FR-4  Uninstalling the app requires Windows administrator rights.
- FR-5  Monitoring cannot be stopped from a standard Windows account (service runs as SYSTEM
        and restarts the monitor automatically if it is closed).

### 3.2 User profiles
- FR-6  Each monitored person is identified by their **Windows user profile**.
- FR-7  The dashboard lists all Windows accounts on the PC; the admin enables monitoring per account.
- FR-8  Each account has its own settings (limits per platform, on/off).

### 3.3 Monitoring
- FR-9  Supported browsers: **Microsoft Edge, Google Chrome, Mozilla Firefox, Opera** (required),
        plus the other common browsers: **Opera GX, Brave, Vivaldi** (best effort).
- FR-10 The app reads the URL of the active browser tab (no browser extension).
- FR-11 Time is counted only while a short-video page is the active, foreground tab:

| Platform | URL pattern counted |
|---|---|
| YouTube Shorts | `youtube.com/shorts/…` |
| Instagram Reels | `instagram.com/reels/…`, `instagram.com/reel/…` |
| TikTok | any page on `tiktok.com` |
| Dailymotion | `dailymotion.com/video/…` |

- FR-12 Normal pages of these sites (home, search, regular videos, profiles) are **not** counted.

### 3.4 Limits & enforcement
- FR-13 The admin sets a **daily limit per platform per user** (e.g. Shorts 30 min, TikTok 0 = blocked,
        or "Unlimited"); any custom value from 1 to 1440 minutes can be typed in (v1.1).
- FR-14 A warning notification appears 5 minutes and 1 minute before a limit runs out.
- FR-15 When a limit is reached, the browser is redirected to the site's home page
        (youtube.com, instagram.com, dailymotion.com; TikTok → google.com, as all of TikTok is short videos).
- FR-16 Any further attempt to open that platform's short videos that day is redirected immediately.
- FR-17 All counters reset daily at **12:00 AM** (local PC time).

### 3.5 Reporting
- FR-18 The dashboard shows today's usage per user and per platform.
- FR-19 The dashboard shows a 7-day history chart per user.
- FR-20 Each redirect (block event) is logged with time and platform.

### 3.6 Installation
- FR-21 Delivered as a single `ShortGuard-Setup-<version>.exe` installer with a standard install wizard.
- FR-22 The installer installs the background service, starts it, and adds a Start-menu shortcut
        for the admin dashboard.
- FR-23 Uninstall removes all program files (option to keep or delete usage history).
- FR-24 The dashboard shows whether protection (the background service) is actually running.

## 4. Non-functional requirements
- NFR-1  Professional, modern UI (Windows 11 style, light theme).
- NFR-2  Low resource use: < 1% CPU, < 60 MB RAM while monitoring.
- NFR-3  Works on Windows 10 (22H2) and Windows 11, 64-bit.
- NFR-4  No internet connection needed; no data leaves the PC.
- NFR-5  Usage data survives reboots and crashes (saved at least every 30 seconds).

## 5. Known limitations (agreed)
- L-1  Reels/Shorts that autoplay **inside the main feed** (address bar does not change) are not counted.
- L-2  Monitored children must use **standard** Windows accounts, not administrator accounts.
- L-3  Without a paid code-signing certificate, Windows shows an "Unknown publisher" warning at install.
- L-4  Rare browsers outside the supported list are not monitored.
- L-5  Store apps (TikTok / Instagram apps) are not monitored; only web browsers.

## 6. Decisions log
- D-1  (2026-12-11) Monitor the most common browsers rather than block others (FR-9).
- D-2  (2026-12-11) Limits are set per user and per platform, similar to Microsoft Family.
- D-3  (2026-12-11) Dashboard design mock-up approved (docs/dashboard-mockup.html),
       including the "extra 15 minutes" button and the child's tray icon showing remaining time.
- D-4  (2026-12-11) Dashboard protected by both the Windows administrator prompt (UAC) and the ShortGuard password.
- D-5  (2026-12-11) Installer bundles the .NET runtime (self-contained), so target PCs need nothing else.
- D-6  (2026-12-11) "Forgot password?" resets the ShortGuard password (limits kept); safe because the dashboard is behind UAC.
- D-8  (2026-12-15) v1.1: custom daily limit (1–1440 minutes) in addition to the preset list.
- D-7  (2026-12-12) Added FR-24: dashboard shows a live "Protection active / NOT active" status.

## 7. Technical design summary
| Component | Technology | Role |
|---|---|---|
| ShortGuard Service | C# .NET 10 Windows Service (runs as SYSTEM) | Stores settings & usage (SQLite in ProgramData), enforces daily reset, keeps the monitor alive. |
| ShortGuard Monitor | C# .NET 10, runs in each user's session | Reads the active browser URL via Windows UI Automation, reports time, performs redirects, shows warnings. |
| ShortGuard Dashboard | C# .NET 10 WPF app | Password-protected admin UI. |
| Installer | Inno Setup | Builds `ShortGuard-Setup.exe`. |
