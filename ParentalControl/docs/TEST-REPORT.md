# ShortGuard 1.0.0: Test Report

**Test PC:** Windows 11 Pro (build 26300), x64.
Parent account: administrator. Child account: "Test", a Standard account.
**Automated tests:** xUnit, `tests/ShortGuard.Core.Tests`. All pass. They run on every installer build.

Result key: ✅ passed · ⚠️ passed with a limitation · ⏳ pending · ➖ not tested on this PC.

## 1. Requirement-by-requirement results
| Req | Requirement (short) | How it was tested | Result |
|---|---|---|---|
| FR-1 | Dashboard needs the admin password | Automated (`AdminServiceTests`). Live by the parent. | ✅ |
| FR-2 | Password set at first launch, stored only as a hash | Automated (`PasswordHasherTests`: salted, not readable, damaged hash never matches). Live first-launch setup. | ✅ |
| FR-3 | Change password needs the old one | Automated. Live in Settings. | ✅ |
| FR-4 | Uninstall needs Windows admin rights | Installer built with `PrivilegesRequired=admin`. UAC prompt seen live. | ✅ |
| FR-5 | A child can't stop monitoring | Service runs as LocalSystem (checked with `sc qc`). A non-admin stop of the service is denied (live). Monitor restarts after being killed. | ⏳ restart-after-kill pending live check |
| FR-6/7/8 | Per Windows account, listed in the dashboard, settings per account | Automated (`AdminServiceTests`, `LocalAccountsTests` on the real PC). Live: mirfa and Test listed. | ✅ |
| FR-9 | Edge, Chrome, Firefox, Opera (+ Opera GX, Brave, Vivaldi) | Edge: live, full cycle. Firefox: URL reading checked with BrowserProbe; live limit check pending. Opera: pending. Chrome, Brave, Vivaldi: not installed on the test PC; they use the same Chromium address-bar method as Edge. | ⏳ / ➖ |
| FR-10 | URL read without an extension | Live (BrowserProbe, then the monitor) | ✅ |
| FR-11/12 | Only short-video pages counted | Automated (`UrlClassifierTests`, 33 URL cases; `Normal_pages_are_not_reported`). Live on YouTube and Instagram. | ✅ |
| FR-13 | Daily limit per platform per user | Automated. Live: Shorts 6 → 10 min, Reels 2, TikTok blocked, Dailymotion 2. | ✅ |
| FR-14 | Warnings at 5 and 1 minutes | Automated. Live: both warnings logged on 11 Dec (9:46 pm, 9:50 pm). | ✅ |
| FR-15/16 | Redirect at the limit, and again on every retry | Automated (`Full_simulation_six_minute_limit`). Live: YouTube Shorts and TikTok redirected in Edge. | ✅ |
| FR-17 | Reset at 12:00 AM | Automated (`Usage_day_changes_at_midnight`, `Limit_resets_at_midnight`), using a simulated clock rather than changing the PC's clock. | ✅ |
| FR-18/19/20 | Today's usage, 7-day chart, redirect log | Automated (`AdminServiceTests`). Live on the Overview and Reports pages. | ✅ |
| FR-21/22 | Setup.exe wizard installs the service and a Start-menu shortcut | Live install by the parent on a clean PC. Checked: service Automatic, LocalSystem, restart-on-failure ×3; Apps entry 1.0.0; Start-menu shortcut. | ✅ |
| FR-23 | Uninstall, keep or delete history | Uninstaller asks, and keeps data by default | ⏳ optional live check |
| FR-24 | Live "Protection active" status | The service answered `ping` from a non-admin process. Automated: client returns "unreachable" when the service is down. | ✅ |
| NFR-1 | Professional Windows 11 look | Fluent theme. Parent approved the mock-up and the live screens. | ✅ |
| NFR-2 | < 1% CPU, < 60 MB RAM | Measured on the monitor process during a live session | ⏳ pending |
| NFR-3 | Windows 10 22H2 and 11, 64-bit | Windows 11 tested. Windows 10 not available. | ⚠️ Win 10 untested |
| NFR-4 | Offline, no data leaves the PC | The code makes no network calls. The pipe denies NETWORK logons. | ✅ |
| NFR-5 | Data survives reboots and crashes | Every report (at most 15 s) is written straight to SQLite (WAL). Automated `Data_survives_reopening_the_database`. | ✅ |

## 2. Security checks
| Check | Result |
|---|---|
| Child cannot read or modify `C:\ProgramData\ShortGuard` | ✅ Access denied to a non-admin |
| Child cannot stop the ShortGuard service | ✅ Access denied |
| Child cannot run a fake service that says "unlimited" | ✅ The monitor only trusts a session-0 server (automated test) |
| Child cannot claim to be another user over the pipe | ✅ Identity comes from the client process token, not the message |
| Password guessing | ✅ Lockout after 5 tries, growing to 15 min (automated test) |
| Long sleep or clock jump adds huge time | ✅ Capped at 15 s per report (automated test) |
| Child cannot open the dashboard | ✅ Requires the UAC admin prompt |

## 3. Defects found and fixed during testing
| # | Found | Problem | Fix |
|---|---|---|---|
| 1 | Proof of concept | URL lost when Edge's "Translate" popup was in front | Use the popup's owner window, with a fallback to the last main window |
| 2 | First live test | Tray stuck on "Checking your time", and Shorts not limited: a date overflow crashed every tick | Rewrote the loop as a testable `MonitorEngine` and added a regression test |
| 3 | Dashboard review | Text cut off in Settings, wrong progress-bar colour, blurry logo, "minute(s)" wording | Layout, colour, PNG logo, proper plurals |
| 4 | Final review | "Protection active" was fixed text, so it would still show if the service had stopped | Now checks the service every 10 s and shows a red warning if it isn't running |

## 4. Known limitations (accepted)
See REQUIREMENTS.md section 5:
- reels or shorts inside a feed are not counted
- Store apps are not covered
- children need Standard accounts
- the installer is unsigned ("Windows protected your PC")
- rare browsers are not monitored
