# Спецификация: Переход на Avalonia UI + C#/.NET

**Status:** done

## Problem Statement

Приложение на Flutter/Dart собирается для Android, Windows и Linux (ADR-0003,
ADR-0012). Android и Linux уже собираются на Linux-хосте, но Windows-десктоп —
только на Windows: `flutter build windows` работает только на Windows-хосте,
поэтому в CI есть отдельный windows-раннер (ADR-0014), а `build.ps1` на Linux
вообще не собирает Windows. Нужна сборка всех трёх Релиз-артефактов с одной
ОС — Linux, при этом проще собирать и отлаживать (один SDK и одна команда, без
MSVC/GTK/CMake/ninja и PowerShell-обвязки) и проще устроить код: один язык для
ядра, UI и платформенных сервисов вместо Dart/Flutter + C++/GTK + Kotlin +
плагинов с обходными путями.

Целевой стек выбран — Avalonia UI + C#/.NET 10 LTS (ADR-0015). Нужно провести
переход управляемо: коротким spike подтвердить рискованные допущения,
перенести ядро, UI и платформенные сервисы 1:1 с полным паритетом версии 1.4.0,
перестроить сборку и CI, выполнить cutover с сохранением преемственности
Android и Релизов и оформить проект как открытый.

## Solution

1. **Spike.** Отдельная ветка `spike/avalonia`, одноразовое минимальное
   приложение на Avalonia + .NET 10: подтвердить сборку Windows-, Linux- и
   Android-артефактов с Linux, запуск и платформенные интеграции на Windows 11,
   Linux (X11/Wayland) и Android, отладку в IDE. Итог — ADR/отчёт с матрицей
   «проверено / ограничения / команды» и решение go/no-go.
2. **Ядро.** `src/WorkRestTimeBalancer.Core` на C# — перенос `core/` 1:1 по
   поведению и границам, все тесты Dart-ядра переносятся в
   `tests/WorkRestTimeBalancer.Core.Tests` (xUnit) как контракт паритета.
3. **UI.** `src/WorkRestTimeBalancer.App` (общий Avalonia UI + ViewModels +
   порты) и `src/WorkRestTimeBalancer.Desktop` (голова Windows+Linux, ручная
   сборка зависимостей); экраны, тексты и поведение 1:1, без редизайна;
   CommunityToolkit.Mvvm + compiled bindings; UI-тесты через
   Avalonia.Headless.XUnit.
4. **Платформенные сервисы.** Тонкие C#-адаптеры за портами: трей (Avalonia
   TrayIcon + проверка хоста StatusNotifierItem), уведомления (Windows toast,
   Linux D-Bus `org.freedesktop.Notifications`, Android
   `NotificationManager`/foreground service), автозапуск (реестр Windows / XDG
   `.desktop`), single instance, файловые диалоги (Avalonia StorageProvider),
   JSON-файл документа `formatVersion: 1`, удержание окна и перехват закрытия
   для строгого режима. Без `Avalonia.Labs`, C++ и Kotlin.
5. **Сборка и CI.** `dotnet test` из корня — единственная команда проверки;
   `dotnet publish` self-contained под `win-x64`/`linux-x64`/Android без
   Native AOT/ReadyToRun/trim/single-file; на время миграции отдельный
   временный workflow `dotnet-check.yml`; Flutter-версия продолжает релизиться.
6. **Cutover и Релиз 2.0.0.** После паритета Flutter удаляется, `Check`
   переводится на .NET с сохранением имени, `run_number`, гейта `approve`,
   форматов и имён ассетов; все сборки и публикация — на Linux-раннерах,
   `windows-latest` — только smoke-тесты; Android сохраняет `applicationId`,
   upload-ключ и монотонный `versionCode`.
7. **Документация и лицензия.** README, AGENTS.md и чек-листы ручной проверки
   под новый стек; `LICENSE` (MIT); `GLOSSARY.md` не меняется. Исправленное
   исследование — в [research.md](research.md) (исходный `update.md` удалён).

## User Stories

1. Как пользователь Linux, я хочу собирать Windows-, Linux- и Android-артефакты
   на одной ОС (Linux), чтобы не держать Windows-хост для сборки.
2. Как разработчик, я хочу собирать и отлаживать desktop-версии одним .NET SDK
   и одной командой на Linux и Windows, с breakpoints в IDE, без MSVC,
   GTK/CMake/ninja и PowerShell-обвязки.
