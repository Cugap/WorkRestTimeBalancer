# Spike Avalonia: результаты проверки

**Ветка:** `spike/avalonia` (в `main` не мержится). **Код:** `spike/AvaloniaSpike/`.
**Начато:** 2026-12-29. **Итог:** go с оговорками (см. ниже и
[тикет 01](issues/01-spike-avalonia.md)); остаточные риски — Windows 11 и Linux
X11 (нет стенда), отладка с breakpoints в IDE, Android full-screen intent.

## Окружение проверки (Linux-хост)

- Ubuntu 26.04 (x86_64), сессия GNOME (`ubuntu:GNOME`) на Wayland
  (`XDG_SESSION_TYPE=wayland`, `WAYLAND_DISPLAY=wayland-0`).
- .NET SDK 10.0.405 (runtime 10.0.16), установлен в `~/.dotnet`.
- Avalonia 12.2.2: `Avalonia`, `Avalonia.Desktop`, `Avalonia.Wayland`,
  `Avalonia.Android`, `Avalonia.Themes.Fluent2`, `Avalonia.Fonts.Inter`,
  `AvaloniaUI.DiagnosticsSupport` 2.2.3; `CommunityToolkit.Mvvm` 8.4.2.
- `Tmds.DBus.Protocol` 0.95.2 (D-Bus-уведомления на Linux, MIT).
- Android: `dotnet workload install android` (Microsoft.Android.Sdk.Linux
  36.1.135), Microsoft OpenJDK 21.0.13.1 (`~/tools/jdk21`), Android SDK
  cmdline-tools 11076708 (`~/tools/android-sdk`), platform `android-36`,
  build-tools `36.0.0`, platform-tools `37.0.3`. JDK: ворклоад 36.1.135
  объявляет `MinimumSupportedJavaVersion=17.0`, `LatestSupportedJavaVersion=21.0.99`
  и предпочитаемый `JavaSdkVersion=21.0.13.1`; JDK 25 не поддерживается
  (ошибка XA0030), JDK 17 — минимальный поддерживаемый.

## Команды сборки (выполнены на Linux)

Переменные для Android: `JAVA_HOME=~/tools/jdk21`,
`ANDROID_HOME=~/tools/android-sdk`, `ANDROID_SDK_ROOT=~/tools/android-sdk`,
`PATH=$JAVA_HOME/bin:$ANDROID_HOME/platform-tools:$PATH`.

```bash
# Linux-десктоп
dotnet publish spike/AvaloniaSpike/AvaloniaSpike.Desktop/AvaloniaSpike.Desktop.csproj \
  -c Release -f net10.0 -r linux-x64 --self-contained true -o dist/release/linux-x64

# Windows-десктоп (кросс-сборка с Linux; TFM windows + EnableWindowsTargeting)
dotnet publish spike/AvaloniaSpike/AvaloniaSpike.Desktop/AvaloniaSpike.Desktop.csproj \
  -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -o dist/release/win-x64

# Android APK
dotnet publish spike/AvaloniaSpike/AvaloniaSpike.Android/AvaloniaSpike.Android.csproj \
  -c Release -f net10.0-android -o dist/release/android
```

`spike/AvaloniaSpike/AvaloniaSpike.Desktop` мультицелится
`net10.0;net10.0-windows10.0.19041.0` с `EnableWindowsTargeting=true`:
Windows-цель компилируется на Linux, включая проекции WinRT
(`Windows.UI.Notifications`) и `Microsoft.Win32.Registry`.

## Размеры артефактов (self-contained, без trim/AOT)

| Артефакт | Папка | Архив |
|---|---|---|
| Linux `linux-x64` | 105 МБ | `tar.gz` 45 МБ |
| Windows `win-x64` | 232 МБ | `zip` 78 МБ |
| Android APK (debug-подпись) | — | 38 МБ |

## Что подтверждено автоматически (Linux-хост)

- [x] `win-x64` собирается на Linux без Windows/MSVC; `linux-x64` — на Linux;
      Android APK (`net10.0-android`, `applicationId com.cugap.avalonia_spike`)
      собирается на Linux с workload, JDK и Android SDK.
