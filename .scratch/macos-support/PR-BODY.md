# macOS как четвёртая целевая платформа (2.1.0)

Закрывает спецификацию `.scratch/macos-support/spec.md` и тикеты 01–09.
Путь B (ADR-0016): desktop остаётся на `net10.0`, macOS-Сборки кросс-публикуются
с Linux-раннера (`-r osx-arm64` / `-r osx-x64`, self-contained) — инвариант
ADR-0015 «все Сборки на Linux» сохранён, `net10.0-macos` и workload `macos` не нужны.

## Что внутри

- **01** — `PlatformKind.MacOS`, детект, композиция; macOS — поддерживаемый десктоп
  без строгого режима и без D-Bus-пробы трея.
- **02** — трей через существующий `TrayIconPort` (PNG), нативное меню приложения
  (About, Quit `Cmd+Q`, Edit-меню), `ShutdownMode = OnExplicitShutdown` — закрытие
  окна не завершает процесс; переключатель «Сворачивать в трей» на macOS скрыт,
  закрытие окна всегда прячет окно (напоминания живут, пока приложение запущено).
- **03** — `MacRestNotificationPlatform`: таймеры в процессе + показ через
  `osascript display notification` (адаптер в голове, экранирование AppleScript);
  клик по уведомлению окно не поднимает — записанное ограничение;
  `ReminderStatus.OnlyWhileRunning = true`.
- **04** — автозапуск `MacLoginItemAutostart` через LaunchAgent plist
  (`com.cugap.work-rest-time-balancer`, `RunAtLoad`), read-back проверка, XML-экранирование.
- **05** — строгий режим честно выключен (переключатель неактивен с пояснением,
  сохранённый и импортированный `strictMode: true` выключается при старте и импорте);
  тексты настроек macOS без «панель задач»/«при входе в Windows» (seam
  `TrayLivesInMenuBar`).
- **06** — `build/macos/build_app_bundle.sh` собирает unsigned `WorkRestTimeBalancer.app`
  (Info.plist, `AppIcon.icns`, +x) и zip; `AppIcon.icns` сгенерирован из
  `Assets/tray_icon.png` (Android-мастер 48×48 мал для Dock — осознанное отклонение,
  см. тикет 06) и закоммичен.
- **07** — CI: job `build-macos` на `ubuntu-latest`, Релиз публикует оба архива,
  `SHA256SUMS.txt` — 5 строк.
- **08** — версия 2.1.0.
- **09** — README (установка/ограничения/каталоги/Релизы), `docs/agents/macos-verification.md`
  (чек-лист ручной проверки на реальном Mac), правка ADR-0015, ADR-0016 по факту.

## Проверка

`dotnet test` из корня: **294 Core + 409 App, 0 failed** (было 294 + 353).
CI-конвейер отрепетирован локально: кросс-публикация osx-arm64 с Linux, сборка
бандла, 5 ассетов и `SHA256SUMS.txt` в верном формате.

## Отложенное (осознанно)

- Дедупликация `Mac/Linux RestNotificationPlatform` и `Mac/XdgAutostart` —
  рефакторинг трогает замороженные Linux-пути, вынесен отдельным изменением.
- Ручная проверка на реальном Mac — тикет 10 (`ready-for-human`), чек-лист
  `docs/agents/macos-verification.md`.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
