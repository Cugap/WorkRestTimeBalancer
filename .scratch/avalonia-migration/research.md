# Исследование: переход с Flutter на Avalonia UI + C#/.NET

Исходный черновик `update.md` перенесён сюда 2026-12-29, исправлен по
официальным источникам (проверка 2026-12-29) и дополнен решениями из
grilling-сессии; сам `update.md` удалён. Принятые решения — в
[ADR-0015](../../docs/adr/0015-avalonia-ui-i-net-kak-stek.md), план и тикеты —
в [спецификации](spec.md).

**Обновлено после переноса:** раздел «Текущее состояние проекта» ниже описывает
репозиторий на момент исследования, до cutover (Flutter 1.4.0). Новый стек
живёт в `src/` и `tests/`; структура, требования, `dotnet test` и `dotnet publish`
описаны в [ADR-0015](../../docs/adr/0015-avalonia-ui-i-net-kak-stek.md),
[docs/build.md](../../docs/build.md) и README; cutover и Релиз 2.0.0 — тикет 06.
Исследование сохранено как история решения.

## Требования перехода

- Все три Релиз-артефакта — Android APK, Windows-zip, Linux-`tar.gz` — собираются
  с Linux-хоста: локально и в CI. Windows-раннер в CI допустим только для
  smoke-тестов, не для производства артефактов.
- Windows-хост как вторая машина сборки и отладки желателен, но не блокирует.
  Отладка — на целевой ОС, с breakpoints в IDE.
- Сборка и отладка проще: один SDK и одна команда для desktop на обеих ОС, без
  MSVC, GTK/CMake/ninja и PowerShell-обвязки; меньше платформенного кода на
  разных языках. Горячая перезагрузка UI — приятный бонус, не требование.
- Структура кода проще: один язык для ядра, UI и платформенных сервисов,
  минимум проектов; разделение «чистое ядро / оболочка» сохраняется.
- Android остаётся обязательной платформой: подписанный APK в каждом Релизе,
  тот же `applicationId` и upload-ключ. Единая кодовая база с desktop
  желательна; отдельный стек для Android допустим как запасной вариант по
  результату spike.
- macOS и глобальный трекинг активности — вне области: по ADR-0002 управление
  только ручное, без сенсоров активности; по ADR-0006 iOS выведен из MVP; по
  ADR-0012 целевые платформы — Android, Windows и Linux.
- Полный функциональный паритет с версией 1.4.0. Ядро и UI переносятся 1:1;
  редизайн UI и перепроектирование ядра — отдельные будущие этапы.
- Открытый исходный код (MIT); все зависимости permissive, проприетарные
  инструменты не требуются.

## Текущее состояние проекта (на момент исследования, до cutover)

Проект на Flutter/Dart разделён на `core/` (чистое Dart-ядро `work_rest_core`,
~4,1 тыс. строк) и `app/` (Flutter-оболочка: ~6,0 тыс. строк Dart, ~2,3 тыс.
строк C++/GTK в раннерах Windows и Linux, ~0,5 тыс. строк Kotlin на Android).
Тестов: ядро — ~18 файлов (~7,3 тыс. строк), оболочка — ~8,3 тыс. строк.
Целевые платформы — Android, Windows, Linux (ADR-0003, ADR-0012).

Зависимости `app`: `flutter_local_notifications` 22.3.3, `tray_manager`,
`dbus`, `win32_registry`, `ffi`, `file_picker`, `shared_preferences`, `timezone`.

Сборка (ADR-0014):

- `build-android` — `ubuntu-latest`: Android собирается на Linux;
- `build-linux` — `ubuntu-22.04`: Linux собирается на Linux (база glibc 2.35,
  x86_64);
- `build-windows` — `windows-latest`: Windows-десктоп собирается только на
  Windows;
- `release` — `windows-latest`: публикация.

Скрипты `check.ps1` и `build.ps1` написаны на PowerShell и на Linux требуют
`pwsh`. Документ настроек хранится JSON-строкой (`formatVersion: 1`) в
`shared_preferences` под ключом `work_rest_document`; экспорт/импорт —
`work-rest-backup.json`.

