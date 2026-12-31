**Status:** done

# 05: Интерфейс напоминаний через намерение

Шов реален (пять адаптеров), но интерфейс андроидоформен: `DetailsFor` строит
три платформенные формы (`AndroidNotificationDetails`,
`WindowsNotificationDetails`, `LinuxNotificationDetails`), мак-формы нет
вовсе — `MacOsascriptNotificationPlugin` игнорирует `notificationDetails`, и
выбранный звук на macOS молча теряется; десктоп-адаптеры штабят
андроид-члены и фабрикуют `ReminderStatus` («все granted,
`OnlyWhileRunning=true`»), который течёт в экраны разрешений и диагностики.
Делать после 01 (сначала слить, потом переформовать).

## Что сделать

- `ScheduleAsync` принимает намерение: запись `RestNotificationIntent` (вид
  отдыха, заголовок, тело, момент, `PlaySound`) плюс payload;
  `RestNotificationDetails`, `DetailsFor` и три платформенные записи
  удаляются. Каждый адаптер строит свои детали внутри: Android — каналы и
  важность (логика переезжает из `DetailsFor`), Windows — тишина, Linux —
  `SuppressSound`.
- `bool?` точности `ScheduleAsync` сохраняется (смысл точно/неточно/не записано
  нужен диагностике; false бывает только на Android).
- Звук на macOS оживает: `display notification` в osascript звука не
  поддерживает, поэтому при `PlaySound=true` osascript-адаптер проигрывает
  системный звук через `afplay` рядом с уведомлением.
- `ReminderStatus` получает честное «разрешения неприменимы на этой платформе»
  вместо выдуманных granted-bool'ов; `ReminderPermissionsViewModel` и
  `DiagnosticsViewModel` рендерят из этого; Android-часть модели и её
  поведение не меняются.
- Android-специфичные члены (`ShowOfferNotificationAsync`,
  `ScheduleTestOfferNotificationAsync`, `RequestExactAlarmsAsync`,
  `RequestFullScreenIntentAsync`, `SupportsNativeOffer`) уходят из общего
  `IRestNotificationPlatform` в отдельный интерфейс, который реализует только
  Android; `ShellViewModel` и диагностика обращаются к нему, только когда он
  есть; `FakeRestNotificationPlatform` (16 членов) соответственно сокращается.

## Критерии приёмки

- Вызывающий код (`RestNotifications`) не собирает платформенные формы —
  только намерение.
- На macOS напоминание со звуком сопровождает звук; без звука — тихое.
- Экраны разрешений и диагностики не получают выдуманных granted-значений на
  десктопе.
- Десктоп-адаптеры и фейк не штабят андроид-члены.
- `dotnet test` зелёный.

## Comments
- 2026-12-31: реализовано в коммите 86c9a21 ветки refactor/architecture-review-2026-12 (PR #28), `dotnet test` зелёный.
