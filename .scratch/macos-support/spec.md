# Спецификация: Поддержка macOS

**Status:** ready-for-agent

## Problem Statement

Приложение собирается и публикуется для Android, Windows и Linux. На macOS
пользователь не может ни собрать, ни скачать готовую Сборку из GitHub Releases,
хотя Avalonia официально поддерживает macOS-десктоп. Добавление macOS упирается
в платформенные различия: на macOS нет freedesktop D-Bus для уведомлений,
нативные API (планирование уведомлений, автозапуск, удержание окна) требуют либо
подписанного `.app`-бандла, либо отдельного TFM `net10.0-macos`, который нельзя
собрать на Linux; а ADR-0015 прямо выводит macOS из области и требует, чтобы все
Сборки собирались с одной ОС — Linux.

Нужно сделать macOS четвёртой целевой платформой: Сборка и Релиз наравне с
остальными, с честным ограничением функций тем, что реально даёт платформа без
платного аккаунта разработчика Apple.

## Solution

1. **Архитектура — Path B.** Desktop остаётся на `net10.0` и публикуется
   `-r osx-arm64` и `-r osx-x64` кросс-публикацией с Linux: Avalonia.Native и
   Skia приходят из runtime-паков по RID, `UsePlatformDetect()` на старте
   выбирает macOS-бэкенд. Инвариант ADR-0015 «все Сборки собираются на Linux»
   сохраняется, `dotnet test` не ломается. Никакого `net10.0-macos` и workload
   `macos`.
2. **Платформенные seams.** В `PlatformKind` добавляется `MacOS`, `DetectPlatform`
   различает `OperatingSystem.IsMacOS()`, композиция `Program` получает macOS-ветки.
3. **Фичи — паритет с Linux.** Напоминания таймерами в процессе + показ через
   `osascript`; трей через существующий Avalonia `TrayIcon`; автозапуск через
   LaunchAgent plist; single instance без изменений; keep-screen-on — noop;
   строгий режим честно выключен.
4. **Поставка.** `.app`-бандл собирается в CI на Linux и кладётся в zip; два
   архива `osx-arm64` и `osx-x64`; unsigned (как Windows без Authenticode).
5. **Документация и проверка.** ADR-0016, правка ADR-0015, README, чек-лист
   `docs/agents/macos-verification.md`, `GLOSSARY.md`; ручная проверка на реальном
   Mac перед первым Релизом.

Один PR, версия 2.1.0, один Релиз.

## User Stories

1. Как пользователь macOS на Apple Silicon, я хочу скачать `…-macos-arm64.zip`
   из последнего Релиза, распаковать `.app` и запустить приложение, не собирая
   его из исходников.
2. Как пользователь macOS, я хочу получать напоминание об отдыхе, пока
   приложение запущено, и видеть честное объяснение, что после выхода
   напоминаний нет.
3. Как пользователь macOS, я хочу значок в строке меню и в Dock, чтобы
   приложение продолжало работать в фоне и его можно было вернуть.
4. Как пользователь macOS, я хочу, чтобы приложение запускалось при входе в
   систему, если я включил автозапуск.
5. Как пользователь macOS, я хочу нативное поведение окна: закрытие окна не
   завершает приложение, выход — через Cmd+Q или «Выход» в строке меню.
6. Как пользователь macOS, я не хочу видеть неработающие переключатели: строгий
   режим должен быть честно выключен с пояснением.
7. Как владелец, я хочу, чтобы macOS-Сборка публиковалась в том же Релизе и с той
   же нумерацией, что Android, Windows и Linux, и проверялась по `SHA256SUMS.txt`.
8. Как владелец, я хочу, чтобы macOS-Сборка по-прежнему собиралась на Linux-раннере
   и не требовала платного аккаунта Apple.
9. Как разработчик, я хочу, чтобы `dotnet test` на Linux по-прежнему собирал всё
   решение и прогонял тесты, включая macOS-логику оболочки на фейках.
10. Как агент, я хочу тикеты с однозначными критериями, чтобы выполнить работу без
    догадок.

## Tickets