## Матрица кандидатов

| Вариант | Windows-десктоп с Linux | Android | Итог |
|---|---|---|---|
| **Flutter + CI** | ❌ только Windows-хост | ✅ (Linux-хост) | не проходит жёсткое требование |
| **Avalonia UI + .NET** | ✅ `dotnet publish -r win-x64` с Linux | ✅ официально (Android 16 — Tier 1, 12–15 — Tier 2) | **выбран** |
| **Kotlin Multiplatform + Compose** | ❌ кросс-компиляция не поддерживается | ✅ | отсеян |
| **Tauri 2 + Rust** | ⚠️ «last resort»/экспериментально, только NSIS | ✅ (Tauri 2) | отсеян: риск и не «один SDK» |
| **Electron** | ⚠️ через Wine | ❌ | отсеян |
| **.NET MAUI** | ✅ (кросс-сборка) | ✅ | нет Linux-десктопа |
| **React Native** | ❌ | ✅ | нет зрелого Linux-десктопа |

## Проверенные факты

### Flutter

- Windows-десктоп требует Windows-хоста (Visual Studio с workload C++), Linux —
  Linux-хоста; `flutter_tools` явно завершает `build windows`/`build linux` на
  неподходящей ОС (`throwToolExit`). Кросс-компиляции Windows с Linux нет.
- Android собирается на Linux (официально).
- `flutter_local_notifications` (актуальная 23.2.0; в репозитории закреплена
  22.3.3) поддерживает Android, iOS, Windows, Linux, macOS, Web.

### Avalonia UI + .NET

- Официально поддерживаются Windows, Linux, macOS, Android, iOS, WebAssembly.
- `dotnet publish -c Release -r <RID>` публикует под другой RID с любой ОС;
  Avalonia подтверждает сборку Windows/macOS-пакетов и `.app` с любой ОС.
  Оговорки:
  - Native AOT не поддерживает кросс-компиляцию между ОС;
  - ReadyToRun: Linux-хост не собирает Windows-R2R (Windows-хост собирает
    Linux-R2R);
  - подпись Authenticode с Linux — только сторонними средствами
    (JSign/Parcel; Parcel коммерческий); `signtool` — только Windows;
  - запуск и проверка win-x64 всё равно нужны на Windows (машина/VM/Wine).
- Avalonia desktop не использует ворклоад `net*-macos`: свой нативный бэкенд,
  `.app` собирается с Linux/Windows; ручная подпись/нотаризация macOS требуют
  Mac (вне области).
- Android (по странице поддерживаемых платформ): Android 16 (API 36) — Tier 1,
  Android 12–15 (API 31–35) — Tier 2, API ≤30 — Tier 3; минимум .NET 10;
  сборка требует `dotnet workload install android`, Android SDK и JDK 11+
  (в проекте для Flutter уже используется JDK 17).
- Актуальные .NET: 10 — LTS (10.0.16, EOL 2028-11-14), 11 — STS (11.0.1);
  .NET 8 и 9 сняты с поддержки 2026-11-10. Целевой TFM — `net10.0`.
- Трей: `TrayIcon` встроен — Windows и macOS полностью; Linux — при наличии
  StatusNotifierItem/AppIndicator (в GNOME нужно расширение); на
  Android/iOS/браузере не поддерживается.
- Системных уведомлений у Avalonia нет: `WindowNotificationManager` показывает
  toast только внутри окна; у `TrayIcon` нет balloon-API.
  `Avalonia.Labs.Notifications` — экспериментальный (Windows WinRT toast,
  Linux D-Bus portal, Android/iOS/браузер; desktop-цель — только Windows+Linux,
  macOS-десктопа нет). `DesktopNotifications.Avalonia` заброшен (архив 2023).
  Решение: свои тонкие адаптеры на C#.
- SharpHook (вне области перехода, но для полноты): Windows, macOS, Linux
  x64/arm; в v8 Linux поддерживает и X11, и Wayland (Wayland — с ограничениями
  и правами на `/dev/input`, `/dev/uinput`), MIT, активно поддерживается
  (8.0.3, 2026-11-15).

