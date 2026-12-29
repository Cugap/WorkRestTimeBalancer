# Параллельная сборка в CI

- **Status**: accepted
- **Уточняет**: ADR-0009.
- **Обновлено (после cutover на Avalonia UI + C#/.NET 10, ADR-0015)**: все три артефакта и публикация собираются на Linux-раннерах: `build-android` (`ubuntu-latest`), `build-windows` (`ubuntu-latest`, кросс-публикация `win-x64` без MSVC) и `build-linux` (`ubuntu-22.04` ради glibc 2.35), финальный `release` — на `ubuntu-latest`; `windows-latest` выполняет только smoke-проверку `dotnet test` без артефактов. Параллельность, гейт `approve` (`environment: release`) перед подписью Android и публикацией, artifact-обмен, имена ассетов и `SHA256SUMS.txt` сохранены; временный `.github/workflows/dotnet-check.yml` удалён. Триггеры — PR и push в `main` с `src/**`, `tests/**` и инфраструктурой решения; локальные проверка и публикация — `dotnet test` и `dotnet publish` (без PowerShell-скриптов). Запись ниже описывает прежнюю Flutter-схему с `windows-latest` для сборки Windows и `release`.

Раньше релизный пайплайн был последовательным: `check` → `build-linux` →
`release`, причём `release` ждал `build-linux` и собирал Android и Windows
последовательно в одном job'е уже после подтверждения окружения `release`.
Теперь сборки трёх платформ идут параллельными независимыми job'ами:
`build-windows` (`windows-latest`) и `build-linux` (`ubuntu-22.04`) стартуют
сразу после зелёного `check`, а `build-android` (`ubuntu-latest`) — после
подтверждения гейта `approve`. Каждый сам собирает, упаковывает и проверяет
готовый ассет Релиза с итоговым именем и загружает его artifact-ом; проверка
подписи APK перенесена в `build-android` вместе с секретами подписи.

Подтверждение Релиза (`environment: release`) стоит на небольшом гейт-job'е
`approve` перед `build-android`: подтверждение по-прежнему одно на запуск и
требуется до подписи APK и до публикации, не задерживая `build-windows` и
`build-linux`. Финальный job `release` на `windows-latest`
зависит от трёх сборок, скачивает artifact-ы, считает `SHA256SUMS.txt` и
публикует Релиз; секреты подписи ему больше не нужны, а права `contents: write`
и concurrency-правило остаются только у него. Имя workflow, триггер, версия,
номер сборки, тег, имена файлов и идемпотентная публикация не меняются.

Локальные `build.ps1` и `check.ps1` остаются последовательными: два
одновременных `flutter build` в одном каталоге `app/` конфликтуют за `.dart_tool`
и `build`, а `check.ps1` должен остаться одной командой проверки с прежним
контрактом вывода.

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
- Изменения вне `app/**` и `core/**` — только в `.github/**`, `.scratch/**`,
  `docs/**`, README, `build.ps1` или `check.ps1` — автоматического релиза не
  запускают (триггер по `app/**` и `core/**`), поэтому схему проверяют отдельным
  `workflow_dispatch` на `main` после мержа.
- ADR-0009 дополнен ссылкой на этот ADR; решение о `run_number`, версии и теге
  не меняется.