3. Как агент, я хочу одну команду проверки `dotnet test`, которая гоняет тесты
   и анализаторы на обеих ОС.
4. Как пользователь, я хочу, чтобы функции, тексты, поведение и данные
   (настройки, журнал, экспорт/импорт) совпадали с 1.4.0.
5. Как пользователь Android, я хочу обновляться поверх установленной
   Flutter-версии (`applicationId`, тот же upload-ключ, растущий `versionCode`)
   и получать APK в каждом Релизе.
6. Как пользователь Windows и Linux, я хочу те же трей, уведомления,
   автозапуск и строгий режим в текущих границах (Wayland — лучшее усилие).
7. Как владелец, я хочу, чтобы Flutter-Релизы продолжали выходить до паритета,
   а первый .NET-Релиз вышел как 2.0.0 с теми же именами ассетов и схемой
   тегов.
8. Как участник открытого проекта, я хочу MIT-лицензию и только
   permissive-зависимости.
9. Как агент и человек, я хочу видеть ADR, спецификацию, тикеты и исправленное
   исследование в репозитории, а не во временном `update.md`.
10. Как владелец, я хочу, чтобы редизайн UI и перепроектирование ядра
    оставались отдельными будущими этапами.

## Tickets

- [01: Spike Avalonia: сборка с Linux и платформенные интеграции](issues/01-spike-avalonia.md)
- [02: Перенос ядра на C# с тестами паритета](issues/02-perenos-yadra.md)
- [03: Перенос UI на Avalonia](issues/03-perenos-ui.md)
- [04: Платформенные сервисы на C#](issues/04-platformennye-servisy.md)
- [05: Сборка, проверка и CI нового стека](issues/05-sborka-proverka-ci.md)
- [06: Cutover и Релиз 2.0.0](issues/06-cutover-reliz-2-0-0.md)
- [07: Документация и чек-листы нового стека](issues/07-dokumentaciya-i-chek-listy.md)
- [08: Лицензия MIT](issues/08-licenziya-mit.md)

Порядок: 01 (go/no-go) → 02 → 03 → 04 → (05 и 07 параллельно) → 06; 08 можно
выполнять в любой момент. Без зелёного 01 остальные тикеты не начинаются.

## Implementation Decisions

### Стек и границы

- Целевой стек — Avalonia UI + C#/.NET 10 LTS (`net10.0`); один язык для ядра,
  UI и платформенных сервисов; без C++ и Kotlin в новом коде (ADR-0015).
- Целевые платформы — Android, Windows, Linux. macOS и глобальный трекинг
  активности вне области (ADR-0002, ADR-0006, ADR-0012).
- Полный функциональный паритет с 1.4.0: ритм (короткий/длинный отдых, обед,
  отложение, пропуск, пауза/завершение), ротация упражнений и набор 40–80,
  настройки с валидацией, экспорт/импорт JSON и журнал, восстановление после
  перезапуска, уведомления, трей и сворачивание, автозапуск, строгий режим
  (Windows/Linux в текущих границах, Android — foreground-сервис и
  пробуждение), экран диагностики, русские тексты.
- Ядро и UI переносятся 1:1 по поведению и границам; редизайн UI и
  перепроектирование ядра — отдельные будущие этапы, в миграцию не входят.
- Проект открытый, лицензия MIT; все зависимости permissive; проприетарные
  инструменты (Avalonia Parcel, DevTools) не требуются.

### Структура решения

- Минимум проектов, без `Platform.*` библиотек. Платформенный код — на C# в
  головах, ветвление по ОС в рантайме/условной компиляцией.
- Если spike подтвердит Android в Avalonia: `src/WorkRestTimeBalancer.Core`
  (чистая логика, без Avalonia), `src/WorkRestTimeBalancer.App` (общий Avalonia
  UI + ViewModels + порты), `src/WorkRestTimeBalancer.Desktop` (голова
  Windows+Linux + платформенные сервисы), `src/WorkRestTimeBalancer.Android`
  (голова Android), `tests/WorkRestTimeBalancer.Core.Tests`,
  `tests/WorkRestTimeBalancer.App.Tests`.
- Если Android придётся оставить отдельно: `Core` + `Desktop` (UI внутри) +
  тесты; Android остаётся на Flutter отдельным продуктом в том же репозитории
  (запасной вариант, решение — по результату spike).
- Порты ядра (`LocalDocumentStore`, файловый шлюз, напоминания) сохраняются по
  смыслу; новых слоёв не добавляем.

### Ядро и данные

- Поведение и границы `core/` переносятся 1:1; из .NET — только язык (nullable,
  `async Task`, records/immutable-модели). Понятия — по `GLOSSARY.md`.
- Формат документа `formatVersion: 1` и экспорт/импорт `work-rest-backup.json`
  сохраняются без изменений; повреждённый или чужой документ отклоняется без
  потери данных; экспорт старой Flutter-версии импортируется новой.
- Локальное хранение — JSON-файл в каталоге данных приложения (на Android — в
  приватном каталоге). Авто-миграция старого `work_rest_document` из
  `shared_preferences` — только если подтвердится дешёвой на всех платформах;
  иначе перенос документируется как экспорт в старой версии → импорт в новой.

### UI, MVVM и тесты

- UI 1:1: те же экраны, тексты, расположение и поведение, без редизайна.
- Avalonia XAML с compiled bindings; MVVM через CommunityToolkit.Mvvm; без
  ReactiveUI и без DI-контейнера — ручная сборка зависимостей в точке входа
  головы + constructor injection; интерфейсы только на границах для фейков в
  тестах.
- Тесты — xUnit; все тест-кейсы ядра переносятся в xUnit как контракт
  паритета; тесты оболочки переносятся по смыслу (поведенческие и адаптерные
  на фейках — xUnit, экранные — Avalonia.Headless.XUnit; чисто
  Flutter-механические не переносятся).
- В проектах `nullable` включён, предупреждения анализаторов — ошибки сборки
  (`TreatWarningsAsErrors`), `.editorconfig`.

### Платформенные сервисы

- Свои тонкие C#-адаптеры за интерфейсами, без экспериментального
  `Avalonia.Labs.Notifications`.
- Уведомления: Windows toast через WinRT/Windows API (+ ярлык/AppUserModelID),
  Linux — D-Bus `org.freedesktop.Notifications`, Android —
  `NotificationManager`, foreground service, точные будильники, пробуждение
  экрана. Конкретные библиотеки для WinRT/D-Bus подтверждаются в spike.
- Трей — Avalonia TrayIcon + проверка хоста StatusNotifierItem на Linux (в
  GNOME без AppIndicator трей недоступен с пояснением); автозапуск — реестр
  Windows и XDG `.desktop`; файловые диалоги — Avalonia StorageProvider;
  single instance — мьютекс/лок-файл; удержание окна и перехват закрытия
  строгого режима — по образцу текущего поведения (X11 — полное, Wayland —
  лучшее усилие).
- Android-преемственность: `applicationId` `com.cugap.work_rest_time_balancer`
  и тот же upload-ключ/секреты (ADR-0010); `versionCode` продолжает браться
  из `run_number` workflow `Check`.

### Spike

- 1–2 недели, ветка `spike/avalonia`, код одноразовый (в `main` не мержится).
- Проверяет только рискованные места: кросс-сборку Windows/Android с Linux,
  уведомления, трей, автозапуск, single instance, удержание окна/перехват
  закрытия, Android foreground service/пробуждение/файловый диалог, отладку в
  IDE на Linux и Windows.
- Результат — ADR/отчёт с матрицей «проверено / ограничения / команды» и
  решение go/no-go; ручные прогоны на Windows 11 и Android выполняет человек.

### Репозиторий и выкатка

- Тот же репозиторий, новый каталог рядом с Flutter (`src/`, `tests/`); Flutter
  остаётся рабочим и релизится до паритета.
- Временный workflow `dotnet-check.yml` (имя не `Check`) на PR и push с
  `src/**`, `tests/**`, файлами решения: `dotnet test` на `ubuntu-latest` и
  `windows-latest` (smoke), без артефактов и секретов.
- При cutover: Flutter (`app/`, `core/`, скрипты Flutter) удаляется, `Check`
  переводится на .NET с сохранением имени, `run_number`, гейта `approve`,
  форматов и имён ассетов; временный workflow удаляется.
- Все три Релиз-артефакта собираются на Linux-раннерах: Linux — на
  `ubuntu-22.04` (glibc 2.35), Windows и Android — на `ubuntu-latest`; job
  `release` — на Ubuntu; `windows-latest` — только smoke-тесты.
- Версия переезжает в одно место .NET-решения (`Directory.Build.props` /
  `Version`); первый .NET-Релиз — **2.0.0**; тег `v<version>+build.<run_number>`
  и имена ассетов сохраняются; ADR-0009/0014 адаптируются.

### Поставка

- Self-contained publish, обычная папка с exe/dll/data; Windows `zip`, Linux
  `tar.gz` (бит исполняемости сохраняется), универсальный Android APK,
  `SHA256SUMS.txt`; только x64 для Windows/Linux.
- Без single-file, trimming, Native AOT и ReadyToRun; без установщиков и
  подписи Windows (как в ADR-0010).
- Локально — `dotnet publish` без отдельного build-скрипта; упаковка — шагами
  CI.

### Документация

- ADR-0015 заменяет выбор стека из ADR-0003; ADR-0003 помечен как superseded.
- Спецификация и тикеты — `.scratch/avalonia-migration/`; исправленное
  исследование — [research.md](research.md); `update.md` удалён.
- `GLOSSARY.md` не меняется: понятия и определения «Сборка» и «Релиз» остаются
  в силе.
- README, AGENTS.md и `docs/agents/*-verification.md` обновляются под новый
  стек (тикет 07).

## Testing Decisions

- Контракт паритета — перенесённые тест-кейсы ядра и поведенческие тесты
  оболочки; сценарии из `core/test` и `app/test` переносятся по смыслу.
- Автотесты покрывают логику за фейками (хранилище, файлы, уведомления,
  окно, трей, строгий режим, фоновые порты) через xUnit и
  Avalonia.Headless.XUnit.
- Реальные платформенные интеграции (уведомления на ОС, GTK/трей, реестр, XDG,
  Android foreground service и пробуждение, удержание окна) проверяются вручную
  по чек-листам под новый стек.
- Единая команда проверки — `dotnet test` из корня решения (тесты и
  анализаторы через сборку), на Linux и Windows; CI гоняет её на обеих ОС.

## Out of Scope

- macOS и глобальный трекинг активности (ADR-0002, ADR-0006, ADR-0012).
- Редизайн UI (отдельный будущий этап после паритета) и перепроектирование
  ядра.
- Установщики (MSI/NSIS/deb/AppImage/dmg) и подпись Windows.
- Автомиграция старого `shared_preferences` как жёсткое требование (только
  если дёшево; иначе экспорт → импорт).
- Переписывание Android на Kotlin/Compose и снятие Android с целей.
- Изменение пользовательского поведения и функций относительно 1.4.0.
- Изменение `GLOSSARY.md`.

## Further Notes

- Оценка update.md — 19–29 человеко-недель — порядок величины, не дедлайн.
- Открытые вопросы, которые закрывает spike: выбор библиотек для WinRT/D-Bus,
  зрелость Avalonia Android (общая кодовая база или Android отдельно),
  достижимость дешёвой авто-миграции данных, размер self-contained папки,
  отладка в IDE на обеих ОС.
- При провале spike по ключевым пунктам решение пересматривается, полное
  переписывание не начинается.

## Comments

- 2026-12-29: спецификация составлена по итогам grilling-сессии; решения
  согласованы владельцем. Исходный временный `update.md` перенесён исправленным
  в [research.md](research.md) и удалён.
- 2026-12-29: тикет 01 (spike) закрыт со статусом done, решение **go с
  оговорками** (см. [spike-results.md](spike-results.md)); тикеты 02–08
  разблокированы для работы.
- 2026-12-29: все тикеты 01–08 реализованы на интеграционной ветке
  `avalonia-migration` (мержи тикетов 02–08; финальные `e452651` и `4961dbe`):
  стек Avalonia UI + C#/.NET 10, ядро/UI/платформенные сервисы перенесены 1:1,
  `Check` переведён на .NET, Flutter удалён, версия 2.0.0, документация и MIT
  готовы. Проверка `dotnet test`: Core 294 + App 349. Code review (Standards и
  Spec) пройден, замечания исправлены.
- 2026-12-29: PR #25 влит в `main` (squash `0590799`); workflow `Check` на push
  в `main` (run 52445532898) зелёный на всех job'ах, Релиз `v2.0.0+build.80`
  опубликован с четырьмя файлами. Открытыми остаются только ручные проверки по
  чек-листам и установка APK поверх 1.4.0 (пункты тикета 06).
