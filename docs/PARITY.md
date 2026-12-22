# Windows parity board

Single status board for the Windows port. The macOS code is the spec and is never edited.

- **Spec ref:** `main` @ `fa58df440705a35f848899d679b5f5c55eee720d` ("M6 reactions"), the newest macOS commit on the remote. The only other macOS ref is tag `macos-v0.1.0` (`645d4a1`).
- **The spec is incomplete.** The project's voice-merge planning note (2026-11-24, not in this repo) cites a local `main` @ `36c4e5e` (M7 Ask AI) that was never pushed. Everything marked **NO SPEC** below is described only in `docs/HANDOFF-windows.md`; its numbers cannot be verified until the newer macOS commits are pushed. Update this ref and re-audit those rows then.
- **macOS tests at this ref:** 114 (`@Test`, static count; not run, no Swift toolchain here). The handoff mentions 269.
- **W1 state:** the logic of section 1 is in `DeskBot.Core` with tests (see section 4). The Island, face and services still run v0.1 code except where section 5 says fixed; W2 and W3 connect them. The v0.1 and C# columns below describe the app as audited in W0.
- **W2 state:** the face and the Island now run on the Core logic: F1.1 to F1.8, F2.1 to F2.7, F11, F16.3 to F16.6 of section 1. The app was started and driven under Wine 9 on Linux; what was seen there is listed in `docs/QA-windows.md`. **Real Windows is still untested**, and gaze, springs, bored and voice modes are not built (NO SPEC, see section 2 and W-7).
- **Windows v0.1:** builds with 0 warnings, 23/23 Core tests pass. This was cross-compiled on Linux. **It has never run on real Windows**, so ✅ below means "implemented in code and matches the spec on reading", not "works".

Status: ✅ in code and matches · 🟡 partial or differs · ❌ missing · ⛔ not applicable.
Paths: `Core/` = `macos/Sources/DeskBotCore/`, `App/` = `macos/Sources/DeskBot/`.

## 1. Features in the macOS spec

