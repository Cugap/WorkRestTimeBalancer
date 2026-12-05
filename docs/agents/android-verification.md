# Проверка напоминаний на Android

Короткий справочник для ручного прогона напоминаний на реальном устройстве.
Пакет — `com.cugap.work_rest_time_balancer`; в системных списках приложение
называется `work_rest_time_balancer` (так задан `android:label` в манифесте).

Проверенный сценарий — сквозной проход из
[тикета 14](../../.scratch/mvp/issues/14-skvoznaya-proverka.md) и ручной проход из
[тикета 16](../../.scratch/mvp/issues/16-ruchnoy-prohod-na-ustroystvah.md). Правила
ритма здесь не пересказываются. История отладки напоминаний на заблокированном
экране — тикеты
[22](../../.scratch/mvp/issues/22-otvet-na-otdyh-ne-snimaet-napominanie.md)–[25](../../.scratch/mvp/issues/25-zapusk-iz-napominaniya-snimaet-ego.md).

Команды, которые читают состояние, даны в двух вариантах: Windows (`findstr`) и
POSIX (`grep`). Фильтр по `com.cugap.work_rest_time_balancer` в них обязателен.
Команды-действия (`install`, `am start`, `am force-stop`, `pm clear`, `uninstall`,
`reboot`, `input`) приведены в одном виде: вывода для фильтрации у них нет, а
пакет уже указан в команде или в пути к APK.

## Подготовка и установка

Нужен реальный телефон с экраном блокировки. `POST_NOTIFICATIONS` спрашивается
начиная с Android 13, отдельное согласие на полноэкранное намерение — начиная с
Android 14; на более старых версиях поведение отличается, и это стоит учитывать
при разборе.

Сборка одной командой — из корня репозитория:

```powershell
.\build.ps1 -Target android -Mode debug
```

