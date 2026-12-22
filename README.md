# DeskBot (MON BOT)

> Windows desktop-ийн дээд хэсэгт амьдардаг жижигхэн дижитал амьтан. Cursor-ыг чинь нүдээрээ дагаж, анивчиж, сэтгэл хөдлөлөө илэрхийлнэ. Түүн дээр дарахад хөгжим, reminder, тохиргоо зэрэг хэрэгслүүд Dynamic Island хэлбэрээр нээгдэнэ.

**DeskBot бол JARVIS биш.** Чимээгүй, өхөөрдөм, хэрэглэгчид саад болдоггүй. Дуугаар ярих, компьютер удирдах нь сонголт: key тавих хүртэл унтраалттай, AI-гүй байсан ч robot өөрөө сонирхол татахуйц байх ёстой.

## Ажиллуулах

### Суулгах (хамгийн хялбар)
1. [monbot-releases](https://github.com/naranbaatartuvshintaivan-sudo/monbot-releases/releases)-ээс `MonBot.Desktop-win-Setup.exe`-г татаад ажиллуулна (admin эрх, .NET хэрэггүй). Үүнээс хойш шинэ хувилбар өөрөө суудаг, дахин татах шаардлагагүй.
2. SmartScreen "Windows protected your PC" гэвэл → **More info → Run anyway** (код sign хийгээгүй учир).
3. Robot дэлгэцийн дээд төвд гарч ирнэ. Tray icon (хар pill, 2 cyan нүд) → баруун товч → бүх тохиргоо, **Exit**.

### API key тавих (2 минут, ярихад л хэрэгтэй)
1. Robot дээр click → **Voice** таб.
2. **Key авах** → Google AI Studio дээр key үүсгээд хуул.
3. **1. API KEY-ГЭЭ ЭНД ТАВЬ** гэсэн нүдэнд Ctrl+V → **Хадгалах**. ✓ гарвал болсон.
4. Компьютероо удирдуулах бол 2-р картын унтраалгыг асаа.
5. `Ctrl+Alt+V` дараад ярь. Жишээ нь: *"Notepad нээгээд сайн уу гэж бич"*.

⚠️ Key-г код, chat, GitHub, screenshot-д **бүү тавь**. Апп түүнийг зөвхөн Windows Credential Manager-т хадгална.

### Source-оос
```powershell
# .NET 10 SDK шаардлагатай
dotnet build -c Release
dotnet run --project src/DeskBot.App
dotnet test                                   # 304 unit test

# Installer: build/pack-windows.sh (docs/RELEASE-windows.md). Суулгалгүй турших ганц exe:
dotnet publish src/DeskBot.App -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64
```

### macOS (Swift, native)
macOS 14+ (Apple Silicon), Command Line Tools хангалттай (Xcode шаардлагагүй).
```bash
cd macos
swift build && scripts/test.sh               # 108 test
scripts/bundle.sh                            # → build/DeskBot.app (ad-hoc sign)
open build/DeskBot.app
```
- Menu bar icon → тохиргоо, **Quit**. Control center: `⌃⌥Space`.
- Хөгжим: Spotify / Apple Music тоглож байхад анх удаа **Automation** зөвшөөрөл асууна (System Settings → Privacy & Security → Automation). Browser-ийн audio дэмжигдэхгүй.
- Notarize хийгээгүй тул өөр Mac руу хуулбал: баруун товч → **Open**.
- Дэлгэрэнгүй: [`macos/README.md`](macos/README.md).

## Хэрэглэх

| Үйлдэл | Үр дүн |
|---|---|
| Mouse-аа хөдөлгөх | Нүд cursor дагана. Ойртоход нүд томорч, гэрэлтэж, нэг анивчина |
| Island дээр hover | Өргөсөж цаг + now playing харуулна |
| Robot дээр click | Гайхсан reaction + control center нээгдэнэ |
| Чирэх | Байрлал солих (дэлгэц хооронд ч болно). Төв/дээд ирмэгт соронзон мэт наалдана |
| Баруун click | Pin, байрлал түгжих/reset, нуух, хаах |
| `Ctrl+Alt+Space` | Control center нээх/хаах (Settings-ээс солино) |
| `Ctrl+Alt+V` | Ярьж эхлэх / зогсоох (Gemini key хэрэгтэй) |
| `Esc` | Panel хаах |
| Хаа нэгтээ click | Robot тийшээ хальт харна |

## Robot-ийн зан төлөв (automation rules)

| Нөхцөл | Expression |
|---|---|
| Spotify / browser-т дуу тоглоход | Music (∩ нүд + ноот) |
| Reminder 5 мин дутуу | Reminder (3 сек) |
| Reminder-ийн цаг болоход | Reminder + Alert bar (Snooze/Done) |
| Battery ≤ 15%, цэнэглээгүй | LowBattery (amber) |
| 5 мин хөдөлгөөнгүй | Sleepy (zzz) |
| Fullscreen тоглоом/видео | Robot нуугдана, animation зогсоно |
| App-д алдаа гарахад | Error (4 сек) |

Priority: `Error > Reminder > NewMessage > Preview > UserClick > Battery > ActiveTask > Music > Cursor > Ambient > Mood`. Бага priority руу буухдаа 250ms hold хийж анивчилтаас сэргийлнэ.

## Feature статус (бодитоор ажилладаг эсэх)

| Feature | Статус |
|---|---|
| Transparent, click-through, always-on-top island | ✅ |
| Robot face engine — 15 expression, 7 theme, 4 eye shape | ✅ vector, static зураг байхгүй |
| Global cursor tracking (GetCursorPos), multi-monitor + per-monitor DPI | ✅ |
| Санамсаргүй анивчилт, давхар анивчилт, idle эргэн тойрноо харах | ✅ |
| Collapsed / Hover / Expanded / Pinned / Auto-hide / Alert | ✅ |
| Drag + snap, monitor сонголт, top offset | ✅ |
| Music — GSMTC (Spotify, Chrome, Edge…), art, seek, prev/next | ✅ session байхгүй бол "Nothing playing" (хуурамч дуу харуулахгүй) |
| Reminders + сарын calendar (local JSON, timezone зөв) | ✅ |
| CPU / RAM / Battery | ✅ |
| Game mode (fullscreen илрүүлэх) | ✅ |
| Global hotkey, Startup with Windows, Tray | ✅ |
| Installer, автомат шинэчлэлт | ⚠️ Wine дээр ажилласан, Windows дээр **шалгаагүй** ([заавар](docs/RELEASE-windows.md)) |
| Settings persistence (atomic write, эвдэрвэл backup + default) | ✅ |
| Reduced motion, Performance mode | ✅ |
| Gemini Live-аар ярих, computer use | ⚠️ Хуурамч серверээр, Wine дээр шалгасан. Жинхэнэ key, микрофон, Windows дээр **шалгаагүй** ([QA](docs/QA-windows.md)) |
| Widgets, Clipboard, Focus, File Shelf, Apps, Quick Code, Notifications tab | ⏳ [ROADMAP](docs/ROADMAP.md) |
| Google Calendar OAuth | ⏳ ROADMAP — local reminder ажиллаж байна |
| Light mode | ⏳ |

## Privacy

- Бүх өгөгдөл local: `%AppData%\DeskBot\settings.json`, `reminders.json`. Log: `%LocalAppData%\DeskBot\logs`.
- Keyboard input **уншихгүй** (hotkey нь `RegisterHotKey` — зөвхөн тэр хослолыг Windows мэдэгдэнэ).
- Mouse hook **байхгүй**. Click-ийн тийш харахын тулд cursor-ын байрлал, товчны төлөвийг л үе үе шалгана. Settings → "Хаана ч click хийхэд тийш харах"-аар унтраана.
- Суулгасан хувилбар өдөрт 1 удаа GitHub-аас шинэ хувилбар байгаа эсэхийг шалгана (Settings-ээс унтраана). Gemini key тавиагүй бол үүнээс өөр сервер рүү хандахгүй. Driver суулгахгүй, admin эрх шаардахгүй.
- **Ярьж байх үед** микрофоны дуу Google руу явна. 8 секунд чимээгүй бол өөрөө унтарна. Бичлэг хадгалахгүй.
- **Computer use ажиллаж байх үед** үндсэн дэлгэцийн зураг Google руу явна. Диск рүү бичихгүй. Нууц үг, банкны цонхоо эхлээд хаа.
- Gemini-ийн үнэгүй багцад илгээсэн дуу, зургийг Google бүтээгдэхүүнээ сайжруулахад ашиглаж, хүн уншиж болно ([нөхцөл](https://ai.google.dev/gemini-api/terms)). Төлбөртэй багцад тэгдэггүй.

## Архитектур

```
src/
  DeskBot.Core/                 # Платформоос хамааралгүй, бүрэн test-тэй
    Expressions/                # Expression, ExpressionStateMachine, FaceLibrary, EyeMath
    Settings/AppSettings.cs     # ObservableObject → real-time preview
    Reminders/ReminderBook.cs   # Цэвэр логик
    Storage/JsonFileStore.cs    # Atomic save, corruption fallback
  DeskBot.App/                  # WPF, .NET 10, net10.0-windows10.0.19041
    Infrastructure/Windows/     # P/Invoke, Monitors, ForegroundProbe, Hotkey, SingleInstance, Startup
    Services/                   # Media(GSMTC), SystemMonitor, Reminder, Settings, CompanionBrain, Tray
    UI/Controls/RobotFace.cs    # RobotFaceEngine — control center-оос бүрэн тусдаа
    UI/Windows/IslandWindow     # Dynamic Island
    Features/                   # ControlCenter + Home, Music, Reminders, Face, Settings
tests/DeskBot.Core.Tests/       # xUnit
```

Шинэ module нэмэх: `Features/<Name>/` дотор `IFeaturePanel` хэрэгжүүлсэн UserControl бичээд `ControlCenterView`-ийн registry-д нэг мөр нэмнэ.