| # | Feature | macOS files | v0.1 | Windows gap and approach | Risk | Phase |
|---|---|---|---|---|---|---|
| F1.1 | Expressions and face values | `Core/RobotExpression.swift`, `Core/FaceParameters.swift` | 🟡 | 15 of 16; the 15 shared ones are identical. Add `Copied` | Low | W1 |
| F1.2 | 7 themes, 4 eye shapes, custom color | `Core/FaceColor.swift`, `Core/FaceParameters.swift` | ✅ | None | Low | W1 |
| F1.3 | Face drawing, overlays | `App/Face/FaceRenderer.swift`, `Core/FaceLayout.swift` | 🟡 | Add the check overlay; compare face sheets by eye | Med | W2 |
| F1.4 | Blink, look, notice, click, idle wander, glitch | `Core/BlinkScheduler.swift`, `Core/FaceAnimator.swift`, `Core/EyeMath.swift` | ✅ | Move logic from `RobotFace.cs` into Core so it can be tested | Low | W1 |
| F1.5 | Frame demand (10/20/30 Hz/full/paused) | `Core/FaceAnimator.swift:41-48,209-228` | ❌ | v0.1 renders on every `CompositionTarget.Rendering`; port the policy, cap at 60 fps | **High** (idle CPU) | W1, W2 |
| F1.6 | Performance mode 30 fps | `Core/FaceAnimator.swift` | 🟡 | v0.1 halves the refresh rate (72 fps on a 144 Hz display); use a time-based cap | Med | W2 |
| F1.7 | Expression priorities, minimum hold | `Core/ExpressionStateMachine.swift` | 🟡 | Add `userAction` 38 | Low | W1 |
| F1.8 | Face sheet export | `App/Face/FaceSheetExporter.swift` | ❌ | `--export-face-sheet <dir>` with `RenderTargetBitmap` | Low | W2 |
| F2.1 | Modes: collapsed, hover, expanded, alert | `Core/IslandMode.swift`, `App/Island/IslandController.swift` | 🟡 | Sizes and easing match. Logic lives in the window code: move to Core. Alert bug, see D2 | Med | W1, W2 |
| F2.2 | Pin, auto-hide, peek | `Core/IslandMode.swift:156-161` | ✅ | Move to Core | Low | W1 |
| F2.3 | Drag, snap, lock, reset position | `Core/IslandMode.swift:199-200`, `App/Island/IslandPanel.swift` | ✅ | Move snap math to Core | Low | W1 |
| F2.4 | Multi-monitor, hot-plug | `App/Island/ScreenProvider.swift` | 🟡 | No `WM_DISPLAYCHANGE`; monitor stored as `\\.\DISPLAYn`. Store the device path, fall back to primary | Med | W2 |
| F2.5 | Click-through outside the pill | `App/Island/IslandController.swift` | 🟡 | Code exists; unverified on Windows | **High** | W2 |
| F2.6 | Focus only when expanded, returned on collapse | `App/Island/IslandPanel.swift` | 🟡 | v0.1 does not explicitly return focus to the previous window | Med | W2 |
| F2.7 | Slower tracking when the cursor is far | `App/Island/IslandController.swift:65-69` | ❌ | v0.1 always ticks every 33 ms; add the 10 Hz slow tick | Med | W2 |
| F2.8 | Notch layout | `Core/IslandLayout.swift` | ⛔ | No notch on PCs; use the no-notch pill | Low | n/a |
| F3 | Control Center shell, 5 tabs | `App/Features/ControlCenterView.swift`, `Core/ControlCenterLogic.swift` | 🟡 | Same tabs and order. Last tab is not remembered; strings are mostly Mongolian while macOS is English | Low | W3 |
| F4 | Music | `App/Services/MediaService.swift`, `Core/MediaLogic.swift`, `App/Features/MusicPanel.swift` | 🟡 | GSMTC replaces AppleScript. No fallback to the most recently playing session; shows "Unknown title" | Med | W3 |
| F5.1 | Reminders, calendar, snooze, done | `Core/ReminderBook.swift`, `App/Services/ReminderService.swift`, `App/Features/RemindersPanel.swift` | 🟡 | Book logic matches. Time input accepts only `H:mm`; quick buttons prefill instead of submitting | Low | W1, W3 |
| F5.2 | Alert mode and queue | `App/App.swift:180`, `Core/ControlCenterLogic.swift` | 🟡 | Defect D2: later alerts can stop | **High** | W1, W3 |
| F6 | CPU, RAM, battery | `App/Services/SystemMonitor.swift`, `Core/ControlCenterLogic.swift` | 🟡 | Shows "0%" before the first sample (macOS: "measuring…"); a PC without a battery shows "AC" | Low | W3 |
| F7.1 | Sleepy after 5 min | `App/Services/CompanionBrain.swift:13` | ✅ | `GetLastInputInfo` | Low | W3 |
| F7.2 | Cursor near → Happy | `App/Services/CompanionBrain.swift:15,123-125` | ❌ | Port with the 1.5 s hold | Low | W1, W3 |
| F8 | Copied ✓ | `App/Services/ActivityWatcher.swift`, `Core/ActivityLogic.swift` | ❌ | `AddClipboardFormatListener`; never read data; skip password-manager copies | Med | W1, W3 |
| F9.1 | Loading on app launch | same as F8 | ❌ | `RegisterShellHookWindow` | Med | W1, W3 |
| F9.2 | Loading on downloads (OFF) | same as F8 | ❌ | `FileSystemWatcher` on Downloads | Low | W1, W3 |
| F10 | Global hotkey | `App/Services/HotkeyService.swift`, `Core/ControlCenterLogic.swift` | ❌ | Registers but does nothing (D1); parser is wrong for some keys (D3); add the AltGr rule | Med | W1, W3 |
| F11 | Tray icon | `App/MenuBar/StatusItemController.swift` | 🟡 | Missing auto-hide, lock and display entries; no DEBUG simulations | Low | W2 |
| F16.1 | Settings store | `Core/AppSettings.swift`, `Core/JSONFileStore.swift` | 🟡 | All shared clamps and defaults match. Add 4 keys and schema 2; make decoding tolerant per key | Med | W1 |
| F16.2 | Start at login | `App/Services/LoginItemService.swift` | ✅ | `HKCU` Run key; default OFF on both | Low | W3 |
| F16.3 | Single instance | n/a | 🟡 | Second launch exits silently; it should bring the Island forward | Low | W2 |
| F16.4 | Logs | `App/Support/Log.swift` | 🟡 | No retention or size cap; exception text can contain paths | Med | W2 |
| F16.5 | Game mode (hide on fullscreen) | `App/Services/GameModeService.swift` | 🟡 | D3D and presentation states are not monitor-specific | **High** | W2 |
| F16.6 | Reduced motion | `Core/FaceAnimator.swift:55-56`, `App/Island/IslandController.swift:310,424` | 🟡 | App setting exists on both. Neither follows the OS setting | Low | W2 |

