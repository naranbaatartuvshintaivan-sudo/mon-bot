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

## W2 checks done without Windows

Build checks:

| Check | Result |
|---|---|
| Release build and win-x64 single-file publish | PASS, 0 warnings |
| `dotnet test tests/DeskBot.Core.Tests -c Release` | PASS, 251/251 |
| Key patterns in the published exe | None |

Seen in the real exe under **Wine 9 on Linux, not Windows** (stand-in fonts and icons, one virtual display):

| Check | Result |
|---|---|
| Collapsed, hover, expanded, all tabs opened except Music | Seen |
| SmartDodge tucks under a maximized or overlapping window, returns at the top edge | Seen |
| Hides for a borderless window that fills the screen, then returns | Seen |
| Ctrl+Alt+Space, Esc, drag and snap, tray menu, reminder alert and Done | Seen |
| Second launch opens the Control Center; one process remains | Seen |
| Panel of 1000 on a 640-wide desktop (1280x800 at 200 %) | Seen, after fixing D15 |
| Focus goes back to the previous window | `GetForegroundWindow` only; typing did not follow, possibly a Wine limit. **Check W2-5** |
| `--export-face-sheet` | Exit code 0, 3 sheets reviewed |
| CPU, software rendering, 3200x1800 | Idle 8.6 % of one core over 60 s (W1 build: 35.0 %), about 10 % while the cursor moves, about 0.4 % while hidden, working set 404 MB. **Not a Windows result; the 2 % budget is unproven** |

Not possible there, so untested: several monitors, mixed scaling, display change, sleep and lock, energy saver, media sessions, real fullscreen games.

## W2 checklist on Windows: NOT RUN

Run the smoke test below first, with the W2 build. S13 now expects the Island to tuck away.

| # | Do | Expect | Result |
|---|---|---|---|
| W2-1 | Look at the pill and every tab | Icons are drawn, no empty boxes; text is not cut | NOT RUN |
| W2-2 | Maximize a browser, then use its tabs and window buttons | The Island tucks to a thin strip and never blocks a click | NOT RUN |
| W2-3 | Rest the cursor at the top center edge for a moment | The Island returns, then tucks again about 2.5 s after the cursor leaves | NOT RUN |
| W2-4 | Play a fullscreen video, then leave it | The Island hides, then returns | NOT RUN |
| W2-5 | Type in Notepad, press Ctrl+Alt+Space, then Esc, and keep typing | The letters go to Notepad | NOT RUN |
| W2-6 | Start `DeskBot.exe` again | The Control Center opens; Task Manager shows one DeskBot | NOT RUN |
| W2-7 | Change the scaling (100 %, 150 %) while it runs | Sharp, centered, right size | NOT RUN |
| W2-8 | With a second monitor: move the Island to it, unplug it | The Island comes back on the main display | NOT RUN |
| W2-9 | Lock and unlock, then sleep and wake | The Island is in place and the eyes move | NOT RUN |
| W2-10 | Turn off Windows animation effects | Transitions are immediate or shorter | NOT RUN |
| W2-11 | From the repository folder, mouse still: `powershell -ExecutionPolicy Bypass -File .\tools\measure-cpu.ps1` | Below 2 % of one core | NOT RUN |
| W2-12 | The same while moving the mouse for 60 s | Record the value | NOT RUN |

## Voice and computer use, checks done without Windows

The real exe under Wine 9 with a **fake Gemini server** that checks every message against Google's published schema. No real key, microphone or Windows was involved.

| Check | Result |
|---|---|
| `dotnet test tests/DeskBot.Core.Tests` | PASS, 297/297 |
| No key, wrong key, good key, key kept after a restart | Seen |
| Listen, speak, tool call, computer task, spoken result | Seen; no schema errors |
| Agent clicks, types Cyrillic and Latin text, presses keys in Notepad | Seen |
| Allow and Deny; mouse takeover; stop during a task; silence ends the session; no microphone | Seen |
| Island missing from the agent's screenshot (`WDA_EXCLUDEFROMCAPTURE`) | **Does not work under Wine. Check V-6** |

Wine sometimes leaves the left part of the Island undrawn after a size change. It also happens on hover, and the window shape is right at that moment, so it is taken for a Wine fault; look for it in V-2.

## Voice checklist on Windows: NOT RUN

| # | Do | Expect | Result |
|---|---|---|---|
| V-1 | Voice tab, paste a Gemini key, press Хадгалах | "✓ Key ажиллаж байна" | NOT RUN |
| V-2 | Press Ctrl+Alt+V | The Island widens and listens; nothing is cut off | NOT RUN |
| V-3 | Say something in Mongolian | An answer by voice, mouth moving. If it says the key is wrong although V-1 passed, the header is refused (W-22) | NOT RUN |
| V-4 | Stay silent for 8 s | It closes; the Windows microphone icon goes away | NOT RUN |
| V-5 | Switch on step 2 and ask it to write "сайн уу" in Notepad | It does so and tells you | NOT RUN |
| V-6 | Ask "what do you see at the top center of the screen?" with computer control | It does not describe the robot | NOT RUN |
| V-7 | Move the mouse during a task | It stops | NOT RUN |
| V-8 | Ask it to type `dir` in a terminal | It asks first; Үгүй stops it | NOT RUN |
| V-9 | Ctrl+Alt+V in the apps used every day | No clash. With some layouts Ctrl+Alt is AltGr | NOT RUN |

## Installer and updates

Seen under Wine 9 with the real installer and a local update server, 0.3.0 → 0.3.1:

| Check | Result |
|---|---|
| `dotnet test tests/DeskBot.Core.Tests` | PASS, 304/304 |
| Setup installs without questions, keeps the settings of the zip version, moves autostart to the new place | Seen |
| The new version arrives by itself; the download is a delta of about 0.2 MB instead of 83 MB | Seen |
| "Одоо шинэчлэх" restarts into 0.3.1 with the same settings | Seen, about 6 s |
| Quit installs it without starting again | Seen |
| Killed with an update waiting: the next start installs it | Seen |
| A second launch while an update waits does not touch the running copy | Seen |
| No connection: a line in Settings, nothing else | Seen |
| Uninstall removes the app and autostart, keeps settings | Seen |
| GitHub as the update server, and the release workflow | **NOT RUN**: needs the one-time setup in `docs/RELEASE-windows.md` |

On Windows, NOT RUN:

| # | Do | Expect | Result |
|---|---|---|---|
| U-1 | Quit the old zip version, run the Setup file | A MONBOT icon on the desktop, the robot appears | NOT RUN |
| U-2 | Settings, scroll to Шинэчлэлт | The version number and the button | NOT RUN |
| U-3 | After a newer version is published, press the button | It downloads, then restarts into the new version | NOT RUN |
| U-4 | Windows Settings → Apps → MONBOT → Uninstall | The app is gone and does not start with Windows | NOT RUN |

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

## Smoke test, W2 build (about 10 minutes): NOT RUN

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
| S13 | Maximize a browser | The Island tucks away and the tabs stay usable | NOT RUN |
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