- [01: PlatformKind.MacOS, детект и композиция](issues/01-platformkind-i-kompoziciya.md)
- [02: Трей, нативное меню и жизненный цикл](issues/02-trey-menyu-i-zhiznenny-cykl.md)
- [03: macOS-напоминания и честный статус](issues/03-macos-napominaniya.md)
- [04: Автозапуск через LaunchAgent](issues/04-macos-avtozapusk-launchagent.md)
- [05: Строгий режим выключен и тексты настроек](issues/05-strogiy-rezhim-i-teksty.md)
- [06: .app-бандл, иконка и поставка](issues/06-app-bendl-i-postavka.md)
- [07: Сборка и Релиз macOS](issues/07-sborka-i-reliz-macos.md)
- [08: Версия 2.1.0](issues/08-versiya-2-1-0.md)
- [09: Документация: README, чек-лист, ADR и глоссарий](issues/09-dokumentaciya-adr-i-glossariy.md)
- [10: Ручная проверка Релиза 2.1.0](issues/10-ruchnaya-proverka-reliza.md)

Порядок: 01 → 02/03/04/05; 06 после 01; 07 после 06; 08 после 01–07; 09 после
01–07; 10 после 08, 09 и мержа PR.

## Implementation Decisions

### Границы платформы

- Целевые платформы: Android, Windows, Linux, macOS. macOS — десктоп Avalonia,
  кросс-публикация `osx-arm64` и `osx-x64` с Linux, self-contained, без
  `net10.0-macos` и workload `macos` (иначе `dotnet test` на Linux не соберёт
  решение).
- В коде оболочки различаются возможности, а не «Windows или нет»: macOS —
  поддерживаемый десктоп (`IsSupported`), но `SupportsStrictMode = false`.
  `TrayNeedsStatusNotifierHost = false` (macOS не проверяет D-Bus-хост, как Windows).
- Поведение Windows, Linux и Android не меняется: существующие экраны, тексты,
  подписи и каналы на этих платформах остаются прежними.

### Платформенные seams и композиция

- `PlatformKind` получает член `MacOS`; `PlatformContext.Kind` выставляет голова.
- `Program.DetectPlatform()`: `if (OperatingSystem.IsWindows()) … if
  (OperatingSystem.IsMacOS()) return MacOS; if (OperatingSystem.IsLinux()) …`.
- `DesktopShell`: `IsSupported` включает `MacOS`; `SupportsStrictMode` — нет;
  `TrayNeedsStatusNotifierHost` — нет; `TrayIconPath` для macOS — PNG
  (`assets/tray_icon.png`); `StartAsync` для macOS идёт по Windows-ветке (трей
  поднимается сразу, без D-Bus-пробы).
- `DesktopWindowActivator`: добавить `MacOS` в разрешение показать окно.
- `Program.CreateServicesAsync`: macOS-ветки в switch'ах уведомлений, автозапуска
  и пробы трея (`trayHostProbe = UnavailableTrayHostProbe`).
- `BuildAvaloniaApp()`: `UseWaylandWithFallback()` не применять на macOS (ветка по
  `OperatingSystem.IsLinux()`); `UsePlatformDetect()` сам выбирает macOS-бэкенд.

### Напоминания на macOS

- Отдельная реализация `MacRestNotificationPlatform : IRestNotificationPlatform`,
  выбираемая в `RestNotificationPlatformSelector` по `PlatformKind.MacOS`.
- Планирование — таймеры в процессе (тот же образец, что
  `LinuxRestNotificationPlatform`): при наступлении срока показывают уведомление
  и вызывают общий `onOpen`. Прошедшее время — `null`; повторный `schedule` того
  же номера заменяет таймер; `cancel`/`cancelAll`/`keepId` — как на других
  платформах.
- Показ уведомления — `osascript -e 'display notification "<body>" with title
  "<title>"'` (запуск через `Process`, без нативных биндингов и без подписи).
  Клик по уведомлению окно не поднимает — это записанное ограничение; окно
  поднимается из трея и по single instance.
- `ReminderStatus.OnlyWhileRunning = true` для macOS: настройки и диагностика
  показывают честную строку «напоминания работают, пока приложение запущено»,
  без Android-блоков разрешений.
