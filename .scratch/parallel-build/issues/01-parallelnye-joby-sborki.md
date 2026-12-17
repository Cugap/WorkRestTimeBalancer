# 01: Параллельные job'ы сборки Android, Windows и Linux

**What to build:** В `.github/workflows/check.yml` после `check` появляются
три независимых job'а сборки: `build-android` на `ubuntu-latest` (сборка,
подпись и проверка APK), `build-windows` на `windows-latest` (сборка и
упаковка zip) и `build-linux` на `ubuntu-22.04` (прежняя Linux-сборка). Каждый
job сам собирает, проверяет и упаковывает готовый ассет Релиза с итоговым
именем и загружает его artifact-ом.

**Why:** Сейчас `build-linux` блокирует `release`, а Android и Windows
собираются последовательно внутри `release`. Отдельные job'ы запускаются
одновременно и сокращают время до Релиза. Готовые ассеты с итоговыми именами
упрощают финальную публикацию.

**Blocked by:** нет.

**Status:** ready-for-agent

## Общие правила build-job'ов

- [ ] Условие запуска всех build-job'ов то же, что у прежнего `release`:
      `github.ref == 'refs/heads/main' && (github.event_name == 'push' ||
      github.event_name == 'workflow_dispatch')`; на PR и не-main выполняется
      только `check`.
- [ ] Job `check` не меняется; имя workflow, триггеры и `permissions` верхнего
      уровня не меняются.
- [ ] Действия закреплены теми же SHA, что сейчас (`actions/checkout`,
      `subosito/flutter-action` 3.47.9 с кешем pub, `actions/upload-artifact`);
      у build-job'ов `permissions: contents: read`.
- [ ] Каждый build-job читает версию из `app/pubspec.yaml` с прежней проверкой
      `^\d+\.\d+\.\d+$` без `+build` и пишет её в `GITHUB_OUTPUT`.
- [ ] `build.ps1`, `check.ps1`, `app/**` и `core/**` не меняются.

## `build-android` (`ubuntu-latest`)

- [ ] `runs-on: ubuntu-latest`; пока `needs: check` (гейт `approve` добавит
      тикет 02).
- [ ] Устанавливает пакеты Android SDK `platforms;android-37.0` и
      `build-tools;36.0.0` через `sdkmanager` из `ANDROID_HOME` /
      `ANDROID_SDK_ROOT` образа (Linux-пути; если раскладка образа отличается,
      шаг адаптируется по факту).
- [ ] Проверяет наличие четырёх секретов `ANDROID_KEYSTORE_BASE64`,
      `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`
      и падает с понятным сообщением до сборки, если чего-то нет; декодирует
      keystore во временную папку раннера и пишет `app/android/key.properties`
      без BOM с прямыми слешами в `storeFile`; значения секретов не печатает.
- [ ] Собирает `pwsh ./build.ps1 -Target android -Mode release -BuildName
      <version> -BuildNumber <run_number>`.
- [ ] Проверяет подпись APK upload-ключом (`apksigner` из build-tools 36.0.0 и
      `keytool` из JDK образа, Linux-пути без `.bat`/`.exe`) и падает при
      несовпадении отпечатков до загрузки artifact-а.
- [ ] Копирует APK в
      `work_rest_time_balancer-<version>-build.<run_number>-android.apk`,
      удаляет временные keystore, сертификат и `key.properties`.
- [ ] Загружает artifact `android-build` (ровно один APK,
      `if-no-files-found: error`).

## `build-windows` (`windows-latest`)

- [ ] `runs-on: windows-latest`; `needs: check`.
- [ ] Устанавливает Flutter 3.47.9, читает версию и собирает
      `pwsh ./build.ps1 -Target windows -Mode release -BuildName <version>
      -BuildNumber <run_number>` (Android SDK не требуется).
- [ ] Упаковывает `dist/windows/work_rest_time_balancer` в
      `work_rest_time_balancer-<version>-build.<run_number>-windows-x64.zip` с
      папкой `work_rest_time_balancer/` в корне (`Compress-Archive`).
- [ ] Загружает artifact `windows-build` (ровно один zip,
      `if-no-files-found: error`).

## `build-linux` (`ubuntu-22.04`)

- [ ] `runs-on: ubuntu-22.04`; `needs: check`; шаги прежние: зависимости
      Linux-сборки, Flutter 3.47.9, версия, `pwsh ./build.ps1 -Target linux
      -BuildName <version> -BuildNumber <run_number>`, упаковка
      `work_rest_time_balancer-<version>-build.<run_number>-linux-x64.tar.gz` с
      битом исполняемости.
- [ ] Загружает artifact `linux-build` (ровно один `tar.gz`,
      `if-no-files-found: error`).

## Проверка

- [ ] YAML валиден; шаги PowerShell корректны под `pwsh` на Linux и Windows.
- [ ] На PR и push в не-main новые build-job'ы не запускаются; при красном
      `check` build-job'ы пропускаются.
- [ ] Job `release` до тикета 02 не ломается (его перестройка — тикет 02).
- [ ] Фактический параллельный запуск и artifact-ы проверяются тикетом 04 после
      мержа.

## Comments

- Секреты `ANDROID_KEYSTORE_*` — секреты репозитория, доступны job'у
  `build-android` без `environment`.
- Старый шаг проверки подписи из `release` переносится сюда и адаптируется под
  Linux-пути; финальному `release` он и секреты больше не нужны.
- Пока оба тикета 01 и 02 не реализованы, промежуточное состояние workflow не
  для мержа: перестройка `release` идёт тикетом 02.
