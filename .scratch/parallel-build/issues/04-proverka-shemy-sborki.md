# 04: Проверка новой схемы сборки

**What to build:** После мержа PR с новой схемой убедиться на GitHub Actions,
что `check` → `approve` → параллельные `build-android`, `build-windows`,
`build-linux` → `release` работают как задумано, подтверждение одно, а
опубликованный Релиз содержит те же четыре файла с совпадающими суммами. Затем
можно мержить PR строгого режима Linux.

**Why:** Изменения workflow не запускают авторелиз (`on.push.paths` — только
`app/**`, `core/**`), а YAML-разбор не проверяет фактический параллельный
запуск, подтверждение окружения, artifact-обмен и публикацию. Их проверяет
ручной `workflow_dispatch` на `main`.

**Blocked by:** 01, 02, 03, мерж PR.

**Status:** done

- [x] После мержа PR автоматический workflow не запускается (изменения только в
      `.github/**`, `.scratch/**`, README) — проверено в Actions.
- [x] Ручной `workflow_dispatch` на `main`: `check` зелёный; после него
      одновременно стартуют `build-windows` и `build-linux`, а `approve` ждёт
      подтверждения окружения `release`; `build-android` не стартует до
      подтверждения.
- [x] Подтверждение запрашивается один раз на запуск; после него
      `build-android` собирает и проверяет подписанный APK, затем стартует
      `release`.
- [x] `build-android` отработал на `ubuntu-latest` (Android SDK, keystore,
      `build.ps1 -Target android`, проверка подписи); `build-windows` — на
      `windows-latest`; `build-linux` — на `ubuntu-22.04`; `release` — на
      `windows-latest` и не запускает сборку, Flutter и шаги секретов.
- [x] Artifact-ы `android-build`, `windows-build`, `linux-build` содержат по
      одному файлу с ожидаемыми именами; `release` скачал их и опубликовал
      Релиз `v<version>+build.<run_number>` с APK, Windows-zip, Linux-`tar.gz`
      и `SHA256SUMS.txt`; `sha256sum -c SHA256SUMS.txt` сходится; APK подписан
      upload-ключом (отпечаток тот же, что у прошлых Релизов); Windows-zip и
      Linux-архив распаковываются, приложения запускаются.
- [x] Red-check и PR-поведение не изменились: PR и push в не-main выполняют
      только `check`; красный `check` не запускает сборки и публикацию.
- [x] Поведение при существующем теге/релизе и повторном запуске не
      сломано (по логу `Publish GitHub release` или повторным запуском, если
      нужно).
- [x] `.\check.ps1` проходит на `main` после мержа: `core: OK`, `app: OK`.

## Comments

- Ручной `workflow_dispatch` опубликует дополнительный Релиз текущей версии
  (1.3.0) с новым номером сборки — владелец принял это для проверки схемы.
  Альтернатива — не гонять отдельный `workflow_dispatch` и проверить схему
  первым Релизом 1.4.0 строгого режима Linux.
- После успешной проверки (или вместе с ней) мержится PR строгого режима
  Linux; его Релиз 1.4.0 идёт уже через новую параллельную схему.
- 2026-12-17: владелец прогнал ручной `workflow_dispatch` на `main` (run
  `50054797247`, workflow `Check`): после зелёного `check` `build-windows` и
  `build-linux` стартовали параллельно, `approve` ждал подтверждения один раз,
  затем `build-android` собрал и проверил APK, а `release` опубликовал
  `v1.3.0+build.55` с APK, Windows-zip, Linux-`tar.gz` и `SHA256SUMS.txt`.
  `.\check.ps1` на `main` после мержа — `core: OK`, `app: OK`. Тикет закрыт.
