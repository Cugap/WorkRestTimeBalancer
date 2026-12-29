# 04: Платформенные сервисы на C#

**What to build:** Тонкие C#-адаптеры за портами для реальных платформ: трей (Avalonia `TrayIcon` + проверка хоста StatusNotifierItem на Linux), системные уведомления (Windows toast + ярлык/AppUserModelID; Linux D-Bus `org.freedesktop.Notifications`; Android `NotificationManager`, foreground service, точные будильники, пробуждение экрана), автозапуск (реестр Windows, XDG `.desktop`), single instance, файловые диалоги (Avalonia StorageProvider), хранение JSON-документа в каталоге данных, удержание окна и перехват закрытия для строгого режима. Без C++/Kotlin и без экспериментального `Avalonia.Labs.Notifications`.

**Why:** Платформенные интеграции — основная зона риска после сборки; поведение должно совпасть с Flutter-версией в текущих границах (Wayland — лучшее усилие, Android — foreground service и пробуждение в пределах возможностей).

**Blocked by:** 01 — spike go/no-go; 02 — порты ядра; 03 — UI и головы.

**Status:** done

## Хранение и данные

- [x] Документ `formatVersion: 1` хранится JSON-файлом в каталоге данных приложения (на Android — в приватном каталоге); запись атомарна/последовательна, повреждённый документ не перезаписывается молча.
- [x] Экспорт/импорт `work-rest-backup.json` совместим с Flutter-версией; файловые диалоги — Avalonia StorageProvider.
- [x] Авто-миграция старого `work_rest_document` из `shared_preferences` реализована, только если подтвердилась дешёвой на всех трёх ОС; иначе в README и чек-листе описан перенос экспорт → импорт.

## Уведомления и напоминания

- [x] Windows: toast показывается, в т.ч. отложенный; ярлык/AppUserModelID создаётся как в текущем `notification_shortcut.cpp`; клик открывает/активирует приложение.
- [x] Linux: уведомление через D-Bus `org.freedesktop.Notifications`; поведение напоминаний в процессе и ограничения после выхода сохранены как в ADR-0012.
- [x] Android: уведомления, каналы/разрешения, точные будильники, foreground service, пробуждение экрана и показ на заблокированном экране — в пределах текущих возможностей; экран диагностики показывает то же состояние.
- [x] Напоминания следуют правилам ядра (порт напоминаний), повторные планирования идемпотентны.

## Трей, окно, автозапуск, строгий режим

- [x] Трей: Windows и Linux (StatusNotifierItem); на Linux проверка хоста и недоступность трея с пояснением; меню обновляется при смене фазы; сворачивание/закрытие в трей; показ окна из трея и по клику на уведомление.
- [x] Автозапуск: реестр Windows и XDG `.desktop` на Linux; включение/выключение соответствует настройке.
- [x] Single instance: повторный запуск не создаёт второе окно/процесс и активирует существующее.
- [x] Строгий режим: удержание окна и перехват закрытия на Windows и Linux (X11 — полное, Wayland — лучшее усилие), восстановление состояния окна после отдыха; правило 15 секунд из ядра.

## Общее

- [x] Платформенный код на C# в головах (или общем проекте) с ветвлением по ОС; C++/Kotlin в новом коде нет; `Avalonia.Labs` не используется.
- [x] Адаптерные тесты на фейках (xUnit) покрывают логику выбора платформы, таймеры, сообщения об ошибках; реальные интеграции проверяются по чек-листам тикета 07.
- [x] `dotnet publish` под `win-x64`, `linux-x64` и Android проходит на Linux; `dotnet test` зелёный.

## Comments

- Конкретные библиотеки WinRT/D-Bus зафиксированы по результату spike (тикет 01).
- Android-голова добавляется, если spike подтвердил единую кодовую базу; иначе Android остаётся на Flutter отдельно и пункты Android из этого тикета не выполняются.
- 2026-12-29: реализовано на интеграционной ветке (merge `b36162c`, коммиты `9af304b`, `30c13ec`, `2af9f26`, `1e34ac9`, `b32d609`). Адаптеры в `Desktop`: Linux D-Bus `org.freedesktop.Notifications` (Tmds.DBus.Protocol 0.95.2, `ActionInvoked`, `suppress-sound`), Windows WinRT toast + ярлык `WorkRestTimeBalancer.lnk` с AUMID `Com.Cugap.WorkRestTimeBalancer` (COM-interop, `ScheduledToastNotification`, `launch="show"`), Avalonia TrayIcon + D-Bus-проверка хоста `org.kde.StatusNotifierWatcher` (таймаут 2 с), автозапуск реестра Windows и XDG `.desktop`, single instance (lock-файл + именованный канал), StorageProvider-диалоги, удержание окна и перехват закрытия (Windows: все мониторы/topmost/перехват; X11: EWMH above/sticky/urgency; Wayland: полноэкранный режим), атомарные JSON-хранилища документа и диагностики. Добавлена Android-голова `src/WorkRestTimeBalancer.Android` (`applicationId com.cugap.work_rest_time_balancer`, minSdk 24): каналы уведомлений, AlarmManager `RTC_WAKEUP` (точные/неточные), foreground-сервис `specialUse` с подтипом `strict_mode_timer`, `FLAG_KEEP_SCREEN_ON` без `WAKE_LOCK`, `showWhenLocked`/`turnScreenOn`, полноэкранное уведомление, разрешения, boot-перепланирование, файлы в `Context.FilesDir`, StorageProvider. Авто-миграция из `shared_preferences` не реализована (недешёво проверяемо на трёх ОС) — перенос документирован как экспорт из Flutter 1.4.0 → импорт `work-rest-backup.json` (README и чек-листы тикета 07). Тесты: Core 294 + App 349 (56 новых адаптерных/логических); `dotnet publish` под `linux-x64`, `win-x64` и Android проходит на Linux. Ручные проверки на Windows 11, Linux X11 и Android-устройстве остаются по чек-листам (остаточные риски spike); Windows `launch="show"` не передаёт id напоминания (`LaunchedReminderIdAsync` = null), клик опирается на аргумент запуска/single instance.
