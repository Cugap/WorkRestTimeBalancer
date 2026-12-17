# Спецификация: Параллельная сборка в CI

**Status:** done

## Problem Statement

Релизный пайплайн в `.github/workflows/check.yml` последовательный: `check` →
`build-linux` → `release`. Job `release` ждёт `build-linux` и уже после
подтверждения окружения `release` собирает на одном `windows-latest`
сначала Android, затем Windows. Linux блокирует старт сборки Android и Windows,
а те собираются друг за другом, поэтому время от push до Релиза — сумма времени
всех сборок.

При этом каждая платформа уже умеет собираться отдельной командой
`build.ps1 -Target <platform>`, а Android SDK есть и в образе `ubuntu-latest`.
Нужна нормальная параллельная схема: после зелёного `check` три платформы
собираются одновременно, подтверждение Релиза остаётся одно и по-прежнему стоит
до подписи APK и до публикации.

## Solution

1. **Параллельные build-job'ы.** После `check` стартуют `build-android`
   (`ubuntu-latest`), `build-windows` (`windows-latest`) и `build-linux`
   (`ubuntu-22.04`). Каждый job сам читает версию из `app/pubspec.yaml`,
   собирает свою платформу, упаковывает готовый ассет Релиза с итоговым именем,
   проверяет его и загружает artifact-ом. Проверка подписи APK и секреты
   `ANDROID_KEYSTORE_*` переезжают в `build-android`.
2. **Гейт подтверждения и публикация.** Небольшой job `approve` с
   `environment: release` стоит после `check` и перед `build-android`:
   подтверждение одно на запуск, `build-windows` и `build-linux` стартуют без
   ожидания, а `build-android` и затем `release` без него не идут. Финальный
   job `release` на `windows-latest` только скачивает три artifact-а, проверяет
   имена, считает `SHA256SUMS.txt` и публикует Релиз с прежними тегом,
   идемпотентностью и concurrency-правилом.
3. **Документация и проверка.** ADR-0014, пометки в ADR-0009/0010, README
   «Релизы», комментарии workflow; ручная проверка новой схемы отдельным
   тикетом (`ready-for-human`).

Локальные `build.ps1` и `check.ps1` по поведению не меняются. PR идёт первым,
до PR строгого режима Linux; его изменения (`.github/**`, `.scratch/**`,
README) авторелиз не запускают, а Релиз 1.4.0 затем собирается уже новой
схемой.

## User Stories

1. Как владелец, я хочу, чтобы после push в `main` Android, Windows и Linux
   собирались одновременно, чтобы Релиз выходил быстрее.
2. Как владелец, я хочу, чтобы красный `check` по-прежнему не пускал к сборке
   и публикации.
3. Как владелец, я хочу, чтобы подтверждение Релиза оставалось одно на запуск и
   по-прежнему требовалось до подписи Android-APK и до публикации.
4. Как владелец, я хочу, чтобы подпись и проверка APK выполнялись в
   `build-android`, а финальный `release` не имел доступа к секретам подписи.
5. Как владелец, я хочу, чтобы имена файлов, `SHA256SUMS.txt`, тег, номер
   сборки, заметки и идемпотентность публикации не изменились.
6. Как владелец, я хочу, чтобы промежуточный push мог остаться без Релиза, а
   выполняющаяся публикация не обрывалась — как и раньше.
7. Как пользователь, я хочу получать те же три Сборки и `SHA256SUMS.txt` в
   том же Релизе, что и раньше.
8. Как агент, я хочу тикеты с однозначными критериями, чтобы перестроить
   workflow без догадок.

## Tickets

