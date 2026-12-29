# Avalonia UI + C#/.NET как целевой стек

- **Status**: accepted
- **Обновлено**: spike 2026-12-29 — **go с оговорками**: все три Сборки собираются с Linux-хоста; Linux GNOME/Wayland и Android 17 (API 37) проверены вручную; Windows 11 и Linux X11 не проверялись (нет стенда) — остаточные риски; подробности — в `.scratch/avalonia-migration/spike-results.md`.
- **Обновлено (тикеты 01–05, 08)**: spike подтвердил единую кодовую базу; ядро, UI и платформенные сервисы перенесены в `src/` и `tests/`, Android-голова — `src/WorkRestTimeBalancer.Android`; сборка, проверка и окружение описаны в [docs/build.md](../build.md); cutover и Релиз 2.0.0 — в [тикете 06](../../.scratch/avalonia-migration/issues/06-cutover-reliz-2-0-0.md) [спецификации перехода](../../.scratch/avalonia-migration/spec.md).
- **Обновлено (тикет 06, cutover выполнен)**: Flutter-код (`app/`, `core/`), скрипты `build.ps1`/`check.ps1` и временный `.github/workflows/dotnet-check.yml` удалены; workflow `Check` переведён на .NET и собирает все три Сборки на Linux-раннерах, `windows-latest` — только smoke-тесты. Упоминания Flutter в записи ниже описывают решение и план до cutover.
- **Обновлено (ADR-0016)**: macOS добавлен четвёртой целевой платформой. Требование «все Сборки собираются с одной ОС — Linux» **сохраняется**: macOS публикуется кросс-публикацией `net10.0` с Linux (`-r osx-arm64`/`osx-x64`), без `net10.0-macos` и macOS-раннера. Трекинг активности по-прежнему вне области.
- **Обновлено (macOS, тикеты 01–09)**: в CI добавлен job `build-macos` на `ubuntu-latest` — «Сборка и `release` всех трёх платформ» в Следствиях ниже теперь означает четыре платформы; «Поставка» дополняется двумя macOS-архивами `…-macos-arm64.zip`/`…-macos-x64.zip` с unsigned `.app` (ADR-0016). Формулировки «все три Сборки» и «всех трёх платформ» в записи ниже описывают состояние до добавления macOS.
- **Заменяет**: выбор стека в ADR-0003. Целевые платформы — Android, Windows, Linux (ADR-0012) и macOS (ADR-0016); трекинг активности вне области.

Flutter/Dart не удовлетворяет главному требованию: все три Сборки для Релиза
должны собираться с одной ОС — Linux. `flutter build windows` официально работает
только на Windows-хосте (`flutter_tools` на другой ОС завершает сборку с
ошибкой), поэтому Windows-десктоп собирался отдельным windows-раннером CI.
Мы решили перейти на Avalonia UI + C#/.NET 10 LTS (`net10.0`): `dotnet publish`
с Linux собирает self-contained Windows- и Linux-десктоп, Android остаётся
третьей платформой (Avalonia Android официально поддерживается; общая или
отдельная кодовая база для Android решается по результату spike), а
платформенный код пишется на том же C# — без C++/Kotlin и без MSVC/GTK/CMake/ninja
для сборки desktop-версии.

Переход — полное переписывание ядра и UI 1:1 по поведению с полным паритетом
версии 1.4.0 (редизайн UI и перепроектирование ядра — отдельные будущие этапы).
Сначала короткий spike (1–2 недели) в ветке `spike/avalonia` подтверждает
кросс-сборку Windows с Linux и платформенные интеграции на Windows, Linux и
Android; при провале решение пересматривается. Новый код живёт в том же
репозитории в `src/` и `tests/` рядом с Flutter; Flutter-версия продолжает
релизиться до паритета, затем cutover: workflow `Check` (имя и `run_number`
нельзя менять — ADR-0009) переводится на .NET, Android сохраняет
`applicationId`, upload-ключ и монотонный `versionCode`, первый .NET-Релиз —
2.0.0. Сборка всех трёх платформ и job `release` идут на Linux-раннерах;
`windows-latest` остаётся только для smoke-тестов. Формат документа
`formatVersion: 1` и файл `work-rest-backup.json` остаются совместимыми.