## 2. Features with NO SPEC at this ref

No matching code exists in `macos/`. Windows v0.1 has none of them either.

| # | Feature | v0.1 | Risk | Phase |
|---|---|---|---|---|
| F1.9 | `GazeController` (still, return, glance, re-acquire) | ❌ | Med | W1, W2 |
| F2.9 | Springs, anticipation, fade-in at 70 %, 150 ms reduce-motion ease | ❌ | Med | W1, W2 |
| F2.10 | Voice modes of the Island | 🟡 one Windows-only mode, not from macOS (DECISIONS W-20) | Med | W1, W5 |
| F7.3 | `Bored`, wake sequence | ❌ | Low | W1, W2 |
| F12 | Ask AI (Keychain on macOS, Credential Manager here) | ❌ | Med | W1, W4 |
| F13 | Voice, `Speaking`, wake word, `ask_claude` | 🟡 Gemini Live and computer use added ahead of the plan at the owner's request; no wake word, no `ask_claude`. Never run on Windows or against Google | **High** | W1, W5 |
| F14 | Bottom dock, `TaskbarVisibilityPolicy` | ❌ | **High** | W1, W6 |
| F15 | Wallpaper | ❌ | **High** | W7 or Parking Lot |
| F17 | `DistributionDefaults` and its tests | ❌ | Low | W1 |

**Consequence for W1:** rows in section 1 can be ported now. Rows in section 2 should wait for the pushed macOS code; porting them from prose would create a second spec.

## 3. Constants

"Handoff" is the number in `docs/HANDOFF-windows.md` §14 where it differs or is unverifiable.

### Face and expressions

| Name | Swift | Source | C# v0.1 | Match |
|---|---|---|---|---|
| Expression transition | 0.24 s | `Core/FaceAnimator.swift:52` | 0.24 | ✅ |
| Max frame dt | 0.05 s | `:53` | 0.05 | ✅ |
| Look rate / reduced / reduced scale | 7.5 / 14 / 0.6 | `:54-56` | same | ✅ |
| Look range | 420 | `:57` | 420 | ✅ |
| Notice radius / rate | 170 / 6 | `:58-59` | same | ✅ |
| Cursor stays "fresh" | 8 s | `:60` | 8 s | ✅ |
| Click pulse decay | 2.8 | `:61` | 2.8 | ✅ |
| Idle max dt | 0.15 s | `:66` | none | ❌ |
| Idle wander | every 4–12 s, 1.0–2.2 s long, 35 % blink | `:169-173` | same | ✅ |
| Frame demand | 10 / 20 / 30 Hz / full | `:41-48,209-228` | none | ❌ |
| Blink / double-blink chance / double-blink delay | 0.16 s / 0.12 / 0.18 s | `Core/BlinkScheduler.swift:6-8` | same | ✅ |
| Blink interval | 2.4 s + up to 3.6 s; sleepy ×1.8; first 1.5 s | `:9-16` | same | ✅ |
| Minimum hold | 0.25 s | `Core/ExpressionStateMachine.swift:20` | 0.25 | ✅ |
| Priorities | ambient 5, cursor 10, music 20, activeTask 30, systemStatus 35, **userAction 38**, userClick 40, preview 45, newMessage 50, reminder 60, error 70 | `Core/RobotExpression.swift:31-41` | same without 38 | 🟡 |
| `Copied` face | eyeWidth 1.05, eyeHeight 0.95, bottomCut 0.5, offsetY −0.03, glow 1.3, brightness 1.15, check, `#34D399` | `Core/FaceParameters.swift:108-110,66` | none | ❌ |
| Assistant 32, voice 55 | not in ref | n/a | voice 55 added | NO SPEC |
| Gaze 1.2 s / 400 ms / 4–9 s, 30 %, 0.6 s / 150 ms | not in ref | n/a | none | NO SPEC |

