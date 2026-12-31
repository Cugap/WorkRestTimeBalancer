**Status:** done

# 01: Слияние in-process платформ напоминаний

`LinuxRestNotificationPlatform` (257 строк) и `MacRestNotificationPlatform`
(317) — копия друг друга: после нормализации имён различаются на 72 строки из
~570, тесты содержат ~270 идентичных строк. Единственное настоящее различие
(Mac не может отменить показанное уведомление) уже живёт в no-op `CancelAsync`
osascript-адаптера. Слить в один глубокий модуль с швом плагина под ним.

## Что сделать

- Новый `InProcessRestNotificationPlatform : IRestNotificationPlatform` в
  `App/Notifications`: таймерный словарь, `ScheduleAsync`/`ShowAsync`/
  `CancelAsync`/`CancelAllAsync`/`ClearPreviousRunAsync`, `ScheduledNotification`,
  `Status{OnlyWhileRunning = true}` — логика берётся из копий как есть.
- Новый единый `INotificationPlugin` (слияние `ILinuxNotificationPlugin` и
  `IMacNotificationPlugin`: различались только записью настроек инициализации)
  с унифицированной записью `NotificationInitializationSettings(string
  DefaultActionName)` и одним `NullNotificationPlugin`.
- Удалить `LinuxRestNotificationPlatform`, `MacRestNotificationPlatform`,
  `ILinuxNotificationPlugin`, `IMacNotificationPlugin`,
  `LinuxInitializationSettings`, `MacInitializationSettings`,
  `NullLinuxNotificationPlugin`, `NullMacNotificationPlugin`.
- `MacAppleScript` остаётся чистым модулем без изменений.
- Настоящие адаптеры голов (D-Bus-плагин Linux, `MacOsascriptNotificationPlugin`)
  реализуют единый `INotificationPlugin`; поведение osascript-адаптера
  (no-op `CancelAsync`, отсутствие клика) не меняется.
- `RestNotificationPlatformSelector` и головы: обе ветки (Linux, MacOS) строят
  `InProcessRestNotificationPlatform` с соответствующим плагином.

## Критерии приёмки

- Поведение Linux и macOS не изменилось: планирование/показ/отмена,
  `OnlyWhileRunning`, логирование ошибок плагина.
- Двух копий планировщика больше нет; `MacAppleScript` — отдельный чистый модуль.
- Тесты: два набора (`LinuxRestNotificationPlatformTest` 461 +
  `MacRestNotificationPlatformTest` 511) слиты в один набор планировщика против
  слитой платформы с фейковым плагином; мак-специфика (экранирование
  AppleScript, поведение osascript-адаптера) — отдельными тестами.
- `dotnet test` зелёный.

## Comments
- 2026-12-31: реализовано в коммите 2b11aec ветки refactor/architecture-review-2026-12 (PR #28), `dotnet test` зелёный.