- [x] Self-contained `linux-x64` запускается без установленного .NET
      (`env -i` с тем же `PATH=/usr/bin:/bin`): `--selftest-trayhost` и
      `--selftest-notify` проходят.
- [x] Нативное окно Wayland: с пакетом `Avalonia.Wayland` и
      `.UseWaylandWithFallback()` приложение не является X11-клиентом
      (`xlsclients` его не видит), загружены `libwayland-client`; без этого
      пакета используются X11/XWayland (`libX11`). Примечание: `Avalonia.Desktop`
      сам `Avalonia.Wayland` не тянет — его нужно подключать явно.
- [x] `TrayIcon` (Avalonia `TrayIcon` + `TrayIcons`) создаётся без ошибок;
      проверка хоста `org.kde.StatusNotifierWatcher` вернула «есть».
- [x] D-Bus-уведомление через `org.freedesktop.Notifications.Notify` уходит
      демону и возвращает id (в журнале id=2, 3); подписка на `ActionInvoked`
      зарегистрирована (реальный клик по баннеру — ручная проверка).
- [x] XDG-автозапуск пишет и удаляет
      `~/.config/autostart/avalonia-spike.desktop`.
- [x] Single instance: второй запуск отправляет `show` первому через
      именованный канал и выходит с кодом 0; первый пишет команду в журнал.
- [ ] Ручные пункты тикета 01: видны ли окно/трей/уведомление на Linux и
      Windows, клик по уведомлению, удержание строгого режима и перехват
      закрытия, отладка с breakpoints в IDE, автозапуск Windows (реестр),
      Android на устройстве/эмуляторе.

## Ручные проверки

### Linux, GNOME/Wayland (2026-12-29, человек)

- Self-contained `dist/release/linux-x64/AvaloniaSpike.Desktop` запущен на
  реальном Linux-десктопе (GNOME, Wayland): окно открывается, трей создан,
  хост `org.kde.StatusNotifierWatcher` найден.
- D-Bus-уведомления: немедленные и отложенное через 10 с уходят демону
  (id=4, 5, 6).
- Удержание строгого режима на Wayland: включается (полноэкранный режим),
  окно пытается вернуться наверх; вернуть фокус на Wayland нельзя — ожидаемое
  ограничение, совпадает с Flutter-версией (ADR-0013).
- «Закрытие в трей» (переключатель), «Скрыть в трей», «Показать/активировать
  окно» и явный «Выход» работают.
- 2026-12-29, повторный прогон: перехват крестика во время удержания работает
  («Закрытие перехвачено: идёт удержание строгого режима»), снятие удержания
  восстанавливает окно.
- Клик по уведомлению (немедленному и отложенным, id=7, 8, 9) доставляет
  `ActionInvoked` с действием `default` и вызывает показ/активацию окна. На
  GNOME/Wayland после клика фокус остаётся у прежнего окна (проверено: фокус
  оставался у VS Code) — ограничение композитора Wayland, совпадает с
  текущим поведением Flutter-версии (ADR-0012: `gtk_window_present` — лучшее
  усилие). На X11 проверить отдельно.
- Файловые диалоги через Avalonia StorageProvider работают: открытие
  (отмена) и сохранение (`spike.txt`).
- В этом прогоне не проверены: отладка в IDE, X11-сессия.

### Android, реальное устройство (2026-12-29, человек + adb)

Устройство: realme RMX5101, Android 17 (API 37), USB-отладка. APK
`dist/release/avalonia-spike-android.apk` установлен через `adb install -r`,
запускается; на экране `Платформа: Android (API 37)`, `notifications=true`,
`androidExtras=true`.

- **Разрешения.** Кнопка «Android: разрешения» показала системный запрос
  `POST_NOTIFICATIONS`, разрешено; `OnRequestPermissionsResult: Granted`;
  `dumpsys package` подтверждает `POST_NOTIFICATIONS: granted=true`.
  Точные будильники уже разрешены (`USE_EXACT_ALARM: granted=true`,
  `SCHEDULE_EXACT_ALARM` объявлен).