### Island

| Name | Swift | Source | C# v0.1 | Match |
|---|---|---|---|---|
| Collapsed / hover width / panel | 190×34 / 360 / 640×420 | `Core/AppSettings.swift:36-40` | same | ✅ |
| Alert bar height | 58 | `Core/IslandMode.swift:19-27` | 58 | ✅ |
| Alert width | max(hover, 400) | `:60` | same | ✅ |
| Face width | clamp(W × 0.6, 80, 160), else 124 | `:51` | same | ✅ |
| Expanded collapse delay | at least 0.9 s | `:89` | same | ✅ |
| Auto-hide delay / peek / side margin / edge | 2.5 s / 4 / 40 / 8 | `:156-161` | same | ✅ |
| Snap center / top | 18 / 14 | `:199-200` | same | ✅ |
| Resize easing | BackEase 0.22, grow 360 ms, shrink 240 ms | `:227-229` | same | ✅ |
| Slide | 260 ms | `App/Island/IslandController.swift:427` | 260 | ✅ |
| Tick / slow tick beyond 300 pt | 30 Hz / 10 Hz | `:65-69` | always 30 Hz | 🟡 |
| Hover delay / auto-collapse | 120 / 700 ms | `Core/AppSettings.swift` | same | ✅ |
| Springs, anticipation 1.03, fade-in 70 %, voice widths | not in ref | n/a | none | NO SPEC |

### Companion, reminders, system, settings

| Name | Swift | Source | C# v0.1 | Match |
|---|---|---|---|---|
| Sleep after | 5 min | `App/Services/CompanionBrain.swift:13` | 5 min | ✅ |
| Preview | 3 s | `:16` | 3 s | ✅ |
| Brain tick | 150 ms | `:39` | same | ✅ |
| Click → `Surprised` | 0.45 s | `:50` | same | ✅ |
| Reminder approaching face | 3 s | `:63` | same | ✅ |
| Minimum busy time | 0.8 s | `:92` | none | ❌ |
| Cursor near → `Happy` hold | 1.5 s | `:15,123-125` | none | ❌ |
| Copied face / copy throttle | 1.2 s / 0.8 s | `Core/ActivityLogic.swift:20`, `App/Services/ActivityWatcher.swift:22` | none | ❌ |
| App launch timeout | 8 s | `Core/ActivityLogic.swift:55` | none | ❌ |
| Partial download extensions | crdownload, download, part, partial, opdownload | `Core/ActivityLogic.swift:40` | none | ❌ |
| Reminder approach / snooze / check | 5 min / 5 min / 10 s | `App/Services/ReminderService.swift:9-11` | same | ✅ |
| Low battery | **≤ 15 %** (handoff says < 15 %) | `Core/ControlCenterLogic.swift:178` | ≤ 15 % | ✅ |
| System monitor interval | 30 s, 2 s while visible | `App/Services/SystemMonitor.swift:13-14` | same | ✅ |
| Game check | 1.5 s | `App/Services/GameModeService.swift:11` | same | ✅ |
| Settings save debounce | 500 ms | `App/Services/SettingsStore.swift` | 500 ms | ✅ |
| 16 numeric clamps, shared defaults | see file | `Core/AppSettings.swift:22-96` | same | ✅ |
| `reactToCopy`, `reactToAppLaunch`, `reactToDownloads`, `lastTab` | true, true, false, "Home" | `Core/AppSettings.swift:63-70` | none | ❌ |
| Schema version | 2 | `Core/AppSettings.swift:20` | 1 | ❌ |
| Bored 60 s, wake 0.3 s → 2.5 s | not in ref | n/a | none | NO SPEC |