- После выхода приложения напоминаний нет; при перезапуске раскладка строится
  заново из документа.

### Трей, меню и жизненный цикл

- Трей — существующий `TrayIconPort` (Avalonia `TrayIcon` → `NSStatusItem`),
  PNG-иконка, те же пункты меню («Открыть приложение», «Завершить рабочий
  день», «Выход»).
- Нативное меню приложения (`NativeMenu` на `Application`) только на macOS: меню
  приложения (About, Quit `Cmd+Q`) и меню Edit (Cut/Copy/Paste/Select All). Quit
  идёт тем же путём, что «Выход» в трее.
- Жизненный цикл: на macOS `ShutdownMode = OnExplicitShutdown` — закрытие окна не
  завершает приложение (нативная модель Dock). Переключатель «Сворачивать в
  трей» на macOS скрыт: жизнь приложения держат Dock + значок в строке меню,
  выход — Cmd+Q или «Выход» в трее.
- Single instance — без изменений (lock-файл + named pipe → Unix domain socket).

### Автозапуск

- `MacLoginItemAutostart : IAutostartPort` — LaunchAgent: файл
  `~/Library/LaunchAgents/com.cugap.work-rest-time-balancer.plist` с
  `ProgramArguments` = путь к бинарнику внутри `.app`, `RunAtLoad = true`.
  Подпись не нужна. При входе в систему окно показывается как обычное видимое.
- Состояние приводится к настройке `launchAtStartup` при каждом старте, как на
  Windows/Linux. `AutostartFactory`/`Program` выбирают macOS-реализацию по
  `PlatformKind.MacOS`.

### Строгий режим и тексты настроек

- `SupportsStrictMode = false` для macOS: переключатель «Строгий режим» виден, но
  неактивен, подпись объясняет «На macOS строгий режим пока недоступен».
- Сохранённый или импортированный `strictMode: true` выключается в ядре при
  старте и импорте с пояснением (как на Linux без хоста трея).
- Подписи трея/автозапуска на macOS не упоминают «панель задач»/«при входе в
  Windows»; переключатель «Сворачивать в трей» скрыт (см. выше).

### .app-бандл и поставка

- Бандл `WorkRestTimeBalancer.app/Contents/{MacOS,Resources}` с `Info.plist`:
  `CFBundleIdentifier = com.cugap.work-rest-time-balancer`,
  `CFBundleName = WorkRestTimeBalancer`, `CFBundleExecutable =
  work_rest_time_balancer`, `CFBundleIconFile = AppIcon`, `LSUIElement = false`,
  `CFBundleShortVersionString`/`CFBundleVersion` из версии и номера сборки.
- Иконка `AppIcon.icns` генерируется из мастера `app_icon.png` (Android) и
  кладётся в `Assets/` и в `Contents/Resources/`.
- Поставка — два архива `…-macos-arm64.zip` и `…-macos-x64.zip`, каждый содержит
  папку `WorkRestTimeBalancer.app`. Unsigned: Gatekeeper требует right-click →
  Open или `xattr -dr com.apple.quarantine` (как SmartScreen на Windows).
- Данные — `~/Library/Application Support/WorkRestTimeBalancer`
  (`SpecialFolder.ApplicationData`), без кода.

### Сборка и CI

- `dotnet publish …Desktop.csproj -c Release -f net10.0 -r osx-arm64
  --self-contained true` (и `-r osx-x64`) с Linux; сборка `.app` из результата —
  скрипт/шаги в CI (копирование в `Contents/MacOS`, `Info.plist`, `AppIcon.icns`,
  `chmod +x` бинарника), упаковка в zip.
- `.github/workflows/check.yml`: новый job `build-macos` на `ubuntu-latest`,
  `needs: check`, условие запуска как у `release`; собирает оба RID, собирает
  `.app`, грузит артефакты. Job `release`: `needs` включает `build-macos`,
  скачивает оба macOS-архива, кладёт в Релиз; `SHA256SUMS.txt` — 5 строк
  (APK, Windows-zip, Linux-tar.gz, macOS-arm64.zip, macOS-x64.zip).