## Что было неверно в исходном update.md

1. Утверждение «SharpHook на Linux только X11 / Wayland требует отдельного
   fallback» устарело: v8 поддерживает Wayland нативно с ограничениями.
2. «Avalonia Android — Tier 2» — неточно: Android официально поддерживается,
   Android 16 (API 36) — Tier 1, Android 12–15 — Tier 2.
3. Кросс-сборка Avalonia подтверждена, но опущены ограничения Native AOT и
   ReadyToRun и то, что подпись Authenticode и запуск win-x64 требуют Windows
   или сторонних/лицензируемых инструментов.
4. Про уведомления сказано мягче, чем есть: встроенных системных уведомлений
   нет, `Avalonia.Labs` экспериментальный; нужны свои адаптеры.
5. Предпосылки про macOS и «будущий глобальный трекинг активности» не
   подтвердились: они не входят в цели и противоречат ADR-0002/0006/0012.
6. Архитектура из 7 .NET-проектов и установщики MSI/NSIS/deb/AppImage/dmg
   отклонены: решены минимум проектов и сохранение текущих форматов поставки
   (zip/tar.gz/APK), без установщиков и подписи Windows.
7. Черновик не учитывал преемственность Android (`applicationId`, upload-ключ,
   `versionCode` из `run_number` workflow `Check`, ADR-0009/0010) и открытый
   код.

## Риски и вопросы для spike

- Системные уведомления на трёх ОС (Windows toast + ярлык/AppUserModelID, Linux
  D-Bus, Android notification/foreground service/точные будильники).
- Зрелость Avalonia Android для экрана отдыха, уведомлений на заблокированном
  экране и пробуждения.
- Удержание окна и перехват закрытия строгого режима на Windows/Linux в
  пределах текущих возможностей X11/Wayland.
- Кросс-сборка Windows с Linux без Native AOT/ReadyToRun; размер
  self-contained папки.
- Отладка с breakpoints в IDE на Linux и Windows.
- Автомиграция старого хранилища `shared_preferences` — только если дёшево;
  иначе перенос экспортом/импортом (формат JSON сохраняется).

## Источники

- Flutter: [Windows setup](https://docs.flutter.dev/platform-integration/windows/setup),
  [Linux setup](https://docs.flutter.dev/platform-integration/linux/setup),
  [Android setup](https://docs.flutter.dev/platform-integration/android/setup),
  [build_windows.dart](https://github.com/flutter/flutter/blob/master/packages/flutter_tools/lib/src/commands/build_windows.dart),
  [build_linux.dart](https://github.com/flutter/flutter/blob/master/packages/flutter_tools/lib/src/commands/build_linux.dart).
- Avalonia: [Supported platforms](https://docs.avaloniaui.net/docs/supported-platforms),
  [Android guide](https://docs.avaloniaui.net/docs/platform-specific-guides/android),
  [macOS deployment](https://docs.avaloniaui.net/docs/deployment/macos),
  [TrayIcon](https://docs.avaloniaui.net/controls/navigation/trayicon),
  [Notifications how-to](https://docs.avaloniaui.net/docs/how-to/notifications-how-to),
  [Avalonia.Labs.Notifications](https://github.com/AvaloniaUI/Avalonia.Labs/tree/main/src/Avalonia.Labs.Notifications).
- .NET: [Publishing/RIDs](https://learn.microsoft.com/en-us/dotnet/core/deploying/),
  [Native AOT cross-compile](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/cross-compile),
  [ReadyToRun](https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run),
  [Single-file](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview),
  [Release metadata](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json).
- Альтернативы: [Compose native distributions](https://kotlinlang.org/docs/multiplatform/compose-native-distribution.html),
  [Tauri Windows Installer](https://v2.tauri.app/distribute/windows-installer/).
- SharpHook: [репозиторий](https://github.com/TolikPylypchuk/SharpHook),
  [ограничения ОС](https://sharphook.tolik.io/articles/os-constraints.html).
- Плагин: [flutter_local_notifications](https://pub.dev/packages/flutter_local_notifications).