- [01: Параллельные job'ы сборки Android, Windows и Linux](issues/01-parallelnye-joby-sborki.md)
- [02: Гейт подтверждения, artifact-обмен и публикация](issues/02-geyt-podtverzhdeniya-i-publikaciya.md)
- [03: Документация и комментарии новой схемы](issues/03-dokumentaciya-i-kommentarii.md)
- [04: Проверка новой схемы сборки](issues/04-proverka-shemy-sborki.md)

Порядок: 01 → 02 → 03 → мерж PR → 04. Затем мержится PR строгого режима Linux
(`.scratch/linux-strict-mode/`), чей Релиз 1.4.0 идёт через эту схему.

## Implementation Decisions

### Граф job'ов и триггеры

- Имя workflow `.github/workflows/check.yml` не меняется (ADR-0009):
  `run_number`, триггеры `on.push.paths` (`app/**`, `core/**`), `pull_request`
  и `workflow_dispatch` остаются прежними.
- Job `check` не меняется: `ubuntu-latest`, прежние зависимости, Flutter 3.47.9,
  `pwsh ./check.ps1`; на PR и push в не-main он единственный.
- Условие запуска сборок и публикации то же, что у нынешнего `release`:
  `github.ref == 'refs/heads/main' && (github.event_name == 'push' ||
  github.event_name == 'workflow_dispatch')`.
- Граф:
  - `approve`: `needs: check`, условие выше, `runs-on: ubuntu-latest`,
    `environment: release`, права только на чтение, один шаг-заглушка после
    подтверждения;
  - `build-windows`: `needs: check`, `runs-on: windows-latest`,
    `permissions: contents: read`;
  - `build-linux`: `needs: check`, `runs-on: ubuntu-22.04`,
    `permissions: contents: read`;
  - `build-android`: `needs: [check, approve]`, `runs-on: ubuntu-latest`,
    `permissions: contents: read`;
  - `release`: `needs: [build-android, build-windows, build-linux]`, условие
    выше, `runs-on: windows-latest`, `permissions: contents: write`,
    `concurrency: group: release-main, cancel-in-progress: false`.
- `environment: release` есть только у `approve`: подтверждение одно на запуск,
  оно требуется до `build-android` (подпись APK) и транзитивно до `release`
  (публикация). У `release` отдельного окружения нет.
- `build-windows` и `build-linux` не ждут подтверждения и стартуют сразу после
  зелёного `check`. Concurrency-правило остаётся на job'е публикации: текущая
  публикация не обрывается, новый ожидающий push заменяет старый ожидающий.

### Build-job'ы и artifact-ы

- Все build-job'ы используют закреплённые по SHA действия (`checkout`,
  `flutter-action`, `upload-artifact` — те же версии, что сейчас) и читают
  версию из `app/pubspec.yaml` с прежней проверкой `x.y.z` без `+build`.
- **`build-android` (`ubuntu-latest`):**
  - ставит пакеты Android SDK (`platforms;android-37.0`, `build-tools;36.0.0`)
    через `sdkmanager` из `ANDROID_HOME`/`ANDROID_SDK_ROOT` образа
    `ubuntu-latest` (пути Linux, без `.bat`/`.exe`; при отличии раскладки
    образа шаг адаптируется по факту);
  - проверяет наличие четырёх секретов `ANDROID_KEYSTORE_BASE64`,
    `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`,
    декодирует keystore во временную папку раннера и пишет
    `app/android/key.properties` без BOM с прямыми слешами в `storeFile`;
    значения секретов не печатаются;
  - собирает `pwsh ./build.ps1 -Target android -Mode release -BuildName
    <version> -BuildNumber <run_number>`;
  - проверяет подпись APK upload-ключом (`apksigner` из build-tools 36.0.0 и
    `keytool` из JDK образа, Linux-пути) и падает до загрузки artifact-а при
    несовпадении отпечатков;
  - копирует `dist/android/work_rest_time_balancer-release.apk` в
    `work_rest_time_balancer-<version>-build.<run_number>-android.apk`,
    удаляет временные keystore/сертификат/`key.properties` и загружает
    artifact `android-build` (ровно один APK, `if-no-files-found: error`).
- **`build-windows` (`windows-latest`):**
  - без установки Android SDK собирает `pwsh ./build.ps1 -Target windows -Mode
    release -BuildName <version> -BuildNumber <run_number>`;
  - упаковывает `dist/windows/work_rest_time_balancer` в
    `work_rest_time_balancer-<version>-build.<run_number>-windows-x64.zip` с
    папкой `work_rest_time_balancer/` в корне (`Compress-Archive`);
  - загружает artifact `windows-build` (ровно один zip,
    `if-no-files-found: error`).
- **`build-linux` (`ubuntu-22.04`):** остаётся прежним по шагам (зависимости
  Linux, Flutter, версия, `build.ps1 -Target linux`, упаковка
  `work_rest_time_balancer-<version>-build.<run_number>-linux-x64.tar.gz` с
  сохранением бита исполняемости); загружает artifact `linux-build`.
- Итоговые ассеты — это готовые файлы Релиза с прежними именами; `release` их
  не переименовывает и не переупаковывает.

### Публикация

- `release` не собирает платформы и не использует секреты подписи и Flutter:
  checkout, чтение версии из `app/pubspec.yaml`, скачивание трёх artifact-ов
  (`android-build`, `windows-build`, `linux-build`) закреплённым
  `download-artifact` в известные каталоги, проверка, что в каждом ровно один
  файл с ожидаемым именем, копирование в релизную папку, расчёт
  `SHA256SUMS.txt` (три строки `<hash>  <filename>` в нижнем регистре, UTF-8
  без BOM, порядок APK → Windows-zip → Linux-`tar.gz`), публикация.
