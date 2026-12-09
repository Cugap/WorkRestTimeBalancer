# 03: Release workflow в check.yml

**What to build:** `.github/workflows/check.yml` расширяется job `release`,
который после зелёного `check` собирает на `windows-latest` универсальный APK и
Windows-zip, подписывает APK upload-ключом из GitHub Secrets и публикует GitHub
Release. Push триггерит workflow только при изменениях в `app/**` или `core/**`;
PR проверяются как раньше; добавляется `workflow_dispatch` для ручного запуска.

**Why:** Релиз должен собираться автоматически после заливки кода в `main` и не
должен выпускаться, если анализ, тесты или сборка упали. Один workflow исключает
дублирующую проверку и гонку между отдельными workflow.

**Blocked by:** 01 — параметры версии в `build.ps1`; 02 — подпись Android.
Тикет 04 нужен для сквозной проверки с реальными секретами.

**Status:** done

## Триггер и job'ы

- [x] `on.push.paths`: `app/**`, `core/**`; `pull_request` остаётся без фильтра;
      добавлен `workflow_dispatch`.
- [x] Job `check` не меняется: `ubuntu-latest`, установка нативных зависимостей
      Linux, `subosito/flutter-action` с Flutter 3.47.9 и `pwsh ./check.ps1`.
- [x] Job `release`:
      `needs: check`, условие «push в `main` или `workflow_dispatch` на `main`»,
      `runs-on: windows-latest`,
      `permissions: contents: write`,
      `concurrency: group: release-main, cancel-in-progress: false`.
- [x] PR и push в не-main ветки выполняют только `check`.
- [x] Красный `check` не пускает `release` к сборке.

## Сборка

- [x] Flutter 3.47.9 с кешем pub; Android SDK содержит `platforms;android-37` и
      build-tools из README (шаг `sdkmanager` или автоматическая догрузка
      Gradle; в логе видно, что использована платформа 37).
- [x] Версия читается из `app/pubspec.yaml` (`1.0.0` без `+N`); если строка не
      найдена, job падает с понятным сообщением.
- [x] `.\build.ps1 -BuildName <version> -BuildNumber ${{ github.run_number }}`
      собирает обе платформы; `versionCode` APK равен `run_number`.
- [x] Windows-папка упаковывается в zip с верхней папкой
      `work_rest_time_balancer/`; APK берётся из `dist/android`.
- [x] Имена файлов:
      `work_rest_time_balancer-<version>-build.<run_number>-android.apk`,
      `work_rest_time_balancer-<version>-build.<run_number>-windows-x64.zip`,
      `SHA256SUMS.txt`.
- [x] `SHA256SUMS.txt` содержит нижний регистр SHA-256 и имена обоих файлов в
      формате `<hash>  <filename>`.

## Подпись и секреты

- [x] Keystore декодируется из `ANDROID_KEYSTORE_BASE64` во временную папку
      раннера; `key.properties` пишется без BOM, `storeFile` — с прямыми
      слешами.
- [x] Если хотя бы один из секретов `ANDROID_KEYSTORE_BASE64`,
      `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`,
      `ANDROID_KEY_PASSWORD` пуст, job падает до сборки с понятным сообщением.
- [x] Значения секретов не печатаются в лог; keystore не попадает в файлы Релиза.
- [x] Собранный APK подписан upload-ключом, а не debug-ключом (проверить
      `keytool -printcert -jarfile` или `apksigner verify --print-certs`).

## Публикация

- [x] Тег `v<version>+build.<run_number>` создаётся только после успешной
      сборки и указывает на `github.sha` запустившего workflow коммита.
- [x] Релиз публикуется сразу (не draft, не prerelease), заголовок совпадает с
      тегом, заметки — `--generate-notes`.
- [x] В релиз прикладываются три файла; релиз помечается как latest.
- [x] Повторный запуск того же workflow не создаёт дубликат: при существующем
      релизе файлы перезаливаются с `--clobber`, заголовок обновляется.
- [x] Если тег уже существует и указывает на другой коммит, job падает с
      понятной ошибкой и не перезаписывает тег.
- [x] `gh` получает токен из `github.token`; отдельный PAT не нужен.

## Проверка

- [x] YAML валиден; workflow виден в GitHub Actions после пуша ветки.
- [x] `workflow_dispatch` на `main` проходит и создаёт релиз (после тикета 04).
- [x] Push с изменениями только в `docs/**`, `.scratch/**` или `README.md` не
      запускает workflow и не создаёт релиз.
- [x] PR запускает только `check`.
- [x] Скачанные APK и zip совпадают с `SHA256SUMS.txt`.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- `run_number` привязан к workflow: переименование `check.yml` сбросит нумерацию
  и откатит Android `versionCode`. Это записано в ADR-0009.
- Промежуточный push, пришедший во время сборки, может не получить релиз:
  concurrency оставляет только самый свежий ожидающий запуск. Это осознанно.
- Первый релиз не имеет прошлого тега, поэтому авто-ноты включат всю историю.
- Реализовано и проверено локально: YAML разобран PyYAML; шаги версии, секретов,
  подписи, упаковки и публикации прогнаны на временном keystore и локальном
  bare-origin с заглушкой `gh` (create/upload/edit, защита тега, повторный
  запуск, черновик). Реальный APK собран с `versionCode = run_number`, подпись
  проверена `apksigner`, `SHA256SUMS.txt` сверен независимо.
- Остались проверки, требующие GitHub и секретов из тикета 04: появление
  workflow в Actions, `workflow_dispatch` на `main`, отсутствие запуска на
  docs-only push, PR-поведение, реальная публикация и совпадение скачанных
  файлов с суммами. Поэтому статус — `ready-for-human`, а не `done`.
- Реальный push в `main` (merge PR #4, коммит `e699c94`) прошёл `check` →
  `release`: опубликован `v1.0.0+build.12`, три файла, latest, тег на
  `e699c94`. Скачанные APK и zip совпали с `SHA256SUMS.txt`; APK
  `versionName=1.0.0`, `versionCode=12`, подпись upload-ключом.
- PR #4 и push в `verify/red-check` выполнили только `check`, `release`
  пропущен. Push docs-only в `verify/docs-only-no-run` не создал ни одного
  запуска.
- Остался только пункт про `workflow_dispatch`: ручной запуск не выполнялся,
  чтобы не публиковать второй Релиз без отдельного решения.
- Ручной `workflow_dispatch` на `main` (run 48359362316) прошёл `check` →
  `release` и опубликовал `v1.0.0+build.15`: три файла, суммы совпали, APK
  `versionCode=15`, сертификат тот же, что у build.12. Все пункты тикета
  закрыты.
