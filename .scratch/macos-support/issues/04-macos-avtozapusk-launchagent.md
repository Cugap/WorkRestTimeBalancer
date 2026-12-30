**Status:** done

# 04: Автозапуск через LaunchAgent

Реализация `IAutostartPort` для macOS через LaunchAgent plist (без подписи).

## Что сделать

- `MacLoginItemAutostart : IAutostartPort`: `IsEnabledAsync`/`SetEnabledAsync`
  пишут/удаляют `~/Library/LaunchAgents/com.cugap.work-rest-time-balancer.plist`
  с `ProgramArguments` = путь к бинарнику внутри `.app`, `RunAtLoad = true`,
  корректный XML plist.
- Выбор в `AutostartFactory`/`Program.CreateServicesAsync` по `PlatformKind.MacOS`.
- Состояние приводится к настройке `launchAtStartup` при каждом старте (как
  Windows/Linux). При входе в систему окно показывается видимым.

## Критерии приёмки

- Включение создаёт plist с верным путём; выключение удаляет его; read-back
  совпадает.
- При недоступной папке `~/Library/LaunchAgents` включение возвращает `false`,
  настройка показывает отказ и остаётся прежней.
- Тесты: `MacLoginItemAutostart` на подставном каталоге (создание/удаление/чтение,
  экранирование пути) — по образцу `XdgAutostart`-тестов.

## Comments

- 2026-12-30: выполнено, смержено в `feature/macos-support` (ae4632f).
