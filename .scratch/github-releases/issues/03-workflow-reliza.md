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

**Status:** ready-for-agent

## Триггер и job'ы

- [ ] `on.push.paths`: `app/**`, `core/**`; `pull_request` остаётся без фильтра;
      добавлен `workflow_dispatch`.
- [ ] Job `check` не меняется: `ubuntu-latest`, установка нативных зависимостей
      Linux, `subosito/flutter-action` с Flutter 3.47.9 и `pwsh ./check.ps1`.
- [ ] Job `release`:
      `needs: check`, условие «push в `main` или `workflow_dispatch` на `main`»,
      `runs-on: windows-latest`,
      `permissions: contents: write`,
      `concurrency: group: release-main, cancel-in-progress: false`.
- [ ] PR и push в не-main ветки выполняют только `check`.
- [ ] Красный `check` не пускает `release` к сборке.

## Сборка

- [ ] Flutter 3.47.9 с кешем pub; Android SDK содержит `platforms;android-37` и
      build-tools из README (шаг `sdkmanager` или автоматическая догрузка
      Gradle; в логе видно, что использована платформа 37).
- [ ] Версия читается из `app/pubspec.yaml` (`1.0.0` без `+N`); если строка не
      найдена, job падает с понятным сообщением.
- [ ] `.\build.ps1 -BuildName <version> -BuildNumber ${{ github.run_number }}`
      собирает обе платформы; `versionCode` APK равен `run_number`.
- [ ] Windows-папка упаковывается в zip с верхней папкой
      `work_rest_time_balancer/`; APK берётся из `dist/android`.
- [ ] Имена файлов:
      `work_rest_time_balancer-<version>-build.<run_number>-android.apk`,
      `work_rest_time_balancer-<version>-build.<run_number>-windows-x64.zip`,
      `SHA256SUMS.txt`.
- [ ] `SHA256SUMS.txt` содержит нижний регистр SHA-256 и имена обоих файлов в
      формате `<hash>  <filename>`.

## Подпись и секреты

- [ ] Keystore декодируется из `ANDROID_KEYSTORE_BASE64` во временную папку
      раннера; `key.properties` пишется без BOM, `storeFile` — с прямыми
      слешами.
- [ ] Если хотя бы один из секретов `ANDROID_KEYSTORE_BASE64`,
      `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`,
      `ANDROID_KEY_PASSWORD` пуст, job падает до сборки с понятным сообщением.
- [ ] Значения секретов не печатаются в лог; keystore не попадает в файлы Релиза.
- [ ] Собранный APK подписан upload-ключом, а не debug-ключом (проверить
      `keytool -printcert -jarfile` или `apksigner verify --print-certs`).

## Публикация

- [ ] Тег `v<version>+build.<run_number>` создаётся только после успешной
      сборки и указывает на `github.sha` запустившего workflow коммита.
- [ ] Релиз публикуется сразу (не draft, не prerelease), заголовок совпадает с
      тегом, заметки — `--generate-notes`.
- [ ] В релиз прикладываются три файла; релиз помечается как latest.
- [ ] Повторный запуск того же workflow не создаёт дубликат: при существующем
      релизе файлы перезаливаются с `--clobber`, заголовок обновляется.
- [ ] Если тег уже существует и указывает на другой коммит, job падает с
      понятной ошибкой и не перезаписывает тег.
- [ ] `gh` получает токен из `github.token`; отдельный PAT не нужен.

## Проверка

- [ ] YAML валиден; workflow виден в GitHub Actions после пуша ветки.
- [ ] `workflow_dispatch` на `main` проходит и создаёт релиз (после тикета 04).
- [ ] Push с изменениями только в `docs/**`, `.scratch/**` или `README.md` не
      запускает workflow и не создаёт релиз.
- [ ] PR запускает только `check`.
- [ ] Скачанные APK и zip совпадают с `SHA256SUMS.txt`.
- [ ] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- `run_number` привязан к workflow: переименование `check.yml` сбросит нумерацию
  и откатит Android `versionCode`. Это записано в ADR-0009.
- Промежуточный push, пришедший во время сборки, может не получить релиз:
  concurrency оставляет только самый свежий ожидающий запуск. Это осознанно.
- Первый релиз не имеет прошлого тега, поэтому авто-ноты включат всю историю.