All Ask, voice and dock constants in handoff §14 are **NO SPEC** at this ref.

## 4. Tests

| macOS suite | Tests | Ported | Not applicable on Windows |
|---|---|---|---|
| ExpressionStateMachine | 14 | 14 | |
| ReminderAndSettings | 9 | 9 | |
| FaceAnimation | 28 | 27 | `spacingOverridePlacesEyesInNotchEars`: notch |
| FrameDemand | 9 | 9 | |
| IslandMode | 20 | 16 | `notchWidensAndAddsInfoRow`, `expandedPlacementKeepsNotchCentered`, `topEdgeOverlappingNotchSnapsToNotch`: notch. `legacyMonitorIDIsMigrated`: a key only early macOS builds wrote |
| IslandLayout | 5 | 3 | `notchIsWrappedWithEars`, `movedIslandIgnoresNotch`: notch |
| ControlCenterLogic | 14 | 13 | `memoryLikeActivityMonitor`: Windows reports memory use directly |
| MediaLogic | 9 | 4 | `parsesSpotifyWithMillisecondDurationAndArtwork`, `parsesMusicSecondsAndPaused`, `stoppedEmptyOrGarbageIsIdle`, `onlyRunningPlayersAreQueried`, `errorCodesMap`: AppleScript |
| ActivityLogic | 6 | 6 | |
| **Total** | **114** | **101** | **13** |

Two tests are ported in part: carbon masks and symbols in `parsesCommonForms`, and poll intervals in `pollingAndExpression`, exist only on macOS.

The C# suite has 297 test cases (a theory counts once per data row). `ParityTests` read the Swift files and compare constants, priorities, enum names, every face and the settings defaults and ranges, so a change on macOS fails the Windows tests.

## 5. v0.1 defects found by reading the code

None is a proven startup crash, so W0 fixed none of them.