Проект открытый (MIT); все выбранные зависимости permissive, проприетарные
инструменты (например, Avalonia Parcel для подписи и упаковщиков) не требуются.
Установщики и подпись Windows, как и раньше (ADR-0010), вне области.

## Considered Options

- **Flutter** — не проходит жёсткое требование: Windows-десктоп собирается
  только на Windows-хосте (проверено по исходникам `flutter_tools` и
  документации), а Android и Linux уже собираются на Linux.
- **Kotlin Multiplatform + Compose Multiplatform** — официальная документация:
  кросс-компиляция нативных дистрибутивов не поддерживается, Windows-пакет
  собирается только на Windows; плюс JVM/Gradle и свои интеграции под каждую
  ОС.
- **Tauri 2** — кросс-сборка Windows с Linux описана как «last resort», только
  NSIS-инсталлятор, «not tested as much», официально только MSVC-цель; не даёт
  «один SDK / одну команду».
- **Electron** — тяжёлый рантайм, Android вне стека, Windows-сборка с Linux
  через Wine.
- **.NET MAUI** — нет Linux-десктопа.
- **React Native / React Native Windows** — нет зрелого Linux-десктопа.
- **Avalonia UI + .NET** (выбрано) — Windows- и Linux-десктоп и Android
  официально поддерживаются; `dotnet publish -r win-x64` с Linux подтверждён
  документацией Avalonia и .NET; Android 16 (API 36) — Tier 1, Android 12–15 —
  Tier 2; MIT; один язык C# и один SDK. Системных уведомлений у Avalonia нет,
  поэтому их делаем своими тонкими адаптерами (экспериментальный
  `Avalonia.Labs.Notifications` в основу не берём).

## Consequences

- Полное переписывание: оценка порядка 19–29 человеко-недель, без жёсткого
  дедлайна; стартует только после зелёного spike.
- Один язык (C#) для ядра, UI и платформенных сервисов; UI — Avalonia XAML +
  CommunityToolkit.Mvvm, без DI-контейнера; тесты — xUnit +
  Avalonia.Headless.XUnit; `nullable` и предупреждения как ошибки;
  единственная команда проверки — `dotnet test`.
- Платформенные адаптеры свои, тонкие, на C#, за портами: уведомления
  (Windows toast, Linux D-Bus `org.freedesktop.Notifications`, Android
  `NotificationManager`/foreground service), автозапуск (реестр Windows / XDG
  `.desktop`), трей (Avalonia TrayIcon + проверка хоста StatusNotifierItem),
  диалоги (Avalonia StorageProvider), single instance, JSON-файл документа.
- Поставка: self-contained папка x64 (Windows `zip`, Linux `tar.gz` с битом
  исполняемости), универсальный Android APK, `SHA256SUMS.txt`; без single-file,
  trimming, Native AOT и ReadyToRun; без установщиков и подписи Windows.
- Android: `applicationId com.cugap.work_rest_time_balancer`, тот же
  upload-ключ и секреты (ADR-0010), `versionCode` из `run_number` workflow
  `Check`; если spike покажет незрелость Avalonia Android — Android остаётся на
  Flutter отдельно, решение принимается по результату spike.
- Сборка и `release` всех трёх платформ — на Linux-раннерах (Linux-Сборка на
  `ubuntu-22.04` ради glibc 2.35, остальные на `ubuntu-latest`),
  `windows-latest` — только smoke-тесты.
- Спецификация перехода, тикеты и исправленное исследование — в
  `.scratch/avalonia-migration/`.
- Системные уведомления, Wayland-удержание окна и Android-поведение на
  заблокированном экране остаются зонами риска и ручной проверки; границы
  фиксируются в ADR по результатам spike и в чек-листах.
