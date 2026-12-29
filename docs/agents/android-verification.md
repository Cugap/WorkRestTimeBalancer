# Проверка напоминаний на Android

Короткий справочник для ручного прогона напоминаний на реальном устройстве.
Пакет — `com.cugap.work_rest_time_balancer`; в системных списках приложение
называется `work_rest_time_balancer` (так заданы `android:label` в манифесте и
`Label` у `MainActivity`).

Проверенный сценарий — сквозной проход из
[тикета 14](../../.scratch/mvp/issues/14-skvoznaya-proverka.md) и ручной проход из
[тикета 16](../../.scratch/mvp/issues/16-ruchnoy-prohod-na-ustroystvah.md); они
относятся к Flutter-версии 1.4.0 и служат описанием поведения для паритета.
Правила ритма здесь не пересказываются. История отладки напоминаний на
заблокированном экране — тикеты
[22](../../.scratch/mvp/issues/22-otvet-na-otdyh-ne-snimaet-napominanie.md)–[25](../../.scratch/mvp/issues/25-zapusk-iz-napominaniya-snimaet-ego.md).
Приложение на новом стеке — Avalonia UI + C#/.NET 10; установка и требования к
тулчейну — в [README](../../README.md#требования-к-окружению) и
[`docs/build.md`](../build.md).

Команды, которые читают состояние, даны в двух вариантах: Windows (`findstr`) и
POSIX (`grep`). Фильтр по `com.cugap.work_rest_time_balancer` в них обязателен.
Команды-действия (`install`, `am start`, `am force-stop`, `pm clear`, `uninstall`,
`reboot`, `input`) приведены в одном виде: вывода для фильтрации у них нет, а
пакет уже указан в команде или в пути к APK.

## Подготовка и установка

Нужен реальный телефон с экраном блокировки. `POST_NOTIFICATIONS` спрашивается
начиная с Android 13, отдельное согласие на полноэкранное намерение — начиная с
Android 14; на более старых версиях поведение отличается, и это стоит учитывать
при разборе. Минимальная версия — Android 7.0 (API 24), сборка под `targetSdk`
36.

Сборка одной командой — из корня репозитория (на Linux-хосте или в WSL; нужны
.NET SDK 10.0.405, workload `android`, JDK 17–21 и Android SDK с платформой
`android-36` и `build-tools;36.0.0`):

```bash
dotnet publish src/WorkRestTimeBalancer.Android/WorkRestTimeBalancer.Android.csproj \
  -c Release -f net10.0-android -o dist/release/android
```

Готовый APK: `dist/release/android/com.cugap.work_rest_time_balancer-Signed.apk`
(рядом лежит `com.cugap.work_rest_time_balancer.apk`). Универсальный APK
содержит `lib/armeabi-v7a`, `lib/arm64-v8a` и `lib/x86_64` — он подходит для
32- и 64-битных ARM-устройств и эмулятора x86_64. Локально без upload-ключа
APK подписан отладочным ключом (`CN=Android Debug`) — его подпись не совпадает
с Релизом; релизный APK из GitHub Releases называется
`work_rest_time_balancer-<version>-build.<run_number>-android.apk` и подписан
upload-ключом. Debug-вариант при необходимости собирается заменой `-c Release`
на `-c Debug`; отладочный APK тоже ставится через `adb install -r`.

Установка с сохранением данных:

```powershell
# Windows
adb install -r dist\release\android\com.cugap.work_rest_time_balancer-Signed.apk
```

```bash
# POSIX
adb install -r dist/release/android/com.cugap.work_rest_time_balancer-Signed.apk
```

Для APK из Релиза используйте имя ассета из Релиза:
`adb install -r work_rest_time_balancer-<version>-build.<run_number>-android.apk`.

Проверка, что установлен нужный пакет:

```powershell
# Windows
adb shell pm list packages | findstr /C:"com.cugap.work_rest_time_balancer"
```

```bash
# POSIX
adb shell pm list packages | grep "com.cugap.work_rest_time_balancer"
```

Проверка версии сборки:

```powershell
# Windows
adb shell dumpsys package com.cugap.work_rest_time_balancer | findstr /C:"versionName" /C:"versionCode"
```

```bash
# POSIX
adb shell dumpsys package com.cugap.work_rest_time_balancer | grep -E "versionName|versionCode"
```

У Релиза `versionName` — значение `<Version>` из `Directory.Build.props` (2.0.0),
`versionCode` — `github.run_number` workflow `Check`; локальная сборка без
ключей имеет `versionCode` по умолчанию `1`, если не задан явно.

Запуск (Windows и POSIX):

```powershell
adb shell am start -n com.cugap.work_rest_time_balancer/.MainActivity
```

После первого запуска приложение попросит разрешения, если напоминания включены
в настройках приложения. Затем начните рабочий день: пока день не начат,
раскладки напоминаний нет.

## Разрешения

Объявленные в манифесте разрешения: `POST_NOTIFICATIONS`,
`SCHEDULE_EXACT_ALARM`, `RECEIVE_BOOT_COMPLETED`, `FOREGROUND_SERVICE`,
`FOREGROUND_SERVICE_SPECIAL_USE`, `USE_FULL_SCREEN_INTENT`. Разрешения
`WAKE_LOCK` нет (экран держится флагом окна Activity, см.
[`strict-mode-verification.md`](./strict-mode-verification.md)).

При старте, если в настройках приложения включены напоминания, приложение
запрашивает `POST_NOTIFICATIONS` (Android 13+) и открывает системный экран
разрешения точных будильников, если `SCHEDULE_EXACT_ALARM` не выдан (Android
12+). Разрешение на полноэкранные уведомления (Android 14+) запрашивается
кнопкой «Разрешить полноэкранные уведомления» в настройках или в диалоге
нехватки доступов на главном экране. Если напоминания в настройках приложения
выключены, разрешения при старте не запрашиваются.

| Разрешение | Где включить | Поведение при отказе |
| --- | --- | --- |
| `POST_NOTIFICATIONS` | Настройки → Приложения → `work_rest_time_balancer` → Уведомления (Settings → Apps → `work_rest_time_balancer` → Notifications). Там же каналы «Короткий отдых», «Длинный отдых», «Обед» (`rest_short`, `rest_long`, `rest_meal`) и «Строгий режим» (`strict_mode_service`) | Напоминания не показываются совсем; ритм в приложении продолжается. Экран настроек пишет «Уведомления приложения запрещены в системе». |
| `SCHEDULE_EXACT_ALARM` | Настройки → Приложения → Специальный доступ → Будильники и напоминания → `work_rest_time_balancer` (Settings → Apps → Special app access → Alarms & reminders). На части прошивок путь лежит внутри «Приложение → Будильники и напоминания» | Приложение планирует неточные будильники (`setAndAllowWhileIdle`): система может задержать напоминание на несколько минут. Экран настроек пишет «Напоминания неточные: нет разрешения на точные будильники, система может задержать их на несколько минут» и показывает кнопку «Разрешить точные напоминания». |
| `USE_FULL_SCREEN_INTENT` | Настройки → Приложения → Специальный доступ → Полноэкранные уведомления → `work_rest_time_balancer` (Settings → Apps → Special app access → Full-screen notifications). Отдельный переключатель есть на Android 14+; на Android 13 и ниже разрешение даётся при установке | Вместо полноэкранного экрана отдыха поверх замка приходит обычное heads-up-уведомление; нажатие на него открывает приложение. Экран настроек пишет «Строгий режим не сможет разбудить заблокированный экран…» и показывает кнопку «Разрешить полноэкранные уведомления». |

Проверка объявления и выдачи:

```powershell
# Windows
adb shell dumpsys package com.cugap.work_rest_time_balancer | findstr /C:"POST_NOTIFICATIONS" /C:"SCHEDULE_EXACT_ALARM" /C:"USE_FULL_SCREEN_INTENT" /C:"FOREGROUND_SERVICE"
```

```bash
# POSIX
adb shell dumpsys package com.cugap.work_rest_time_balancer | grep -E "POST_NOTIFICATIONS|SCHEDULE_EXACT_ALARM|USE_FULL_SCREEN_INTENT|FOREGROUND_SERVICE"
```

В выводе смотрите блоки `requested permissions`, `install permissions` и
`runtime permissions`: `granted=true` — разрешение выдано, `granted=false` — нет.
Строка в `requested permissions` означает только объявление в манифесте.

## Запланированные будильники

```powershell
# Windows
adb shell dumpsys alarm | findstr /C:"com.cugap.work_rest_time_balancer"
```

```bash
# POSIX
adb shell dumpsys alarm | grep "com.cugap.work_rest_time_balancer"
```

Смотрите блок `Pending alarm batches`, а не статистику прошлых срабатываний.
Будущие напоминания — записи `RTC_WAKEUP` с
`package=com.cugap.work_rest_time_balancer`; время в `when`/`origWhen` должно
совпадать с ближайшими точками отдыха, которые показывает приложение.
Приложение планирует будильники через `AlarmManager`:
`setExactAndAllowWhileIdle` при выданном `SCHEDULE_EXACT_ALARM` (или на Android
ниже 12), иначе `setAndAllowWhileIdle`; при `SecurityException` честно
переходит на неточный будильник и пишет об этом в лог.

Точность видна по окну будильника: `window=0` (на некоторых версиях ещё
`exact=true`) — точный будильник, ненулевое `window` — неточный. Точный режим
возможен только при выданном `SCHEDULE_EXACT_ALARM`; без него приложение честно
пишет неточные будильники.

Ожидания по проверенному сценарию (тикет 14): после «Паузы» записей пакета в
`Pending alarm batches` нет, после возобновления и после ответа на предложение
раскладка появляется снова. Если записей нет при идущем дне — проверьте
разрешения, включённые напоминания в настройках приложения и что день не на
паузе и не завершён. Раскладка дублируется в
`work_rest_scheduled_reminders.json` в приватном каталоге приложения
(`Context.FilesDir`), чтобы приёмник восстановил будильники после перезагрузки.

## Показанные уведомления

```powershell
# Windows
adb shell dumpsys notification --noredact | findstr /C:"com.cugap.work_rest_time_balancer" /C:"rest_short" /C:"rest_long" /C:"rest_meal" /C:"strict_mode_service"
```

```bash
# POSIX
adb shell dumpsys notification --noredact | grep -E "com.cugap.work_rest_time_balancer|rest_(short|long|meal)|strict_mode_service"
```

В блоке уведомления пакета ищите:

- заголовок «Пора отдохнуть» и текст вида «Короткий отдых · 3 мин»;
- канал `rest_short`, `rest_long` или `rest_meal` — он должен соответствовать
  виду отдыха (в интерфейсе каналы подписаны по-русски: «Короткий отдых»,
  «Длинный отдых», «Обед»);
- `fullscreenIntent=true` и `visibility=...PUBLIC` — залог показа поверх замка;
- важность/приоритет high и категорию reminder;
- `autoCancel=true`, `ongoing=false`.

Каналы создаются при запуске приложения. Если строк `rest_short`/`rest_long`/
`rest_meal` нет вовсе, приложение ещё не запускалось после установки или было
переустановлено с очисткой данных. Постоянное уведомление «Строгий режим» на
канале `strict_mode_service` (importance low, без значка, ongoing, silent)
появляется только при действующем строгом режиме и активном дне.

Поведение: нажатие на уведомление снимает его (`autoCancel`) и открывает экран
отдыха; в том числе при холодном старте или через `onNewIntent`, когда
приложение уже запущено (`singleTop`). Ответ на отдых в приложении тоже снимает
показанное напоминание. В строгом режиме новое предложение показывается нативно
с полноэкранным намерением вместо запланированного будильника; в журнале
диагностики это строка «предложение показано нативно: да». Если приложение
открыто в момент напоминания, предложение на экране может заменить уведомление —
это известное поведение.

## Экран блокировки

Предпосылки показа поверх замка:

1. Выдано `USE_FULL_SCREEN_INTENT` (путь — в таблице раздела «Разрешения»).
2. Сборка уже содержит нужное: у `MainActivity` включены
   `showWhenLocked`/`turnScreenOn` (и программно `SetShowWhenLocked`/
   `SetTurnScreenOn` на API 27+ с повторным применением на `onResume` и
   `onNewIntent`), а уведомление создаётся с `fullScreenIntent=true`,
   `visibility: public` и `category: reminder`. Для Android 14+ PendingIntent
   создаётся с `MODE_BACKGROUND_ACTIVITY_START_ALLOWED`. Отдельной настройки для
   этого нет.
3. В телефоне включён показ уведомлений на замке: Настройки → Уведомления →
   Уведомления на экране блокировки → «Показывать все уведомления» (Settings →
   Notifications → Lock screen notifications → Show all notification content),
   либо то же на уровне приложения: Настройки → Приложения →
   `work_rest_time_balancer` → Уведомления → «На экране блокировки».
4. Приложение не душится энергосбережением: Настройки → Батарея → Оптимизация
   батареи → `work_rest_time_balancer` → «Не оптимизировать» (Settings → Battery →
   Battery optimization → Don't optimize; на Pixel: Приложение → Батарея →
   «Без ограничений»). На прошивках с автозапуском и «фоновой активностью» стоит
   разрешить их приложению.
5. «Не беспокоить» не глушит напоминания: на время проверки выключите режим или
   разрешите в нём будильники и напоминания.

Проверка: начните рабочий день, заблокируйте телефон командой
`adb shell input keyevent 26` (разбудить при необходимости —
`adb shell input keyevent 224`) и дождитесь ближайшего напоминания. Ожидаемо
экран загорается и поверх замка открывается экран отдыха; само уведомление видно
в шторке с `fullscreenIntent=true`. Без `USE_FULL_SCREEN_INTENT` остаётся
обычное heads-up-уведомление, а экран отдыха открывается только нажатием.

Повторите на втором и третьем предложении подряд: флаги `showWhenLocked`/
`turnScreenOn` должны применяться на каждом возврате Activity.

Если напоминания нет совсем, сначала проверьте будильники и показанные
уведомления в предыдущих разделах; если напоминание есть, а замок не
поднимается — разрешение на полноэкранное намерение и настройку замка.

## Логи

Приложение пишет свои сообщения в logcat с тегом `WorkRestTimeBalancer`;
журнал рантайма .NET идёт с тегами `DOTNET` и `mono-rt`.

```powershell
# Windows
adb logcat -s WorkRestTimeBalancer
adb logcat | findstr /C:"WorkRestTimeBalancer" /C:"DOTNET" /C:"mono-rt"
```

```bash
# POSIX
adb logcat -s WorkRestTimeBalancer
adb logcat | grep -E "WorkRestTimeBalancer|DOTNET|mono-rt"
```

Там же видны сообщения будильников и сервиса: `scheduled notification shown: ...`,
`test offer notification shown: ...`, `boot: rescheduled N reminders`,
`strict background service started`, ошибки планирования и показа уведомлений.
Экран «Настройки → Диагностика напоминаний» показывает журнал событий
приложения (`work_rest_diagnostics.json` в `Context.FilesDir`) без adb.

## Настройки и диагностика

- [ ] **1. Настройки.** В «Настройки» есть напоминания, звук, строгий режим,
  блок разрешений и кнопка «Диагностика напоминаний»; строк «Сворачивать в
  трей» и «Запускать вместе с системой» нет. В блоке разрешений честно
  показываются точные/неточные напоминания, запрет уведомлений, полноэкранные
  уведомления (разрешены/запрещены на Android 14+), оптимизация батареи и
  OEM-подсказка про автозапуск и фоновую активность.
- [ ] **2. Диагностика.** «Настройки → Диагностика напоминаний» показывает фазу,
  строгий режим, напоминания в приложении, доступы (уведомления, точные
  будильники, полноэкранные уведомления, оптимизация батареи), «Плагин: готов»,
  последнюю раскладку, «Запланировано сейчас» с номерами и временем, фоновый
  тикер и время последнего пробуждения, журнал событий. Кнопки «Через 10 секунд»
  и «Через 2 минуты» планируют нативное тестовое предложение; журнал
  копируется и очищается и переживает перезапуск приложения.
- [ ] **3. Предупреждение о нехватке доступов.** При действующем строгом режиме
  и отсутствии доступа на главном экране виден значок ⚠; нажатие открывает
  диалог «Строгому режиму не хватает доступов» с перечнем проблем, их
  последствиями и кнопками «Разрешить» для точных будильников и полноэкранных
  уведомлений, а также OEM-подсказкой.

## Данные, экспорт и импорт

Файлы приложения лежат в приватном каталоге `Context.FilesDir`
(`/data/data/com.cugap.work_rest_time_balancer/files/`):
`work_rest_document.json`, `work_rest_diagnostics.json` и
`work_rest_scheduled_reminders.json`.

- [ ] **1. Экспорт.** «Настройки → Данные → Экспорт в файл». **Ожидаемо:**
  открывается системный DocumentsUI с предложенным именем `work-rest-backup.json`;
  после сохранения в журнале появляется событие экспорта. В файле
  `formatVersion: 1`, настройки и журнал событий, без поля `day`; отмена не
  создаёт файл и не пишет событие.
- [ ] **2. Импорт.** Измените настройки, начните рабочий день, затем «Импорт из
  файла» и выберите сохранённый `work-rest-backup.json`. **Ожидаемо:** диалог
  «Импорт данных» предупреждает, что заменяются настройки и журнал, а идущий
  день, отдых и предложение отдыха не изменятся; после «Заменить» настройки и
  журнал взяты из файла, день продолжается.
- [ ] **3. Плохой файл.** Повреждённый JSON, `formatVersion: 99` или недопустимые
  настройки отклоняются с сообщением; текущие данные не меняются.

## Перезапуск/переустановка

Обычный перезапуск: остановить процесс и запустить снова.

```powershell
adb shell am force-stop com.cugap.work_rest_time_balancer
adb shell am start -n com.cugap.work_rest_time_balancer/.MainActivity
```

После запуска день восстанавливается из `work_rest_document.json` в приватном
каталоге приложения, раскладка переписывается, а показанные уведомления прошлого
запуска снимаются (кроме уведомления, по которому приложение было запущено,
если процесс умер не от `force-stop`: его сохраняют до ответа на отдых).
Проверьте будильники и уведомления командами из предыдущих разделов.

Перезагрузка устройства:

```bash
adb reboot
```

После загрузки и разблокировки раскладка восстанавливается `BootReceiver` из
`work_rest_scheduled_reminders.json` (манифест объявляет `RECEIVE_BOOT_COMPLETED`
и фильтры `BOOT_COMPLETED`, `MY_PACKAGE_REPLACED`, `QUICKBOOT_POWERON`); чтобы ей
было что восстанавливать, приложение должно быть хотя бы раз запущено после
установки и рабочий день начат. Проверьте `Pending alarm batches`: записи
пакета должны вернуться без ручного запуска приложения.

Переустановка:

```powershell
# обновление: данные и разрешения сохраняются
adb install -r dist\release\android\com.cugap.work_rest_time_balancer-Signed.apk

# чистая установка: сначала удалить, потом поставить заново
adb uninstall com.cugap.work_rest_time_balancer
adb install dist\release\android\com.cugap.work_rest_time_balancer-Signed.apk

# сброс данных без переустановки
adb shell pm clear com.cugap.work_rest_time_balancer
```

После обновления (`install -r`) раскладка восстанавливается по
`MY_PACKAGE_REPLACED`, данные и выданные разрешения остаются. После удаления или
`pm clear` локальные настройки, день и файл раскладки пропадают: запустите
приложение, при необходимости заново выдайте разрешения и начните рабочий день;
каналы уведомлений создадутся при запуске. Старых будильников и уведомлений
после чистой установки быть не должно — это те же две проверки из разделов
«Запланированные будильники» и «Показанные уведомления».

## Обновление с Flutter 1.4.0 и перенос данных

Релиз 2.0.0 ставится поверх Flutter-версии 1.4.0 обновлением
(`adb install -r work_rest_time_balancer-2.0.0-build.<run_number>-android.apk`):
`applicationId` `com.cugap.work_rest_time_balancer`, upload-ключ и монотонный
`versionCode` из `run_number` workflow `Check` сохранены. Данные приложения при
таком обновлении не стираются, но старая версия хранила документ в
`shared_preferences` под ключом `work_rest_document`, а новая читает
`work_rest_document.json` в `Context.FilesDir`: автоматической миграции нет.

Порядок переноса:

1. В Flutter-версии 1.4.0: Настройки → Данные → «Экспорт в файл», сохранить
   `work-rest-backup.json` (в файле `formatVersion: 1`, только настройки и
   журнал, без текущего дня). Сделать это **до** обновления.
2. Обновить APK до 2.0.0 (`adb install -r ...`), запустить приложение.
3. В 2.0.0: Настройки → Данные → «Импорт из файла», выбрать
   `work-rest-backup.json`, подтвердить «Заменить». Настройки и журнал
   заменятся, идущий день не изменится.

Проверьте, что после импорта настройки и журнал совпадают с экспортом, а
текущий день (если он был начат в новой версии) продолжается. Повреждённый файл,
`formatVersion`, отличный от `1`, и недопустимые настройки должны отклоняться с
сообщением без потери данных.