| ID | Defect | Where | Phase |
|---|---|---|---|
| D1 | The hotkey registers, but nothing subscribes to `Pressed`, so it does nothing | `GlobalHotkey.cs:15` | **Fixed in W1**, not yet seen on Windows |
| D2 | If the user clicks the face during an alert and resolves the reminder in the panel, `_currentAlert` is never cleared and **no later reminder alert shows until restart** | `IslandWindow.xaml.cs:420,617,638` | **Fixed in W1** (`AlertQueue`, regression test), not yet seen on Windows |
| D3 | Hotkey parser: digits map to the wrong key, bare F-keys are refused, Shift+letter is accepted, a startup registration failure is not shown | `GlobalHotkey.cs:34-54` | **Fixed in W1**; a startup failure is only logged. The AltGr check needs the layout lookup in W3 |
| D4 | A global low-level mouse hook is installed by default; handoff §5.2 and §7.8 forbid it | `GlobalMouseHook.cs` | **Fixed in W2** (file deleted; `GetAsyncKeyState` on the cursor tick) |
| D5 | The face renders on every frame while visible; idle CPU is unmeasured | `RobotFace.cs` | **Fixed in W2** (`FramePacer`, `FaceVisualKey`); the 2 % budget is still to be measured on Windows |
| D6 | `JsonFileStore` does not catch IO errors (possible startup failure if the file is locked); one bad enum resets all settings | `JsonFileStore.cs` | **Fixed in W1** |
| D7 | Topmost is re-asserted every 5 s, which fights other topmost windows | `IslandWindow.xaml.cs:499-503` | **Fixed in W2** (only after a foreground change) |
| D8 | No handling of display change, sleep, lock or resume | `IslandWindow.xaml.cs` | **Code in W2**, not run: Wine cannot simulate it |
| D9 | Changing the monitor in Settings resets only the horizontal offset | `SettingsPanel.cs` | W3 |
| D11 | Placing the window throws when the panel is wider than the monitor (large panel setting on a small, scaled display). `IslandPlacement` in Core handles it | `IslandWindow.xaml.cs` (`PlaceWindow`) | **Fixed in W2**, seen under Wine |
| D10 | No application icon in the exe | `DeskBot.App.csproj` | W8 |
| D12 | Icon buttons drew empty boxes: the app-wide `TextBlock` style replaced the icon font inside every button | `Styles.xaml` | **Fixed in W2**, seen under Wine |
| D13 | An exception in a tray menu handler bypassed the WPF handler and could end the app | `App.xaml.cs` | **Fixed in W2**, seen under Wine (error face) |
| D14 | Hover text was cut at the left edge; scroll bars and the display list were white | `IslandWindow.xaml`, `Styles.xaml` | **Fixed in W2**, seen under Wine |
| D15 | Windows limits a window to about the screen size, so a wide panel was shifted off the edge | `IslandWindow.xaml.cs` (`WM_GETMINMAXINFO`) | **Fixed in W2**, seen under Wine |

D12 to D15 were found by running the app. They sit in WPF code that the Core test project cannot load, so they have no automated regression test; the W2 checklist in `docs/QA-windows.md` covers them.

## 6. Documentation versus code

- `README.md` marks Windows features ✅ "actually works", but v0.1 has never run on Windows. The hotkey row is wrong (D1).
- `README.md` says 108 macOS tests; the code has 114. The handoff says 269.
- Handoff §5.4 says settings live under `%LocalAppData%\DeskBot\`. v0.1 stores settings and reminders in `%AppData%\DeskBot\`; only logs are in `%LocalAppData%`. See DECISIONS W-8.
- Handoff §6 F1 calls the click `Surprised` hold 450 ms and F6 "under 15 %"; the first matches, the second is ≤ 15 % in code.
- Handoff §6 F2 says expanded and alert "keep their macOS easing" and collapsed ↔ hover uses springs. At this ref every transition uses BackEase.

## 7. macOS follow-ups (reported, not changed)

1. Push the commits after `fa58df4`; they exist on one machine only.
2. One invalid enum value resets every setting, as on Windows (D6).
3. Handoff F12 asks for an extra system-prompt paragraph when thinking is disabled; check it once M7 is pushed.

## 8. Windows-only extras in v0.1

Right-click menu on the Island · music glyph and reminder dot while collapsed · browser media and seek (through GSMTC) · `Error` face after an unhandled exception · Mood and Theme menus in the tray · relative time and upcoming list on Home. Recommendation: keep; none conflicts with the product identity.

## 9. Package versions (latest stable on nuget.org, checked in W0)

| Package | Repo | Latest | Needed from |
|---|---|---|---|
| CommunityToolkit.Mvvm | 8.4.0 | 8.4.2 | now |
| Microsoft.Extensions.DependencyInjection | 10.0.0 | 11.0.1 | now; stay on 10.x with .NET 10 |
| Anthropic | none | 13.24.0 | W4 |
| NAudio.WinMM | 3.4.0 (MIT) | 3.4.0 | added for voice |
| Microsoft.ML.OnnxRuntime | none | 1.32.0 | W5 |
| Velopack | 1.2.161 | 1.2.161 | Added early (W-25) |

No known vulnerable packages in the current tree. Licenses of the new packages are to be checked when each is proposed.