- **Уведомление.** Кнопка «Android: уведомление» — `NotificationManager`
  показал уведомление (id=2, заголовок `AvaloniaSpike`, текст «Уведомление
  Android spike»), видно в шторке. После ухода в фон нажатие на уведомление
  открыло `MainActivity` (`topResumedActivity=com.cugap.avalonia_spike/...MainActivity`).
- **Отложенное уведомление.** «Android: будильник 10 с» —
  `AlarmManager.SetExactAndAllowWhileIdle` («точный будильник через 10 с
  запланирован»); приложение свёрнуто; через ~10 с `BroadcastReceiver`
  сработал в фоне и показал уведомление (id=3).
- **Foreground service.** Запуск и остановка работают: `dumpsys activity
  services` показывает `isForeground=true`, `foregroundId=9001`,
  `types=0x1` (dataSync), ongoing-уведомление; после остановки сервиса нет.
- **Экран/блокировка.** «Android: экран/блокировка» применил
  `SetShowWhenLocked/TurnScreenOn/KeepScreenOn`; в `dumpsys window` окно
  приложения стало `mHoldScreenWindow` (keep-screen-on), уведомление
  показалось heads-up. Полноэкранное намерение и пробуждение заблокированного
  экрана из фона в спайке не реализованы — это ограничение спайка, проверить
  при переносе Android-части.
- **Файловые диалоги.** «Выбрать файл» и «Сохранить файл» открывают системный
  DocumentsUI (`PickActivity`); отмена возвращает «Файловый диалог: отменено»
  и «Файловый диалог (сохранение): отменено».
- **Логи.** `adb logcat` с тегом `DOTNET` показывает журнал приложения;
  отладка в IDE на устройстве не проверялась.

### Не проверено из-за отсутствия стенда (принято как остаточный риск, 2026-12-29)

- **Windows 11.** Ручного прогона нет: доступа к Windows 11 сейчас нет.
  Принято как остаточный риск: `win-x64` собирается на Linux, используются
  штатные Avalonia Win32/`TrayIcon`, WinRT toast (`Windows.UI.Notifications`),
  реестр и C# COM-interop для ярлыка с AUMID. Главные непроверенные места —
  доставка клика по toast (`launch="show"` → второй экземпляр) и удержание
  окна на всех мониторах; проверить при первом ручном прогоне на Windows
  (запасной путь для клика — COM-активатор или
  `Microsoft.Toolkit.Uwp.Notifications`).
- **Linux X11.** X11-сессии сейчас нет; предполагается поведение, аналогичное
  текущей Flutter/GTK-версии (Avalonia использует X11-бэкенд по умолчанию):
  окно поверх всех на всех мониторах, фокус по клику на уведомление, трей.
  Проверить, когда сессия X11 станет доступна.
- **Отладка с breakpoints в IDE** не проверялась ни на одной ОС: Debug-сборка
  запускается (проверено на Linux), но пошаговую отладку в IDE ещё предстоит
  подтвердить при разработке.

## Матрица проверок

| Проверка | Linux Wayland | Linux X11 | Windows 11 | Android |
|---|---|---|---|---|
| Сборка с Linux-хоста | ✅ | ✅ | ✅ кросс-публикация `win-x64` | ✅ APK |
| Запуск | ✅ GNOME/Wayland | не проверено (нет стенда), ожидается аналог Flutter | не проверено (нет стенда), принято риском | ✅ Android 17 (API 37) |
| Трей | ✅ создан, хост есть | не проверено | не проверено | не применимо |
| Уведомления и клик | ✅ показ, клик доставляет действие; фокус на Wayland не переходит | не проверено | не проверено | ✅ показ, клик открывает приложение |
| Автозапуск | ✅ XDG `.desktop` | не проверено | не проверено | не проверялся |
| Single instance | ✅ | не проверено | не проверено | не применимо |
| Строгий режим / удержание | ✅ лучшие усилия Wayland: полноэкранный режим, перехват закрытия; фокус не возвращается | не проверено | не проверено | частично: флаги wake/keep-screen-on применены; full-screen intent не реализован |
| Файловые диалоги | ✅ | не проверено | не проверено | ✅ DocumentsUI |
| Отладка в IDE | не проверено | не проверено | не проверено | не проверялась (логи через adb ✅) |

## Решение go/no-go (2026-12-29)