- Логика публикации сохраняется целиком: проверка существования тега
  `v<version>+build.<run_number>` и отказ двигать чужой тег; `gh release
  create --generate-notes --latest` для нового релиза и `gh release upload
  --clobber` + `gh release edit --draft=false` без `--latest` для
  существующего; `GH_TOKEN` из `github.token`.
- Права `contents: write` — только у `release`; у остальных job'ов
  `contents: read`.

### Не меняется

- `build.ps1` и `check.ps1` по поведению; `build.ps1 -Target all` на Windows
  по-прежнему собирает Android и Windows последовательно.
- Версия, `run_number`, тег, имена трёх файлов, формат `SHA256SUMS.txt`,
  автоматические заметки, отказ перезаписывать тег, идемпотентность
  повторного запуска.

## Testing Decisions

- Автоматические проверки кода — `.\check.ps1`, как раньше; скрипты не
  меняются.
- Workflow проверяется разбором YAML и сверкой синтаксиса шагов (в том числе
  PowerShell-шагов под `pwsh` на Linux), а фактически — ручным
  `workflow_dispatch` на `main` после мержа (тикет 04): три build-job'а идут
  параллельно, `approve` подтверждается один раз, `release` публикует те же
  четыре файла.
- Нативные сборки по-прежнему проверяются самими build-job'ами; ручной
  регресс Windows/Android и Linux — в тикете 04 и далее в тикете 05
  спецификации строгого режима Linux.

## Out of Scope

- Параллельная сборка внутри локального `build.ps1` или `check.ps1`.
- Разделение job'а `check` на параллельные подзадачи.
- Изменение триггеров, версии, нумерации, тега, имён файлов, формата сумм или
  механизма подписи.
- Новые self-hosted раннеры, матрицы, кеширование Gradle/CMake сверх текущего
  кеша Flutter и смена версий действий/Flutter.
- Изменение поведения приложения (строгий режим Linux — отдельная
  спецификация).

## Further Notes

- Решение записано в ADR-0014; ADR-0009 и ADR-0010 дополнены пометками со
  ссылкой на него.
- Секреты `ANDROID_KEYSTORE_*` — секреты репозитория (тикет 04
  `.scratch/github-releases/`), поэтому `build-android` читает их без
  `environment`; гейт `approve` защищает подпись и публикацию от
  неподтверждённого запуска.
- Проверка схемы через `workflow_dispatch` на `main` создаёт дополнительный
  Релиз текущей версии (сейчас 1.3.0) с новым номером сборки — это принято
  владельцем; альтернативно первым прогоном может стать Релиз 1.4.0 строгого
  режима.

## Comments

- 2026-12-17: решения приняты в grilling-сессии с владельцем. Распараллеливаем
  только CI: `build.ps1` и `check.ps1` остаются последовательными. Граф
  `check` → `approve` (`environment: release`) / `build-windows` /
  `build-linux` → `build-android` (после `approve`) → `release`; Android на
  `ubuntu-latest`, Windows на `windows-latest`, Linux на `ubuntu-22.04`,
  публикация на `windows-latest`. Каждый build-job отдаёт готовый ассет
  artifact-ом и проверяет его; подпись APK проверяется в `build-android`;
  `release` только скачивает, считает суммы и публикует. Подтверждение одно,
  до подписи Android и до публикации. Оформлены ADR-0014 и пометки в
  ADR-0009/0010; тикеты 01–04 готовы, реализация не начата. PR идёт первым,
  до PR строгого режима Linux.
- 2026-12-17: тикеты 01–03 реализованы на ветке `feature/parallel-build`
  (включая исправления по ревью: общие скрипты версии и имён ассетов, очистка
  ключа на всех путях, точные artifact-пути). `.\check.ps1` проходит
  (`core: OK`, `app: OK`). Тикет 04 (`ready-for-human`) ждёт мержа PR и ручного
  `workflow_dispatch` на `main`; спека остаётся `ready-for-agent`.
- 2026-12-17: PR #17 смержен; ручной `workflow_dispatch` на `main` (run
  `50054797247`) прошёл по новой схеме и опубликовал Релиз `v1.3.0+build.55`
  с теми же четырьмя файлами; тикет 04 закрыт, все тикеты закрыты, спека `done`.