Ручная сборка — из `app\`:

```powershell
cd app
flutter pub get
flutter build apk --debug
```

Если Gradle падает на инкрементальном кеше Kotlin (`Could not close incremental
caches ... kotlin`), к ручной сборке добавляется документированный обход:

```powershell
flutter build apk --debug -P kotlin.incremental=false
```

`build.ps1` добавляет `-P kotlin.incremental=false` сам. APK:
`dist\android\work_rest_time_balancer-debug.apk` после `build.ps1` или
`app\build\app\outputs\flutter-apk\app-debug.apk` после ручной сборки.

Установка с сохранением данных:

```powershell
# Windows
adb install -r dist\android\work_rest_time_balancer-debug.apk
```

```bash
# POSIX
adb install -r dist/android/work_rest_time_balancer-debug.apk
```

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

Запуск (Windows и POSIX):

```powershell
adb shell am start -n com.cugap.work_rest_time_balancer/.MainActivity
```

После первого запуска приложение попросит разрешения, если напоминания включены
в настройках приложения. Затем начните рабочий день: пока день не начат,
раскладки напоминаний нет.

## Разрешения

Все три разрешения объявлены в манифесте. `POST_NOTIFICATIONS` и точные
будильники приложение запрашивает при старте, полноэкранное намерение — там же
на Android 14+.

| Разрешение | Где включить | Поведение при отказе |
| --- | --- | --- |
| `POST_NOTIFICATIONS` | Настройки → Приложения → `work_rest_time_balancer` → Уведомления (Settings → Apps → `work_rest_time_balancer` → Notifications). Там же каналы «Короткий отдых», «Длинный отдых», «Обед» (`rest_short`, `rest_long`, `rest_meal`) | Напоминания не показываются совсем; ритм в приложении продолжается. Экран настроек пишет «Уведомления приложения запрещены в системе». |
| `SCHEDULE_EXACT_ALARM` | Настройки → Приложения → Специальный доступ → Будильники и напоминания → `work_rest_time_balancer` (Settings → Apps → Special app access → Alarms & reminders). На части прошивок путь лежит внутри «Приложение → Будильники и напоминания» | Приложение планирует неточные будильники (`inexactAllowWhileIdle`): система может задержать напоминание на несколько минут. Экран настроек пишет «Напоминания неточные…» и показывает кнопку «Разрешить точные напоминания». |
| `USE_FULL_SCREEN_INTENT` | Настройки → Приложения → Специальный доступ → Полноэкранные уведомления → `work_rest_time_balancer` (Settings → Apps → Special app access → Full-screen notifications). Отдельный переключатель есть на Android 14+; на Android 13 и ниже разрешение даётся при установке | Вместо полноэкранного экрана отдыха поверх замка приходит обычное heads-up-уведомление; нажатие на него открывает приложение. |

Проверка объявления и выдачи:

```powershell
# Windows
adb shell dumpsys package com.cugap.work_rest_time_balancer | findstr /C:"POST_NOTIFICATIONS" /C:"SCHEDULE_EXACT_ALARM" /C:"USE_FULL_SCREEN_INTENT"
```

```bash
# POSIX
adb shell dumpsys package com.cugap.work_rest_time_balancer | grep -E "POST_NOTIFICATIONS|SCHEDULE_EXACT_ALARM|USE_FULL_SCREEN_INTENT"
```

В выводе смотрите блоки `requested permissions`, `install permissions` и
`runtime permissions`: `granted=true` — разрешение выдано, `granted=false` — нет.
Строка в `requested permissions` означает только объявление в манифесте. Если
напоминания выключены в настройках приложения, при старте разрешения не
запрашиваются.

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

Точность видна по окну будильника: `window=0` (на некоторых версиях ещё
`exact=true`) — точный будильник, ненулевое `window` — неточный. Точный режим возможен только при
выданном `SCHEDULE_EXACT_ALARM`; без него приложение честно пишет неточные
будильники.

Ожидания по проверенному сценарию (тикет 14): после «Паузы» записей пакета в
`Pending alarm batches` нет, после возобновления и после ответа на предложение
раскладка появляется снова. Если записей нет при идущем дне — проверьте
разрешения, включённые напоминания в настройках приложения и что день не на
паузе и не завершён.

## Показанные уведомления

```powershell
# Windows
adb shell dumpsys notification --noredact | findstr /C:"com.cugap.work_rest_time_balancer" /C:"rest_short" /C:"rest_long" /C:"rest_meal"
```

```bash
# POSIX
adb shell dumpsys notification --noredact | grep -E "com.cugap.work_rest_time_balancer|rest_(short|long|meal)"
```

В блоке уведомления пакета ищите:

- заголовок «Пора отдохнуть» и текст вида «Короткий отдых · 3 мин»;
- канал `rest_short`, `rest_long` или `rest_meal` — он должен соответствовать
  виду отдыха (в интерфейсе каналы подписаны по-русски);
- `fullscreenIntent=true` и `visibility=...PUBLIC` — залог показа поверх замка;
- важность/приоритет high и категорию reminder.

Каналы создаются при запуске приложения. Если строк `rest_short`/`rest_long`/
`rest_meal` нет вовсе, приложение ещё не запускалось после установки или было
переустановлено с очисткой данных.

Поведение: нажатие на уведомление снимает его (`autoCancel`) и открывает экран
отдыха; ответ на отдых в приложении тоже снимает показанное напоминание. Если
уведомление висит со временем «сейчас», а приложение показывает будущий отдых,
это устаревшее напоминание — см. тикеты 22 и 25. Когда приложение открыто в
момент напоминания, предложение на экране может заменить уведомление — это
известное поведение, а не потеря напоминания (тикет 10).

## Экран блокировки

Предпосылки показа поверх замка:

1. Выдано `USE_FULL_SCREEN_INTENT` (путь — в таблице раздела «Разрешения»).
2. Сборка уже содержит нужное: у `MainActivity` включены
   `showWhenLocked`/`turnScreenOn`, а уведомление создаётся с
   `fullScreenIntent=true` и `visibility: public`. Отдельной настройки для этого
   нет.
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
в шторке с `fullscreenIntent=true`. Без
`USE_FULL_SCREEN_INTENT` остаётся обычное heads-up-уведомление, а экран отдыха
открывается только нажатием.

Если напоминания нет совсем, сначала проверьте будильники и показанные
уведомления в предыдущих разделах; если напоминание есть, а замок не
поднимается — разрешение на полноэкранное намерение и настройку замка. Показ на
замке подтверждён на реальном устройстве 2026-11-30 после исправлений тикетов
24 и 25 (см. тикет 16); сам сценарий проверки — тикет 14.

## Перезапуск/переустановка

Обычный перезапуск: остановить процесс и запустить снова.

```powershell
adb shell am force-stop com.cugap.work_rest_time_balancer
adb shell am start -n com.cugap.work_rest_time_balancer/.MainActivity
```

После запуска день восстанавливается из локального хранилища, раскладка
переписывается, а показанные уведомления прошлого запуска снимаются. Если
приложение запущено нажатием на напоминание (после обычной смерти процесса, не
`force-stop`: он снимает уведомления), это уведомление остаётся, пока человек не
ответит на отдых (тикет 25). Проверьте будильники и уведомления командами из
предыдущих разделов.

Перезагрузка устройства:

```powershell
adb reboot
```

После загрузки и разблокировки раскладка восстанавливается
`ScheduledNotificationBootReceiver` (манифест объявляет `RECEIVE_BOOT_COMPLETED`);
чтобы ей было что восстанавливать, приложение должно быть хотя бы раз запущено
после установки и рабочий день начат. Проверьте `Pending alarm batches`: записи
пакета должны вернуться без ручного запуска приложения.

Переустановка:

```powershell
# обновление: данные и разрешения сохраняются
adb install -r dist\android\work_rest_time_balancer-debug.apk

# чистая установка: сначала удалить, потом поставить заново
adb uninstall com.cugap.work_rest_time_balancer
adb install dist\android\work_rest_time_balancer-debug.apk

# сброс данных без переустановки
adb shell pm clear com.cugap.work_rest_time_balancer
```

После обновления (`install -r`) раскладка восстанавливается по
`MY_PACKAGE_REPLACED`, данные и выданные разрешения остаются. После удаления или
`pm clear` локальные настройки и день пропадают: запустите приложение, при
необходимости заново выдайте разрешения и начните рабочий день; каналы
уведомлений создадутся при запуске. Старых будильников и уведомлений после чистой установки быть не должно —
это те же две проверки из разделов «Запланированные будильники» и «Показанные
уведомления».
