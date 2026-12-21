# MON BOT — Windows full version: feature parity with macOS

You are the lead engineer for the Windows version of MON BOT in this repository. Two native apps share this repo: `macos/` (Swift/SwiftUI, ahead) and `src/` (C#/.NET 10/WPF v0.1, behind). Your job: bring the Windows app to feature parity with the macOS app, ship it as an installer a non-technical user can install in under 3 minutes, and keep the product's personality intact.

Work phase by phase (W0 → W8). Stop at every phase gate, report with the template in §13, and wait for my explicit "OK W<n>" before starting the next phase.

**First action, before anything else:** save this entire prompt verbatim to `docs/HANDOFF-windows.md` and commit it (`docs(windows): add parity handoff`). Re-read it at the start of every new session. `docs/PARITY.md` (created in W0) is the live status board.

**Language:** talk to me in Mongolian (Cyrillic) with English technical terms. Code, comments, commit messages and docs in English.

---

## 1. Product identity (non-negotiable; overrides any feature request, mine included)

MON BOT is a cute, quiet, expressive desktop pet robot that lives in a notch-style Dynamic Island at the top of the screen, plus a small set of desktop utilities. Think LOOI's living face + NotchPixel's Dynamic Island. It is **not** JARVIS.

- The robot is the centerpiece: eyes, blinking, emotions, cursor tracking, small spontaneous animations.
- Default behavior: silent, subtle, non-intrusive. It never talks by default, never shows motivational messages, never interrupts.
- The Island is a compact utility menu, not a giant dashboard. No holographic or cinematic UI, no "JARVIS mode", no JARVIS branding.
- AI (Ask AI, voice, Claude Code bridge) is optional, opt-in and OFF by default. The robot must be charming with every AI feature off.
- Owner decision for voice: "JARVIS" may be used **only** as a wake word / call name in voice mode. Everything else above stays forbidden.
- If any request (including mine) conflicts with this section, say so before doing it.

## 2. Goal and definition of done

**Goal:** a Windows build that does everything the macOS spec ref (§3) does, with the same personality and the same numbers, adapted to Windows conventions, plus the Windows-only fixes in §7.

**The project is done when all of these are true:**
1. `docs/PARITY.md`: every macOS feature row is ✅ on Windows, or ⛔ with a reason and an alternative I approved.
2. `dotnet build -c Release` has no errors and no new warnings; `dotnet test` is green; every Core module has tests.
3. `docs/QA-windows.md` checklists pass on at least one real Windows 11 PC (plus Windows 10 22H2 if available), at 100 % and 150 % display scaling, and on two monitors if available.
4. The performance budgets in §9.5 are met and measured.
5. Installer (§10): per-user install without admin rights, Start menu shortcut, optional autostart, clean uninstall (removes autostart, restores every system setting MON BOT changed), update N → N+1 works.
6. Distribution defaults (F17) are enforced by tests; no API key exists anywhere in the build output.
7. `docs/INSTALL-MN.md` (Mongolian, for non-technical users) is written and I have followed it once.

## 3. Source of truth and parity rules

- **Spec = macOS code.** `macos/Sources/DeskBotCore/**` (logic and numbers), `macos/Sources/DeskBot/**` (features and UI), `macos/Tests/**` (expected behavior), then `docs/HANDOFF-macos.md`, the voice handoff (`docs/HANDOFF-voice.md` or wherever it lives), `docs/ROADMAP.md`, `macos/README.md`, `macos/dist/INSTALL-MN.md`. If docs and code disagree, code wins; record the discrepancy.
- In W0, find where the newest macOS work lives (`git fetch --all`; compare `main` with other branches, e.g. a desktop/dock branch). If macOS work is unmerged, tell me and ask which ref is the spec. Record the spec commit hash in `docs/PARITY.md`. Parity is measured against that hash.
- **Starting code = Windows v0.1 in `src/`.** Keep what works; refactor where macOS evolved. v0.1 was cross-compiled on Linux and has never run on real Windows: treat every UI behavior as unverified until W0.
- **Numbers must match exactly** (face parameters, priorities, timings, clamps, sizes, springs, limits). Swift wins over C# v0.1 unless the difference is a documented platform adaptation.
- **Never modify `macos/`.** Bugs you find there go to a "macOS follow-ups" list in `docs/PARITY.md`.
- Features that exist only in Windows v0.1 (e.g. glancing toward clicks elsewhere) may stay if they don't conflict with §1. List them as "Windows-only extras".
- Anything that is neither in the macOS spec nor in this prompt is out of scope (§12).

## 4. Stack (decided; don't relitigate)

- .NET 10 (LTS) + WPF, C# with nullable enabled. TFM `net10.0-windows10.0.19041.0` (needed for the WinRT media and power APIs). Minimum OS Windows 10 22H2; primary target Windows 11. x64 first.
- Stay on .NET 10 LTS for this project. No rewrite in WinUI, MAUI, Avalonia, Electron or Tauri.
- Tests: xUnit (existing). Plain `Assert`; no FluentAssertions (v8+ is commercially licensed).
- P/Invoke: source-generated `[LibraryImport]` (or CsWin32 if v0.1 already uses it). All interop lives in `DeskBot.App/Interop/`.
- Allowed new packages (check the latest stable version and the license on nuget.org first; pin exact versions): `Velopack` (installer and updates, MIT), `NAudio` (audio, MIT), `Microsoft.ML.OnnxRuntime` (wake word, MIT), `Anthropic` (official Anthropic C# SDK, for Ask AI). Anything else: ask me first with name, license, size and reason.
- Verify every external API before using it: Microsoft Learn for Win32/WinRT, the package README for NuGet packages, Anthropic docs for Claude, Google AI docs for Gemini Live. Never guess field names, CLI flags or model IDs.

## 5. Architecture

### 5.1 Layout (adapt to the existing v0.1 tree; no churn for its own sake)

~~~
src/
  DeskBot.Core/          pure C#: no WPF, no Win32, no WinRT. Time and randomness are injected.
    Expressions/         RobotExpression, ExpressionSource, ExpressionStateMachine, FaceLibrary,
                         FaceParameters (+Lerp, VoiceLevel), Themes, blend rules
    Gaze/                EyeMath, GazeController
    Island/              IslandMode, IslandModeMachine, IslandSizing, IslandMotion (spring),
                         IslandPlacement (monitor/DPI math), IslandVisibilityPolicy (§7.1)
    Companion/           CompanionBrain (idle → bored → sleepy, wake sequence, reactions)
    Reminders/           ReminderBook, calendar math
    Settings/            AppSettings (sanitize/clamp, tolerant decode), DistributionDefaults
    Hotkeys/             HotkeySpec (parse + rejection rules)
    Ask/                 AskTools, AskAction (parse/validate), AskPrompt (+clock note), AskLimits
    Voice/               VoicePhase, VoiceStateMachine, VoiceConfig, VoiceLevelMeter,
                         LiveProtocol (DTOs + parser), LiveTools (tool declaration mapping), WakeWordConfig
    Taskbar/             TaskbarVisibilityPolicy, chat app list
  DeskBot.App/           WPF composition root, windows, controls, OS adapters
    Interop/  Services/  UI/Island/  UI/Face/  UI/ControlCenter/  UI/Dock/  UI/Wallpaper/  Voice/
  DeskBot.Core.Tests/    xUnit
docs/                    HANDOFF-windows.md, PARITY.md, DECISIONS-windows.md, QA-windows.md,
                         INSTALL-MN.md, SIGNING.md, THIRD_PARTY.md
build/                   publish and pack scripts (PowerShell)
tools/                   measure-cpu.ps1, screenshot.ps1 (dev only)
~~~

### 5.2 Rules
- Core mirrors the Swift `DeskBotCore` module by module and keeps the same type names where possible (`RobotExpression`, not `Expression`), so the two stay easy to compare.
- Every OS capability sits behind a small interface in App (`ICursorSource`, `IIdleSource`, `IMediaSource`, `IPowerSource`, `IFullscreenDetector`, `IForegroundWindowSource`, `IClipboardSignal`, `ICredentialStore`, `IAutostart`, `IHotkeyService`, `IAudioInput`, `IAudioOutput`, …) so Core logic is tested with fakes.
- One `FaceAnimator` drives rendering. It subscribes to `CompositionTarget.Rendering` only while something moves; when the face is steady it unsubscribes and a 10 Hz `DispatcherTimer` checks for wake-up conditions. 30 fps for idle glances and performance mode. Fully stopped when the Island is hidden, auto-hidden or in fullscreen/game mode. Cap at 60 fps on 120/144 Hz displays (skip ticks by elapsed time).
- Cursor: poll `GetCursorPos` on the animation tick. No global low-level mouse or keyboard hooks anywhere in the app.
- UI work on the UI thread only; audio, WebSocket and AI calls on background tasks; marshal results through the Dispatcher.

### 5.3 macOS → Windows mapping (verify each API on Microsoft Learn before use)

| Capability | macOS | Windows |
|---|---|---|
| Island window | `NSPanel`, non-activating, status-bar level | WPF `Window`: `WindowStyle=None`, `AllowsTransparency`, `Topmost`, `ShowActivated=false`, `WS_EX_TOOLWINDOW` (no Alt+Tab), `WS_EX_NOACTIVATE` while collapsed/hover, removed when expanded (keyboard input) |
| Notch | safe-area insets | none: use the macOS "no-notch" fallback pill at the monitor's top-center (square top corners) |
| Click-through | `ignoresMouseEvents` | toggle `WS_EX_TRANSPARENT` when the cursor is outside the pill's hit shape (shape math in Core) |
| Cursor tracking | `NSEvent` global monitor | `GetCursorPos` (physical px) → per-monitor DIP conversion |
| Idle time | system idle | `GetLastInputInfo` |
| Fullscreen / game | occlusion + fullscreen check | `SHQueryUserNotificationState` (busy / D3D fullscreen / presentation) + foreground window covering its monitor (`DWMWA_EXTENDED_FRAME_BOUNDS`) |
| Now playing | AppleScript (Spotify, Music) | GSMTC `Windows.Media.Control` (Spotify, browsers, any app that publishes a media session) |
| Battery / saver | IOKit | `GetSystemPowerStatus`, WinRT `PowerManager` (energy saver) |
| CPU / RAM | host statistics | `GetSystemTimes`, `GlobalMemoryStatusEx` |
| Global hotkey | HotkeyService | `RegisterHotKey`; hold-to-talk release via `GetAsyncKeyState` polling |
| Autostart | `SMAppService` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (unpackaged) / `StartupTask` (MSIX), behind `IAutostart` |
| Secrets | Keychain | Windows Credential Manager (`CredWriteW`/`CredReadW`, generic credential, per user) |
| Copy reaction | pasteboard change count | `AddClipboardFormatListener` → `WM_CLIPBOARDUPDATE`; never read clipboard data; ignore when the `ExcludeClipboardContentFromMonitorProcessing` format is present |
| App-launch "loading" | launch notifications | `RegisterShellHookWindow` (`HSHELL_WINDOWCREATED`) + launches started from MON BOT's own dock |
| Download "loading" | file events | `FileSystemWatcher` on the Downloads known folder (`SHGetKnownFolderPath`) |
| Frontmost app | NSWorkspace | `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` → PID → process name |
| Window bounds | `CGWindowList` | `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)`; skip cloaked windows (`DWMWA_CLOAKED`) |
| Hide system dock/taskbar | `defaults` com.apple.dock | `SHAppBarMessage` `ABM_GETSTATE`/`ABM_SETSTATE` (auto-hide) with save + restore (§7.7) |
| Wallpaper | `setDesktopImageURL` | `IDesktopWallpaper` (per monitor) with save + restore; live = window hosted behind the desktop icons (F15) |
| Reduce motion | accessibility setting | `SystemParameters.ClientAreaAnimation` / WinRT `UISettings.AnimationsEnabled` |
| Mic | AVAudioEngine | NAudio `WasapiCapture` → resample to 16 kHz mono Int16 |
| Speaker | AVAudioPlayerNode | NAudio `WasapiOut` + `BufferedWaveProvider` (24 kHz PCM in) |
| Wake word | onnxruntime-objc | `Microsoft.ML.OnnxRuntime`, same `.onnx` files as macOS |
| WebSocket | URLSessionWebSocketTask | `System.Net.WebSockets.ClientWebSocket` |
| Claude Code bridge | `Process("claude")` | `claude.exe` via `ProcessStartInfo.ArgumentList` (F13) |
| Springs | SwiftUI `.spring(response:dampingFraction:)` | Core `Spring` integrator with the same (response, dampingFraction) parameters, stepped per frame |

### 5.4 Persistence, secrets, logs, crash safety
- Settings: keep v0.1's existing path under `%LocalAppData%\DeskBot\` so old settings survive. Debounced save (500 ms), atomic write (temp file + `File.Replace`). Tolerant decode: missing keys → defaults, unknown keys ignored, invalid values clamped. Tests for a v0.1-format file and for every macOS settings key.
- Secrets: only in Credential Manager (targets such as `DeskBot/anthropic-api-key`, `DeskBot/gemini-api-key`). Never in settings, logs, crash reports, screenshots or the UI (show "saved", never the key).
- Logs: `%LocalAppData%\DeskBot\logs\` (the v0.1 path), daily files, keep 7, 5 MB cap each. Never log keys, prompts, AI replies, transcripts, clipboard contents, window titles or file names. Log event types and HTTP status codes only.
- Crash safety: handle `DispatcherUnhandledException`, `AppDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException` → log, show the `Error` face, keep running when possible. Before MON BOT changes any system setting (taskbar state, wallpaper), it writes a "pending restore" record; on the next launch after a crash it restores the setting.
- Single instance: named mutex; a second launch brings the first instance's Island forward and exits.

## 6. Feature spec (parity checklist; the numbers are the macOS values seen so far — re-verify each against Swift in W0)

**F1 Robot face engine**
- Expressions: the 15 from Windows v0.1 plus every macOS addition (at least `Copied`, `Bored`, `Speaking`; the macOS Face tab listed 17, with `Speaking` driven by voice). Exact `FaceLibrary` values from Swift. 7 themes with the same names and colors; any mood × theme combination.
- Vector drawing: rounded-rect eyes, lids, lower cut by geometry exclusion, glow, overlays (zzz, ♪, wave, ring, ✓, …) as on macOS.
- Motion: expression transition 0.24 s; blink 0.16 s at random intervals with occasional double blinks; look smoothing `factor = 1 - exp(-7.5 * dt)`; "notice" when the cursor enters a 170 DIP radius (eyes enlarge, glow, one blink); a click on the robot → `Surprised` for 450 ms; performance mode 30 fps.
- Gaze (`GazeController`): cursor still for 1.2 s → eyes return to center in 400 ms ease-out; while centered, a glance every 4–9 s (left/right/down, ~30 %, 0.6 s); cursor moves → eyes back on the cursor in ~150 ms.
- `ExpressionStateMachine`: source priorities ambient 5, cursor 10, assistant 32, low battery 35, copied 38, new message 50, voice 55, reminder 60; minimum hold 250 ms; `Angry` is never a base mood; speaking + mood blending as in Swift.
- `--export-face-sheet <dir>`: renders every expression (default theme) and every theme (`Happy`) to PNG with `RenderTargetBitmap`, like the macOS `FaceSheetExporter`. Review the PNGs yourself (you can read images) before you ask me.

**F2 Dynamic Island**
- Modes: collapsed, hover, expanded, alert, voice; pinned; auto-hide; drag with snap to top-center and top edge; multi-monitor; per-monitor DPI (PerMonitorV2 manifest); monitor hot-plug and DPI changes re-place the Island. Collapsed size = the macOS no-notch fallback pill.
- Hover width 360; expanded 640×420. Collapsed ↔ hover uses springs: grow (response 0.38, damping 0.8), shrink (0.3, 0.92); anticipation scale 1.03 as the cursor approaches; content fades in once the shape reaches ~70 % of its target size; corner radius morphs with size. Expanded and alert transitions keep their macOS easing. Reduce motion → 150 ms ease, no springs.
- Click outside or Esc collapses (unless pinned) and gives focus back to the window that had it before expanding. Auto-hide after 2.5 s, reveal at the top edge.
- Ignore hover and clicks while the left mouse button is held (window drags, the Windows 11 Snap bar at top-center).
- Windows-only SmartDodge: §7.1.

**F3 Control Center (expanded Island):** same tabs, order and labels as macOS (Home, Music, Reminders, Face, Settings, Ask, plus the Voice settings), same layout logic. The Face tab preview is live; every setting survives a restart.

**F4 Music:** GSMTC now playing (title, artist, artwork, progress), play/pause, next, previous; the current session with fallback to the most recently playing one; an honest "Nothing playing" (never fake data); `Music` expression while playing; track shown on hover.

**F5 Reminders + calendar:** month calendar, add, snooze, done, alert mode with Snooze/Done, persistence, reminder expression as the time approaches (thresholds from Swift). Missed reminders during sleep fire once on resume. Time-zone- and DST-safe tests.

**F6 System status:** CPU, RAM, battery, charging; `LowBattery` under 15 % (verify).

**F7 Companion behaviors:** idle 60 s → `Bored` (setting 30 s / 1 min / 2 min, in the Face tab); 5 min → `Sleepy` (zzz); waking from Sleepy: `Surprised` 0.3 s → `Happy` 2.5 s → base mood; waking from Bored: straight to the base mood; no bored/sleepy during voice, music, fullscreen or while hidden; the idle counter restarts after voice or music ends. Music, reminder, battery, copied and loading reactions as on macOS.

**F8 Copied ✓ reaction:** parity with macOS, including its privacy rules (never read the content; ignore password-manager copies) and its default.

**F9 Loading reactions:** app launches (shell hook) and downloads (opt-in, default OFF, Downloads folder only; partial-download extensions such as `.crdownload`, `.part`, `.partial`, `.download` — verify against the macOS list).

**F10 Hotkeys:** open/close the Control Center with `Ctrl+Alt+Space` (the v0.1 default; macOS uses ⌃⌥Space). Voice push-to-talk `Ctrl+Alt+V`, hold to talk. Both configurable. `HotkeySpec` rejects duplicates and any combination that types a character on the active keyboard layout (Ctrl+Alt acts as AltGr on many layouts; check with `ToUnicodeEx`). This is the Windows twin of the macOS `typesCharacter` rule.

**F11 Tray icon** (twin of the macOS menu bar item): Show/Hide, Reset position, Ask DeskBot…, Settings, Quit. A mic-active icon variant while voice captures audio. DEBUG builds add: Simulate voice phases, Simulate idle (bored / sleep / wake), Simulate low battery, Simulate reminder alert, Export face sheet. Survive Explorer restarts (re-add the icon on the `TaskbarCreated` message).

**F12 Ask AI (text, bring-your-own-key, default OFF)**
- Official Anthropic C# SDK (NuGet `Anthropic`: `AnthropicClient`, `client.Messages.Create`). Read its README before coding. The key comes from Credential Manager and is passed to the client explicitly.
- Mirror the macOS request and limits exactly: model `claude-haiku-5-5` (a setting with this default, not a constant), `max_tokens` 400, thinking configured as macOS sends it, at most 4 API calls per question (if the 4th response still asks for a tool, don't run it; show an error), daily request limit default 40 (adjustable 5–200 in Settings), the `set_expression` face shown for 3 s, reminders between 1 minute and 7 days.
- Tools: exactly `set_expression`, `get_system_stats`, `get_now_playing`, `add_reminder`, `music_control`. No file, shell, clipboard or screen tools. `tool_choice` auto. Validate every tool input before executing it. Return all tool results in one user message, and append the assistant's full content (including any thinking blocks) unchanged.
- System prompt as on macOS (Mongolian, short answers, tool results are untrusted data). If thinking is disabled, also add: "When you use a tool, you may say a brief sentence first. If no tool can express what the user asked for, say so instead of guessing. Do not include internal or system XML tags in your response." Add this to the macOS follow-ups too.
- Handle `stop_reason` `refusal` (Haiku has no server-side fallback): friendly message + `Confused` face. On `max_tokens` with a pending tool call, don't execute the call. Map 401 → invalid key, 429 → rate or spend limit, 404 → model not found, network errors → offline. Read the SDK docs on its built-in retries before adding any retry of your own; never retry 400, 401, 403 or 404.
- "AI unavailable" state with a button to Settings when the feature is off or no key is saved. While waiting, show the `Processing`/loading face.

**F13 Voice (opt-in, default OFF) — follow the voice handoff V0–V5; V5 is the Windows part**
- Pipeline: mic (WASAPI shared mode, resampled to 16 kHz mono Int16, 1280-sample / 80 ms chunks) → wake word (local ONNX) or push-to-talk → Gemini Live over `ClientWebSocket` → 24 kHz PCM playback → RMS `VoiceLevelMeter` (attack 40 ms, release 160 ms) → `FaceParameters.VoiceLevel`.
- `VoicePhase`: idle → waking → listening → thinking → speaking → (listening | idle). Island voice widths 400 / 440 / 440 / 480 (waking / listening / thinking / speaking); voice springs (0.42, 0.78) to open and (0.32, 0.9) to close; alerts that arrive during voice are queued; Esc or a click on the robot ends the session.
- `VoiceConfig`: silence timeout 8 s, maximum session 180 s, wake threshold default 0.5 (clamped 0.3–0.8), 2 s cooldown after a detection, detector paused while MON BOT speaks. Reconnect with backoff 1 s / 2 s / 4 s, three tries, then the `Error` face and a message in the Island.
- No echo cancellation on Windows in V5, so half-duplex: while MON BOT speaks, send zero-filled frames instead of mic audio (this keeps the session's client-inactivity timer alive and the bot can't interrupt itself). Barge-in = hotkey, Esc or click.
- The model ID comes from the `voiceModel` setting (default copied from macOS) with one fallback. At the start of W5, read Google's current Live API docs for model names and message fields (setup, `realtimeInput.audio`, `serverContent.interrupted` / `turnComplete`, `toolCall`, `toolCallCancellation`, `goAway`, the inactivity close with code 1008). If the macOS default is no longer listed, tell me; don't edit macOS.
- Gemini key in Credential Manager; send it the way the docs allow; never log a URL that could contain it.
- Tools: the same five as Ask AI, through the same validator and executor (`set_expression` goes to the face with source `voice`), plus the voice-only `ask_claude`: run `claude.exe -p "<task>" --permission-mode acceptEdits` with `ProcessStartInfo.ArgumentList` (never through `cmd.exe` or a PowerShell string; if only a `.cmd` shim exists, refuse and tell the user to install the native Claude Code), search `PATH` and `%USERPROFILE%\.local\bin`, timeout 15 min, full report saved to `%LocalAppData%\DeskBot\reports\claude_<timestamp>.md`, spoken summary cut at 700 characters, a small "Claude is working" chip in the Island.
- Wake words "Hey MONBOT" and "Hey JARVIS": openWakeWord-style ONNX pipeline (melspectrogram → embedding → phrase heads), the embedding computed once per chunk and shared by both heads. License: the official pretrained `hey_jarvis` model is CC BY-NC-SA, so it is for development only; releases need our own trained heads. Record every model file's license in `docs/THIRD_PARTY.md`.
- Privacy: no audio leaves the PC before a wake word or hotkey; the WebSocket opens only then (log the open event to prove it). If Windows microphone privacy blocks desktop apps, show guidance and open `ms-settings:privacy-microphone`.

**F14 Bottom dock (macOS M9 parity; default OFF on Windows)**
- A floating panel at the bottom-center of the work area: pinned apps + running apps (visible, non-tool, non-cloaked top-level windows); click to launch, activate or minimize; icons through the shell (`SHGetFileInfo` / `IShellItemImageFactory`; packaged apps through their AppUserModelID). No badges (there is no public API).
- Smart auto-hide = a port of `TaskbarVisibilityPolicy`: modes Always show / Hide in chat apps (default) / Always auto-hide. Hide when the foreground app is a chat app, when its window overlaps the dock (4 px tolerance) or when it is fullscreen. Reveal zone 2 px with a 150 ms dwell; hide again 500 ms after the cursor leaves; hide animation 0.22 s ease-in, show 0.25 s ease-out; 100 ms debounce; mouse polling 30 Hz while hidden, 10 Hz otherwise; window bounds re-checked every 0.5 s and on every foreground change; only the dock's own monitor counts. Chat apps by process name (verify each with `Get-Process`): `Claude`, `ChatGPT`, `Telegram`, `WhatsApp`, `Discord`, `slack`, `Messenger`, plus an editable list with "Add current app".
- Coexistence with the Windows taskbar: §7.7.

**F15 Wallpaper (only if the macOS spec ref has M8 live wallpaper; otherwise mark it Parking Lot):** static wallpaper per monitor through `IDesktopWallpaper` with save and restore; live wallpaper in a window hosted behind the desktop icons. Windows 11 24H2 changed the desktop window hierarchy, so support both the old and the new layout and test on the actual machine. Pause on fullscreen, energy saver, lock and display off; idle CPU < 3 % of one core; default OFF; never copy code from GPL wallpaper projects.

**F16 Settings, autostart, single instance, logs:** §5.4. Autostart is a toggle (default as on macOS) behind `IAutostart`.

**F17 Distribution defaults** (test-enforced, like the macOS `DistributionDefaultsTests`): Ask OFF, voice OFF, wake word OFF, downloads watcher OFF, dock OFF, wallpaper OFF, "hide Windows taskbar" OFF, no API keys in settings or binaries.

## 7. Windows-only problems you must solve (record each design in `docs/DECISIONS-windows.md`)

1. **No notch, no menu bar.** On Windows the Island floats over app content, exactly where maximized windows have their title bars and browser tabs. Add `IslandVisibilityPolicy` (pure Core, tested, reusing the macOS auto-hide mechanics): Always show / SmartDodge (recommended default) / Auto-hide. SmartDodge: when the foreground window is maximized or overlaps the Island rect, the Island tucks up into a thin peek strip and becomes click-through; reveal it by top-edge dwell (same zone and dwell as auto-hide), the hotkey or hovering the strip. Ask me to confirm the default in W0.
2. **DPI and monitors:** PerMonitorV2, mixed DPI, hot-plug, the monitor remembered by device path with fallback to the primary. All placement math in Core with tests (100/125/150/175 %, monitors with negative origins).
3. **Focus:** never take focus while collapsed or hovering; take it only when the user expands the Island; give it back on collapse.
4. **Topmost and fullscreen:** hide during exclusive fullscreen, D3D fullscreen and presentation mode; don't fight other topmost windows.
5. **Explorer restarts:** handle `TaskbarCreated` (tray icon, taskbar state).
6. **Sleep, lock, resume:** pause animation and timers on lock or sleep; on resume, recompute reminders and re-place the windows.
7. **Bottom-edge collision** (learned on macOS: two bars appeared at once). If the Windows taskbar auto-hides at the bottom, MON BOT's dock reveal and the taskbar reveal compete for the same edge. Never change the Windows taskbar permanently. Implement (a), the documented approach: an optional "Hide Windows taskbar while the MON BOT dock is on" = `ABM_SETSTATE` auto-hide, with the original state saved first and restored on toggle off, quit, uninstall and the next launch after a crash. Only if (a) still collides, prototype (b) a stronger hide behind a DEBUG flag, show me both, and I decide.
8. **SmartScreen, Smart App Control, antivirus:** the build is unsigned for now. Avoid anything that looks like malware: no global keyboard hooks, no injection, no reading other processes' memory, no hidden network traffic, no self-elevation. Windows 11 Smart App Control blocks unsigned apps with no "Run anyway"; don't try to detect or bypass it, document it in `INSTALL-MN.md` and `SIGNING.md`.
9. **Keyboard layouts:** the AltGr rule in F10; the Ask box must accept Mongolian Cyrillic input (test with the Mongolian layout).
10. **Energy saver and battery:** cap at 30 fps, pause live wallpaper.
11. **Windows 10 vs 11:** corner rounding, Snap bar, tray overflow; test both when possible.

## 8. Phases and acceptance criteria

Every phase ends with: all tests green, `docs/PARITY.md` updated, a phase report (§13), commits pushed to the branch `windows-parity`, and a stop. Never start the next phase without my "OK W<n>".

**W0 — Audit and plan (no feature code)**
- Save this prompt (see the top). Record the environment: `winver`, `dotnet --info`, `git --version`, `claude --version`.
- Identify the macOS spec ref (§3) and its commit hash.
- Build and test v0.1 (`dotnet build`, `dotnet test`). Then the first-ever run on real Windows: start the app and walk me through a 10-minute smoke test (Island visible, hover, click → Control Center, drag/snap, tray, hotkey, music with Spotify and with YouTube, a 1-minute reminder, a fullscreen video hides the Island). I click, you read the logs. Fix only crash-level blockers in W0.
- Write `docs/PARITY.md`: one row per macOS feature (from the macOS code, tests and docs) with the macOS files, the Windows v0.1 status (✅ / 🟡 / ❌), the Windows approach or API, the risk and the phase. Add a constants table (name, Swift value with file:line, C# v0.1 value, match?) and the macOS test count (269 at the last report I saw).
- Write `docs/DECISIONS-windows.md` with your recommendation for each: Island default (SmartDodge?), dock default, wallpaper scope, user-facing name (in-app strings follow macOS; installer display name "MONBOT"), first release version (proposal 0.3.0), Velopack `packId` (it never changes after the first public release).
- Acceptance: I approve PARITY.md and DECISIONS-windows.md; the smoke-test results are recorded in `docs/QA-windows.md`.

**W1 — Core parity (no UI changes)**
- `Directory.Build.props` (nullable, analyzers, warnings as errors in Core). Optional: a GitHub Actions `windows-latest` build + Core tests for changes under `src/**` (ask me first; it uses Actions minutes).
- Port every macOS Core change to C#: expressions, face library, priorities, gaze, Island sizing/motion/mode machine (including voice and alert queueing), companion brain, settings (every macOS key, clamps, tolerant decode), hotkey spec, reminders, taskbar policy, Ask (tools, parse/validate, prompt, limits), voice Core (phase machine, config, level meter, Live protocol DTOs, tool declarations), distribution defaults. Add `IslandVisibilityPolicy` and `IslandPlacement` (Windows-only).
- Port every applicable macOS Core test 1:1 (same names). `ParityTests` assert the constants, each with a `// source: macos/...:line` comment.
- Acceptance: `dotnet test` green; a count of ported tests vs the macOS count, with a reason for every skipped test.

**W2 — Face + Island UI**
- Renderer for all expressions, themes and overlays; `FaceAnimator` scheduling; gaze; notice and click reactions; idle/bored/sleepy; springs and morphs; every Island mode; SmartDodge; DPI and multi-monitor; single instance; tray with the DEBUG simulations; `--export-face-sheet`.
- Acceptance: face sheet reviewed by you, then by me; idle CPU (collapsed, cursor still, 60 s average) < 2 % of one core (§9.5); cursor-tracking CPU reported; my manual QA list in `docs/QA-windows.md` passes.

**W3 — Control Center + utilities**
- Tabs (Home, Music, Reminders, Face, Settings), GSMTC music, reminders/calendar/alerts, system status, companion reactions, copied ✓, loading reactions, hotkeys with the AltGr rule, autostart toggle.
- Acceptance: tests; QA with the Spotify desktop app and YouTube in Edge or Chrome, a reminder alert while another app has focus, snooze/done, settings survive a restart, simulated low battery.

**W4 — Ask AI**
- F12 end to end, with a fake client in the tests.
- Acceptance: tests for tool schemas, validation, the 4-call cap, the daily limit, and the refusal / max_tokens / offline paths. Manual test with my key (I type it into the app; you never see it): "30 минутын дараа ус уухыг сануул" creates a reminder; a CPU question returns real numbers; "delete my files" gets an honest "I can't" (no fake success); offline shows offline; a search of `%LocalAppData%\DeskBot` and the logs finds no key.

**W5 — Voice**
- Order: simulated voice UI (DEBUG) → I approve the feel → push-to-talk + Gemini Live + playback → tools including `ask_claude` → wake word.
- Acceptance: Mongolian question → Mongolian answer; eyes in sync with speech; half-duplex works; barge-in by Esc, click and hotkey; 8 s of silence and the 180 s cap end the session; reconnect/backoff verified by cutting the network; wake word false triggers < 1 per hour during a 1-hour YouTube test; WebSocket open events only after a wake word or hotkey; wake-word CPU reported.

**W6 — Bottom dock**
- F14 + §7.7.
- Acceptance (port of the macOS taskbar QA): a chat app is frontmost → the dock hides and the app's input box is clickable; bottom-edge reveal works; the dock hides 0.5 s after the cursor leaves; File Explorer frontmost → the dock stays visible; a maximized browser overlapping it → hides; a fullscreen video → hidden; on a second monitor only that monitor's edge reacts; the taskbar toggle restores the taskbar on quit and after `taskkill /f` + relaunch.

**W7 — Wallpaper** (only if it is in the macOS spec; otherwise skip)
- F15. Acceptance: static set/restore per monitor; the live layer sits behind the icons on this PC's Windows build; it pauses as specified; idle CPU < 3 % of one core.

**W8 — Packaging, hardening, release**
- §10 end to end, `docs/INSTALL-MN.md`, `docs/SIGNING.md`, the README's Windows section.
- 2-hour soak (music, reminders, hover/drag, one sleep/resume): no unhandled exceptions in the logs; working set grows < 30 MB per hour.
- Acceptance: install on a clean Windows user account in < 3 minutes; update 0.3.0 → 0.3.1 works; uninstall leaves no autostart entry and restores every system setting.

## 9. Testing strategy
1. Core: xUnit, deterministic (injected clock, seeded random), table-driven, no `Thread.Sleep`. Test names mirror the Swift tests. Every bug fix gets a regression test. Core logic is written test-first: red → green → refactor.
2. Parity: constants asserted with Swift file:line references; protocol fixtures (Live API JSON, Ask tool schemas) kept as golden files.
3. Visual: `--export-face-sheet` PNGs. With my permission you may capture the screen with `tools/screenshot.ps1` (DPI-aware, .NET `CopyFromScreen`, saved to `artifacts/`, which is git-ignored) and inspect the image. Ask before each capture session because my screen may show private content, and delete the captures after review. A UI probe that moves my mouse (`SetCursorPos`) runs only after I say "probe OK".
4. Manual: `docs/QA-windows.md`, one checklist per phase, with exact steps and expected results. Never claim a UI behavior works unless you saw it in a capture or I confirmed it.
5. Performance (`tools/measure-cpu.ps1`): sample `\Process(DeskBot)\% Processor Time` for 60 s and average it. This counter is a percentage of one logical core, like macOS `ps %cpu`; don't divide by the core count. Budgets: idle < 2, live wallpaper idle < 3; report the cursor-tracking, voice and wake-word numbers; report the working set every phase.
6. While fixing, re-run only the failing tests; run the full suite at every gate.

## 10. Packaging and distribution
- **Installer: Velopack.** Follow its WPF guide (a custom `Main` that calls `VelopackApp.Build().Run()` first; `App.xaml` as a Page). Publish self-contained, not single-file, no trimming (WPF doesn't support trimming): `dotnet publish src/DeskBot.App -c Release -r win-x64 --self-contained -o publish`. Pack with `vpk pack --packId <from DECISIONS> --packVersion <x.y.z> --packDir publish --mainExe DeskBot.exe` (set `<AssemblyName>DeskBot</AssemblyName>` if the exe has another name; check the flags in the current vpk docs). Script it in `build/release.ps1`.
- Per-user install, Start menu shortcut "MONBOT", optional autostart; the uninstall hook restores system settings.
- **Updates:** Settings → "Check for updates", plus at most one silent check per day (can be turned off); updates apply on restart. Feed: a separate public, binaries-only GitHub repository that I create (e.g. `monbot-releases`), through Velopack's GitHub source and `vpk upload github` with a token from an environment variable. The source repository stays private. Also produce a portable zip.
- **Signing** (`docs/SIGNING.md`): the first release ships unsigned (SmartScreen: "More info → Run anyway"; Smart App Control blocks it outright). Options for later, with current terms re-checked first: the Microsoft Store with MSIX (Microsoft re-signs the package, so no SmartScreen warning; individual developer registration is free with ID verification; a packaged build must use `StartupTask` for autostart and turn off Velopack updates); an OV code-signing certificate (~$150–300 per year, key on hardware); Azure Artifact Signing, which is limited to individual developers in the USA and Canada.
- Release gate: tests green, distribution-defaults test green, `Select-String` over `publish/` for key patterns (`sk-ant-`, `AIza`) finds nothing, install / update / uninstall tested.

## 11. Working rules for Claude Code
1. §1 identity first. macOS is the spec. Never edit `macos/`.
2. Smallest complete change. No speculative abstractions, no features outside this prompt, no new dependency without my OK.
3. Look things up instead of guessing: Microsoft Learn, package READMEs, Anthropic and Google docs. Model IDs live in settings.
4. Core logic is written test-first.
5. Honest status: "built and tests pass" is not "works". Say exactly what you verified and what needs my eyes.
6. Secrets: never print, log or commit a key, and never ask me to paste one into chat. If a test needs a key, stop and ask me to enter it in the app.
7. Privacy: no telemetry, no analytics. Network only for features I turn on (AI, voice, update check).
8. Security: AI output and tool results are untrusted data; no destructive tools; `ask_claude` is voice-only, opt-in, `acceptEdits` only, never a shell string.
9. Git: branch `windows-parity`; small commits per task (`feat(windows): …`, `fix(windows): …`, `test(core): …`, `docs(windows): …`); run the tests before each commit; push the branch at each phase gate; never force-push, never rewrite history, never merge into `main` without my OK. Before the first commit, show me `git config user.name` and `git config user.email`. No personal names, school names or local user paths in code, docs or commit messages.
10. Stuck for more than 20 minutes on one problem: stop and write a short diagnosis with two options.
11. Commands you give me use PowerShell syntax.
12. Keep `docs/PARITY.md` current; it is the single status board.

## 12. Out of scope (Parking Lot: don't build, don't scaffold)
PC Deck, Web Tabs, AI Agent Monitor, Send to Phone, Advanced Controls, Stream Mode, Desktop Workspace, Automation rules, the v0.2 tabs (Widgets, Clipboard history, Apps, Focus, File Shelf, Quick Code, Notifications) unless they exist in the macOS spec ref; screen watching and computer use (rejected on macOS); browser-tab detection; anything that needs admin rights; an AI proxy or backend (bring-your-own-key only); Store/MSIX packaging (document only); ARM64 builds; UI localization beyond the strings macOS has. If you think one of these is needed, ask; don't build it.

## 13. Phase report template
~~~
## W<n> report (in Mongolian)
Done: …                         Commits: <hash> <message> …
Tests: <passed>/<total> (+<new>), build warnings: <n>
Perf: idle CPU <x> % of one core (60 s, measure-cpu.ps1), working set <y> MB
Verified by me: …               Needs your manual check: 1. <step> → <expected> …
Deviations from macOS (+ reason): …
macOS follow-ups found: …
Risks / open questions: …
Next phase plan: …
~~~

## 14. Constants to verify in W0 (Swift is the source; list each in PARITY.md with file:line)
- Face: transition 0.24 s · blink 0.16 s · look rate 7.5 · notice radius 170 · click surprise 450 ms · performance mode 30 fps.
- Gaze: still 1.2 s · return 400 ms · glance every 4–9 s, ~30 %, 0.6 s · re-acquire ~150 ms.
- Idle: bored 60 s (30 / 60 / 120 s) · sleepy 5 min · wake: surprised 0.3 s → happy 2.5 s.
- Priorities: ambient 5 · cursor 10 · assistant 32 · low battery 35 · copied 38 · new message 50 · voice 55 · reminder 60 · minimum hold 250 ms.
- Island: hover 360 · expanded 640×420 · springs (0.38, 0.8) / (0.3, 0.92) · anticipation 1.03 · fade-in at 70 % · reduce motion 150 ms · auto-hide 2.5 s · voice widths 400 / 440 / 440 / 480 · voice springs (0.42, 0.78) / (0.32, 0.9).
- Battery: low < 15 %.
- Ask: `claude-haiku-5-5` · max_tokens 400 · ≤ 4 calls per question · 40 per day (5–200) · set_expression 3 s · reminder 1 min – 7 days.
- Voice: 16 kHz in / 24 kHz out · 1280-sample chunks · silence 8 s · max 180 s · wake threshold 0.5 (0.3–0.8) · cooldown 2 s · backoff 1 / 2 / 4 s × 3 · level meter 40 / 160 ms · ask_claude timeout 15 min, 700-character spoken summary.
- Dock: reveal 2 px / 150 ms · hide after 500 ms · 4 px overlap tolerance · 0.22 s / 0.25 s · debounce 100 ms · polling 30 / 10 Hz · bounds re-check 0.5 s.
- Settings save debounce 500 ms.

Start with W0 now.
