# macOS как целевая платформа

- **Status**: accepted
- **Дополняет**: ADR-0012 (Linux как третья платформа); ** amended **: ADR-0015 (macOS выведен из области — теперь в области).

Приложение собиралось для Android, Windows и Linux. Мы решили добавить macOS
четвёртой целевой платформой: Avalonia официально поддерживает macOS-десктоп, и
пользователю macOS нужна такая же Сборка в GitHub Releases. Ключевое
ограничение — жёсткое требование ADR-0015 «все Сборки собираются с одной ОС —
Linux» и отсутствие платного аккаунта разработчика Apple. Поэтому выбрали
Path B: desktop остаётся на `net10.0` и публикуется `-r osx-arm64`/`osx-x64`
кросс-публикацией с Linux (Avalonia.Native и Skia приходят из runtime-паков по
RID), а не отдельным `net10.0-macos`. Так инвариант «всё на Linux» сохраняется,
`dotnet test` на Linux по-прежнему собирает всё решение, а macOS-раннер и
подпись/notarization не нужны.

Функции macOS — паритет с Linux, честно ограниченный платформой без подписи:
напоминания ведёт приложение таймерами в процессе и показывает через `osascript`
(после выхода напоминаний нет, клик по уведомлению окно не поднимает); трей —
существующий Avalonia `TrayIcon` (`NSStatusItem`); автозапуск — LaunchAgent plist
(подпись не нужна); single instance переиспользует Unix domain socket без
изменений; строгий режим недоступен — переключатель неактивен, сохранённый или
импортированный `strictMode` выключается. Поставка — unsigned `.app`-бандл двумя
архивами `osx-arm64`/`osx-x64` (Gatekeeper обходят right-click → Open, как
SmartScreen на Windows).

## Considered Options

- **`net10.0-macos` + workload `macos`** — даёт нативные `UNUserNotificationCenter`
  (напоминания переживают выход), `SMAppService` и AppKit-удержание окна, но
  workload ставится только на macOS, проект с таким TFM не соберётся `dotnet test`
  на Linux (сломалась бы единственная команда проверки), а полноценные API всё
  равно требуют подписанного бандла и аккаунта Apple. Отложено.
- **Оставить macOS вне области** (как в исходном ADR-0015): пользователь macOS не
  может поставить приложение из Релиза, хотя десктоп-код уже кроссплатформенный.
- **Подпись Developer ID + notarization сразу**: нужен платный аккаунт Apple и
  macOS-раннер в CI; отложено до отдельного решения.
- **`.dmg` и universal-бинарник**: удобнее, но тянут лишнее упаковочное хозяйство;
  два zip по образцу Windows/Linux достаточно для первой версии.

## Consequences

- В Релизе шесть файлов: пять архивов — APK, Windows-zip, Linux-`tar.gz`,
  macOS-`arm64.zip`, macOS-`x64.zip` — и `SHA256SUMS.txt`. Имена ассетов —
  `work_rest_time_balancer-<version>-build.<run_number>-macos-{arm64,x64}.zip`.
- macOS-Сборка идёт на Linux-раннере (`build-macos` на `ubuntu-latest`);
  инвариант ADR-0015 «все Сборки на Linux» соблюдён.
- На macOS нет строгого режима и напоминаний после выхода приложения; настройки и
  README говорят об этом прямо.
- `.app` unsigned: Gatekeeper требует ручного снятия карантина; перед включением
  автозапуска `.app` нужно перенести в `/Applications` (иначе App Translocation
  ломает путь в LaunchAgent).
- Определения «Сборка» и «Релиз» в `GLOSSARY.md` расширены на macOS; ADR-0015
  дополнен: macOS в области, «все Сборки на Linux» сохраняется благодаря Path B.