**GO с оговорками.** Стек Avalonia UI + C#/.NET 10 LTS подтверждён на
доступных стендах:

- все три Релиз-артефакта собираются с Linux-хоста (включая кросс-публикацию
  Windows и Android APK); self-contained Linux-сборка запускается без .NET;
- Linux GNOME/Wayland: окно, трей-хост, D-Bus-уведомления и клик, XDG-автозапуск,
  single instance, строгий режим в пределах Wayland (фокус не возвращается —
  как в ADR-0012/0013), перехват закрытия, файловые диалоги;
- Android 17 (API 37): запуск, `POST_NOTIFICATIONS`, точный будильник в фоне,
  уведомления и переход по нажатию, foreground service, `ShowWhenLocked`/
  `TurnScreenOn`/`KeepScreenOn`, файловые диалоги, логи через `adb logcat`.

Остаточные риски (приняты, не блокируют старт тикетов 02–06): Windows 11 и
Linux X11 не проверялись вручную — нет стенда (Windows: штатные
Avalonia/WinRT/реестр, проверить клик по toast и удержание на всех мониторах;
X11: ожидается поведение, аналогичное Flutter/GTK); отладка с breakpoints в
IDE не проверялась; Android-часть строгого режима (полноэкранное намерение,
пробуждение из блокировки) — проверить при переносе.

## Замечания и риски по итогам автоматической части

- **Wayland.** Для нативного Wayland нужен пакет `Avalonia.Wayland` и вызов
  `.UseWaylandWithFallback()` после `.UsePlatformDetect()`; без него окно идёт
  через XWayland. Поведение `Topmost`/позиции окна на Wayland надо проверить
  руками (в спайке для Wayland используется полноэкранный режим как лучшее
  усилие).
- **Windows toast.** Сделан прямой WinRT-путь (`ToastNotificationManager` +
  ярлык в меню «Пуск» с AUMID `Com.Cugap.AvaloniaSpike` через C# COM-interop,
  по образцу текущего C++-раннера; отложенный toast —
  `ScheduledToastNotification`). Выборка клика по toast (`launch="show"` и
  передача аргумента второму экземпляру) требует проверки на Windows 11; если
  аргумент не доходит — запасной путь: COM-активатор или
  `Microsoft.Toolkit.Uwp.Notifications`.
- **Android.** APK подписан debug-ключом; для релиза нужны upload-ключ и
  `applicationId` `com.cugap.work_rest_time_balancer`. В спайке проверяются:
  `NotificationManager` + канал, `AlarmManager` (точный/неточный будильник),
  foreground service (`TypeDataSync`), `ShowWhenLocked`/`TurnScreenOn`/
  `KeepScreenOn`, файловый диалог Avalonia. Ограничения Android 14+ для
  `USE_FULL_SCREEN_INTENT` и точных будильников надо подтвердить на устройстве.
- **Размер.** Self-contained папки/архивы заметно больше Flutter-сборок;
  trim/AOT не используются по решению из спецификации.

## Как проверить вручную

- **Windows 11:** распаковать `spike/AvaloniaSpike/dist/release/avalonia-spike-win-x64.zip`,
  запустить `AvaloniaSpike.Desktop.exe`; кнопки окна: уведомление, отложенное
  через 10 с, автозапуск, строгий режим (перехват закрытия и Alt+F4),
  закрытие в трей, скрыть/показать, диалоги файлов, выход. Повторный запуск
  не открывает второе окно. Отладка: открыть `spike/AvaloniaSpike/AvaloniaSpike.slnx`
  в IDE, собрать Debug, поставить breakpoint в `MainView.axaml.cs`.
- **Linux-десктоп:** запустить `dist/release/linux-x64/AvaloniaSpike.Desktop`
  (проверить X11 и Wayland); те же кнопки; клик по уведомлению должен показать
  окно; проверить иконку в трее и меню; отладка в IDE.
- **Android:** установить `dist/release/avalonia-spike-android.apk`
  (`adb install -r ...`), выдать разрешения кнопкой «Android: разрешения»;
  проверить уведомление, будильник, foreground service и пробуждение экрана;
  логи — `adb logcat | grep -iE 'AvaloniaSpike|DOTNET|mono-rt'`.
