# Windows QA

A row passes only when someone saw it happen on a real Windows PC. Results: PASS, FAIL (one line on what happened) or NOT RUN.

## W0 checks done without Windows (Linux container)

| Check | Result |
|---|---|
| `dotnet build src/DeskBot.App -c Release` | PASS, 0 warnings |
| `dotnet test tests/DeskBot.Core.Tests -c Release` | PASS, 23/23 |
| Self-contained win-x64 single-file publish | PASS, `DeskBot.exe`, 81,908,092 bytes |
| Known vulnerable packages | None |
| `sk-ant-` / `AIza` patterns in the publish output | None |
| App started | **NOT RUN** |
| macOS tests | **NOT RUN** (no Swift toolchain) |

## W1 checks done without Windows (Linux container)

| Check | Result |
|---|---|
| `dotnet build src/DeskBot.App -c Release` | PASS, 0 warnings |
| `dotnet test tests/DeskBot.Core.Tests -c Release` | PASS, 222/222 |
| Self-contained win-x64 single-file publish | PASS, `DeskBot.exe`, 81,935,514 bytes |
| Key patterns in the publish output | None |
| App started | **NOT RUN** |

W1 changes nothing visible except two fixes: S9 and S17 below.

## Environment record: NOT RUN

Fill in on the Windows PC (PowerShell):

```powershell
winver
dotnet --info        # optional, only for building from source
git --version
claude --version
```

| Item | Value |
|---|---|
| Windows edition and build | |
| Display count, resolution, scaling | |
| Laptop or desktop (battery) | |
| Smart App Control state | |

## Smoke test, W1 build (about 10 minutes): NOT RUN

Start `DeskBot.exe`. If SmartScreen appears: **More info → Run anyway**. If Windows says Smart App Control blocked the app and offers no "Run anyway", stop and record it; do not turn the protection off for this test.

| # | Do | Expect | Result |
|---|---|---|---|
| S1 | Start the app | A black pill with two cyan eyes at the top center within about 5 s; no crash window | NOT RUN |
| S2 | Move the cursor around the screen | Eyes follow it; they grow slightly when the cursor is close | NOT RUN |
| S3 | Click just beside the pill, on the window behind it | The click reaches that window | NOT RUN |
| S4 | Hover over the pill | It widens and shows the time | NOT RUN |
| S5 | Click the pill | `Surprised`, then the Control Center opens with 5 tabs | NOT RUN |
| S6 | Press Esc | It collapses. Type a letter: note whether it reaches the previous app | NOT RUN |
| S7 | Drag the pill away, then near the top center | It follows and snaps into place | NOT RUN |
| S8 | Right-click the tray icon | A menu opens; Mood and Theme change the face | NOT RUN |
| S9 | Press Ctrl+Alt+Space | The Control Center opens; pressing again closes it | NOT RUN |
| S10 | Play a song in Spotify, then a YouTube video in a browser | Music face; the title appears on hover; play/pause works | NOT RUN |
| S11 | Add a reminder 1 minute ahead and wait | An alert bar with Snooze and Done. Press **Done** on the bar | NOT RUN |
| S12 | Play a video in fullscreen, then leave it | The Island hides, then returns | NOT RUN |
| S13 | Maximize a browser | Note how much of the tabs the Island covers (input for decision W-1) | NOT RUN |
| S14 | Task Manager → Windows Explorer → Restart | The tray icon comes back | NOT RUN |
| S15 | Leave it idle for 60 s, read DeskBot's CPU in Task Manager | Record the value. Task Manager shows a share of all cores, so the 2 %-of-one-core budget is not directly comparable | NOT RUN |
| S17 | Add two reminders, 1 and 3 minutes ahead. At the first alert click the robot and finish the reminder in the panel | The second alert still appears | NOT RUN |
| S16 | Tray → Exit | The Island and the icon disappear; no DeskBot process remains | NOT RUN |

**If it fails to start,** send the newest log file from this folder:

```powershell
explorer "$env:LOCALAPPDATA\DeskBot\logs"
```

Logs may contain file paths from error messages; read them before sharing.

## Later phases

Each phase adds its own checklist here when it starts, from its acceptance criteria in `docs/HANDOFF-windows.md` §8.
