# Windows decisions

Status: the owner gave the go-ahead for W1 after a summary of W-2 to W-6, and chose **SmartDodge** for W-1 on 2026-12-22. W-6 can change until the first public release.

## A. Decisions for the owner

| ID | Question | Recommendation | Why | Reversible |
|---|---|---|---|---|
| W-1 | Island default | **SmartDodge** (chosen by the owner) | Windows has no notch or menu bar. An always-visible Island covers the title bar and browser tabs of every maximized window | Yes, a setting |
| W-2 | Bottom dock default | **OFF** | The Windows taskbar already owns the bottom edge; two bars collide (§7.7) | Yes, a setting |
| W-3 | Wallpaper | **Parking Lot** until it appears in the pushed macOS code | It is not in the spec ref, and the desktop window layout differs between Windows builds | Yes |
| W-4 | Names | Installer and Start menu: **MONBOT**. In-app strings follow macOS (English) | One set of strings. Note: this replaces v0.1's mostly Mongolian strings | Yes |
| W-5 | First release | **0.3.0** | v0.1 was never released; 0.2 is used for the old roadmap tabs | Yes, before release |
| W-6 | Velopack `packId` | **`MonBot.Desktop`** | See below | **No, not after the first public release** |

**W-6, the trap.** Velopack installs to `%LocalAppData%\{packId}` and uninstall deletes that whole folder ([install location](https://docs.velopack.io/packaging/operating-systems/windows), [uninstall](https://docs.velopack.io/integrating/uninstalling)). v0.1 already writes logs to `%LocalAppData%\DeskBot\logs`, and the handoff puts voice reports there too. A `packId` of `DeskBot` would mix the app with its data and delete the data on uninstall. Any other id avoids this.

## B. Engineering decisions

**W-7 Spec gaps.** Port only what the spec ref contains. Features marked NO SPEC in PARITY.md wait for the macOS commits. If they are never pushed, the owner decides whether the handoff text becomes the spec.

**W-8 Settings path.** Keep `%AppData%\DeskBot\` for settings and reminders. That is where v0.1 really stores them, so old files survive as the handoff intends. Logs stay in `%LocalAppData%\DeskBot\logs`.

**W-9 Global click reaction without a hook.** Replace `WH_MOUSE_LL` with a `GetAsyncKeyState` check on the existing cursor tick. It can miss a click shorter than one tick; that is acceptable for a cosmetic glance.

**W-10 D1 and D2 early.** Both are small and both break an advertised feature. Recommendation: fix them first in W1, with a regression test for D2 once the alert queue is in Core.

**W-11 Visibility setting.** `SmartDodge` (default on) is a new Windows-only key next to the macOS key `AutoHide`; AutoHide wins when both are on, both off means always visible. No migration is needed.

**W-12 SmartDodge timing.** Tucks at once when a window takes the place, reveals after the cursor rests 150 ms at the top edge, tucks again after 2.5 s. The rest time is a guess borrowed from the dock design: without it, reaching for a browser tab would reveal the Island. Tune it on a real PC in W2.

**W-13 Alerts, one difference from macOS.** When the user opens an alert, does not answer it and a new reminder fires, the unanswered alert comes back. On macOS the new reminder waits unseen.

**W-14 Hotkey keys.** Accepted: letters, digits, F1 to F12, Space, Enter, Tab, Esc, as on macOS. v0.1 also took other WPF key names; such a saved hotkey falls back to the default.

**W-15 Clipboard marks.** `CanIncludeInClipboardHistory` and `CanUploadToCloudClipboard` hold a yes/no value. The value is not read; their presence alone suppresses the ✓.

**W-16 Wine as the cloud check.** The real exe is started under Wine 9 in the Linux container to catch crashes and layout faults early. It proves neither Windows behavior nor performance: Wine draws in software, has no media sessions, and used stand-in fonts and icons.

**W-17 Own drag.** `DragMove` is replaced by mouse capture plus `SetWindowPos`, so the Island uses one physical-pixel path for placing and dragging.

**W-18 Second launch.** A second start signals the first one through a named event, which opens the Control Center, and then exits.

**W-19 Simulations.** The tray's Simulate submenu exists only in Debug builds, as on macOS. The test zip is a Release build and does not have it.

**W-20 Voice before its phase.** The owner asked for Gemini Live and computer use before W3 and W4. The macOS voice code is not in the repository, so this is a Windows design; compare it with macOS once that is pushed. Left out: wake word, reconnecting, `ask_claude`. `Ctrl+Alt+V` starts and stops a conversation, no key is held.

**W-21 Two models.** Computer use is not a Live tool. The Live model calls our function `control_computer`, and `ComputerAgent` runs that task with `generateContent`. Model names are settings, so a retired model needs no new build.

**W-22 The key.** Pasted once in the Voice tab, checked with a free request, stored in Credential Manager (`DeskBot/gemini-api-key`). It travels in the `x-goog-api-key` header, never in an address. Google's page for the WebSocket shows only `?key=`, so **the header on the WebSocket must be confirmed with a real key** (QA V-3). Builds other than Debug cannot be pointed at another server.

**W-23 Computer control is off until switched on.** Then:
- The user must allow: every step Gemini marks `require_confirmation` (and any mark we do not know), typing or Enter in a terminal or the Run box, and Shift+Delete. A step Gemini blocks ends the task.
- Moving the mouse more than 40 pixels, the Stop button or `Ctrl+Alt+V` ends it. Limits: 40 turns, 5 minutes.
- The agent's clicks pass through the Island, so it cannot press Allow. The permission holds only while the same window is in front.
- Only `http` and `https` addresses are opened.

This lowers the risk that text on a web page gives the robot orders; it does not remove it. The robot has the user's own rights.

**W-24 Half-duplex.** While the robot speaks, silence is sent instead of the microphone, so it does not answer itself through the speakers. The user cannot talk over it.

**W-25 Updates before W8.** The owner asked not to delete and download the app for every version. The Velopack installer and updater of W8 come early; signing, the soak test and `INSTALL-MN.md` stay in W8. One check per day (can be switched off), download in the background, installed when the app closes. No pop-up: Settings and the tray menu show it.

**W-26 Update address.** Fixed at build time to the public repository `monbot-releases`, which holds binaries only, so the source repository can become private and no token is inside the app. See `docs/RELEASE-windows.md`.

**W-27 Pack script in Bash,** not PowerShell as in the handoff: the same script runs on the Windows runner (Git Bash) and in the Linux container, where it was tested.

## C. Designs for the Windows-only problems (handoff §7)

1. **No notch.** `IslandVisibilityPolicy` in Core. Input: mode, pinned, foreground window bounds and maximized state, Island rect, cursor, time. Output: shown, tucked or hidden. SmartDodge tucks when the foreground window on the same monitor is maximized or overlaps the Island rect. Tucked = the existing 4 DIP peek strip, click-through. Reveal: top-edge dwell, hotkey, or an alert. Never tucks while expanded, in an alert or pinned. Reuses the auto-hide constants (2.5 s, edge 8, margin 40).
2. **DPI and monitors.** `IslandPlacement` in Core works in physical pixels plus a scale, returns a physical rect. Tests: 100/125/150/175 %, negative origins, removed monitor. Remember the monitor by device interface path (`EnumDisplayDevices`), fall back to primary. Re-place on `WM_DISPLAYCHANGE` and `WM_DPICHANGED`.
3. **Focus.** Store `GetForegroundWindow` just before expanding. On collapse, restore it only if the Island still has focus; if the user clicked another window, leave focus there.
4. **Topmost and fullscreen.** Set topmost on show and after a foreground change, not on a timer. Hide for D3D fullscreen, presentation mode, or a foreground window that covers the Island's monitor.
5. **Explorer restart.** WinForms `NotifyIcon` is expected to re-add itself on `TaskbarCreated`; QA step S14 checks it. Add our own handler only if it fails.
6. **Sleep, lock, resume.** `SystemEvents.PowerModeChanged` and `SessionSwitch`: pause rendering and polling; on resume, check reminders once and re-place the window.
7. **Bottom edge.** Option (a) only: `ABM_SETSTATE` auto-hide with a pending-restore record written first. Option (b) needs a separate decision.
8. **SmartScreen and antivirus.** Unsigned for now. No hooks (W-9), no injection, no elevation. Smart App Control blocks unsigned apps with no override; document it, never work around it.
9. **Keyboard layouts.** `HotkeySpec` in Core takes a "types a character" function; the app supplies it through `ToUnicodeEx` for the active layout. The default `Ctrl+Alt+Space` must be tested with the Mongolian layout.
10. **Energy saver.** Performance cap (30 fps) while energy saver is on, without changing the user's setting.
11. **Windows 10 and 11.** One code path. Windows 11 is required for sign-off; Windows 10 22H2 is tested if a machine is available.
