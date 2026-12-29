# Параллельная сборка в CI

- **Status**: accepted
- **Уточняет**: ADR-0009.
- **Обновлено (после cutover на Avalonia UI + C#/.NET 10, ADR-0015)**: все три Сборки и публикация собираются на Linux-раннерах: `build-android` (`ubuntu-latest`), `build-windows` (`ubuntu-latest`, кросс-публикация `win-x64` без MSVC) и `build-linux` (`ubuntu-22.04` ради glibc 2.35), финальный `release` — на `ubuntu-latest`; `windows-latest` выполняет только smoke-проверку `dotnet test` без Сборок. Параллельность, гейт `approve` (`environment: release`) перед подписью Android и публикацией, обмен готовыми файлами Сборок через artifact-ы GitHub Actions, имена ассетов и `SHA256SUMS.txt` сохранены; временный `.github/workflows/dotnet-check.yml` удалён. Триггеры: push (в любую ветку) и `pull_request` с `src/**`, `tests/**` и инфраструктурой решения (`WorkRestTimeBalancer.slnx`, `Directory.Build.props`, `Directory.Packages.props`, `global.json`); `.github/**` входит только в `pull_request.paths`, поэтому изменения workflow/CI проверяются на PR, а push только с `.github/**` Релиз не запускает; Релиз — только на `main` (push или `workflow_dispatch`), ручной запуск на другой ветке — только проверки. Локальные проверка и публикация — `dotnet test` и `dotnet publish` (без PowerShell-скриптов). Запись ниже (включая Considered Options и Consequences) описывает прежнюю Flutter-схему с `windows-latest` для сборки Windows и `release`; её упоминания локальных `build.ps1`/`check.ps1` и триггера по `app/**`/`core/**` — исторические, до cutover.

(Исторически, до cutover на Avalonia UI + C#/.NET 10; см. обновление выше.)
Раньше релизный пайплайн был последовательным: `check` → `build-linux` →
`release`, причём `release` ждал `build-linux` и собирал Android и Windows
последовательно в одном job'е уже после подтверждения окружения `release`.
Теперь сборки трёх платформ идут параллельными независимыми job'ами:
`build-windows` (`windows-latest`) и `build-linux` (`ubuntu-22.04`) стартуют
сразу после зелёного `check`, а `build-android` (`ubuntu-latest`) — после
подтверждения гейта `approve`. Каждый сам собирает, упаковывает и проверяет
готовый ассет Релиза с итоговым именем и загружает его как artifact GitHub
Actions; проверка подписи APK перенесена в `build-android` вместе с секретами
подписи.

Подтверждение Релиза (`environment: release`) стоит на небольшом гейт-job'е
`approve` перед `build-android`: подтверждение по-прежнему одно на запуск и
требуется до подписи APK и до публикации, не задерживая `build-windows` и
`build-linux`. Финальный job `release` (исторически на `windows-latest`)
зависит от трёх сборок, скачивает готовые файлы Сборок, считает `SHA256SUMS.txt`
и публикует Релиз; секреты подписи ему больше не нужны, а права
`contents: write` и concurrency-правило остаются только у него. Имя workflow,
триггер, версия, номер сборки, тег, имена файлов и идемпотентная публикация не
меняются.

(Исторически, до cutover.) Локальные `build.ps1` и `check.ps1` оставались
последовательными: два одновременных `flutter build` в одном каталоге `app/`
конфликтуют за `.dart_tool` и `build`, а `check.ps1` должен был оставаться одной
командой проверки с прежним контрактом вывода. После перехода на Avalonia UI +
C#/.NET 10 оба скрипта удалены: локальная проверка — `dotnet test`, локальная
публикация — `dotnet publish`.

## Considered Options

- Оставить последовательную схему: Linux блокирует старт Android и Windows, а
  те собираются друг за другом.
- Распараллелить шаги внутри одного job'а или параллелить локальный
  `build.ps1 -Target all`: шаги GitHub Actions последовательны, а параллельные
  сборки Flutter в одном каталоге конфликтуют.
- Собирать Android на `windows-latest`: меньше изменений в шагах, но дороже и
  медленнее; Android SDK уже есть в образе `ubuntu-latest`.
- Подтверждение только на финальном `release`: все сборки идут сразу, но
  подпись Android происходит до подтверждения; выбран гейт перед
  `build-android`, чтобы подтверждение по-прежнему стояло до подписи и до
  публикации.
- Новый workflow или переименование `check.yml`: нельзя — `run_number` привязан
  к workflow, а Android `versionCode` обязан только расти (ADR-0009).

## Consequences

- Время от push до Релиза определяется самым медленным из трёх build-job'ов и
  ожиданием подтверждения для Android, а не суммой сборок; `build-windows` и
  `build-linux` не ждут подтверждения.
- Подтверждение запрашивается на гейт-job'е `approve` один раз на запуск; пока
  его нет, `build-android` и финальный `release` ждут.
- Секреты `ANDROID_KEYSTORE_*` читает `build-android` (они секреты
  репозитория); финальному `release` нужен только `github.token`.
- Промежуточные push по-прежнему могут остаться без Релиза: правило
  concurrency сохраняется на job'е публикации.
- (Исторически, до cutover.) Изменения вне `app/**` и `core/**` — только в
  `.github/**`, `.scratch/**`, `docs/**`, README, `build.ps1` или `check.ps1` —
  автоматического релиза не запускали (триггер по `app/**` и `core/**`),
  поэтому схему проверяли отдельным `workflow_dispatch` на `main` после мержа.
  Сейчас push-триггер ограничен `src/**`, `tests/**` и инфраструктурой решения;
  push только с `.github/**` (CI-only, dependabot), `docs/**` или `.scratch/**`
  Релиз не запускает, а `.github/**` проверяется на PR (`pull_request.paths`)
  или вручную через `workflow_dispatch`.
- ADR-0009 дополнен ссылкой на этот ADR; решение о `run_number`, версии и теге
  не меняется.