- macOS-Сборка собирается на Linux-раннере: инвариант ADR-0015 «все Сборки на
  Linux» соблюдается; macOS-раннер не нужен (подписи/notarization вне v1).

### Документация

- `docs/adr/0016-macos-kak-celevaya-platforma.md` создан; ADR-0015 дополнен
  (macOS в области, «все Сборки на Linux» сохраняется благодаря Path B).
- README: раздел «macOS» (установка, ограничения), «Ограничения платформ →
  macOS», таблица каталогов данных; `docs/agents/macos-verification.md`.
- `GLOSSARY.md`: «Сборка» и «Релиз» расширены на macOS-архивы.
- Версия `2.1.0` в `Directory.Build.props` — тикетом 08.

## Testing Decisions

- `dotnet test` из корня — единственная автоматическая проверка: собирает решение
  (Path B не добавляет не-Linux TFM, решение собирается на Linux) и гоняет
  `Core.Tests` и `App.Tests`.
- Новая macOS-логика (детект платформы, выбор `MacRestNotificationPlatform`,
  `SupportsStrictMode=false`, скрытие сворачивания в трей, LaunchAgent-автозапуск,
  `ReminderStatus.OnlyWhileRunning`, тексты) покрывается тестами на фейках
  `PlatformKind.MacOS` по образцу Linux-тестов (`DesktopShellLinuxTest`,
  `LinuxRestNotificationPlatformTest`, `FakeDesktopPorts`, `FakeNotificationPlatforms`).
- Реальные `osascript`-уведомления, `NSStatusItem`, LaunchAgent, Dock-поведение и
  показ окна проверяются только руками на реальном Mac (тикеты 10 и
  `macos-verification.md`).

## Out of Scope

- Строгий режим на macOS: нативное удержание окна поверх всех (`NSWindow.Level`,
  `CollectionBehavior`), полноэкранный режим, перехват закрытия во время отдыха.
- Напоминания, переживающие выход приложения (`UNUserNotificationCenter` +
  `net10.0-macos` + подпись).
- Подпись Developer ID и notarization (нужен аккаунт Apple Developer и macOS-раннер).
- `SMAppService`-автозапуск (требует подписанный `.app`).
- Universal-бинарник (`lipo`) и формат `.dmg`.
- Keep-screen-on на desktop (тот же gap, что на Linux).
- Изменение ядра, ритма, экранов отдыха и поведения Windows/Linux/Android.

## Further Notes

- Причина Path B: `net10.0-macos` требует workload `macos`, ставится только на
  macOS, и проект с таким TFM не соберётся `dotnet test` на Linux — это сломало бы
  единственную команду проверки (AGENTS.md). Path B держит всё на `net10.0`.
- Причина `osascript`: на macOS нет freedesktop D-Bus; `UNUserNotificationCenter`
  требует подписанного бандла и mac-TFM, а `NSUserNotification` deprecated.
  `osascript display notification` не требует ни подписи, ни нативных биндингов —
  честный паритет с Linux «пока приложение запущено».
- App Translocation: unsigned quarantined-приложение, запущенное из «Загрузок»,
  получает read-only путь; перед включением автозапуска `.app` нужно перенести в
  `/Applications`, иначе `ProgramArguments` в LaunchAgent укажет не туда.
- `UseWaylandWithFallback()` — расширение пакета `Avalonia.Wayland`; на macOS его
  вызывать нельзя, только `UsePlatformDetect()`.

## Comments

- 2026-12-29: решения приняты в grilling-сессии с владельцем. macOS — четвёртая
  целевая платформа с Релизом наравне с остальными; Path B (`net10.0` +
  osx-RID, кросс-публикация с Linux, инвариант ADR-0015 сохранён); паритет с
  Linux по фичам; напоминания таймерами + `osascript` (только пока запущено, без
  клика); трей Avalonia + нативное меню (Cmd+Q); нативный жизненный цикл
  (`OnExplicitShutdown`, скрыт переключатель сворачивания в трей); автозапуск
  LaunchAgent; строгий режим честно выключен; unsigned `.app` двумя архивами
  (arm64/x64); без платного аккаунта Apple. Реализация не начата; тикеты 01–10
  готовы.
