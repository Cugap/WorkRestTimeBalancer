# 02: Гейт подтверждения, artifact-обмен и публикация

**What to build:** В `.github/workflows/check.yml` появляется гейт `approve` с
`environment: release` перед `build-android`; `build-android` ждёт гейт, а
`build-windows` и `build-linux` идут без ожидания. Job `release` перестаёт
собирать платформы: он скачивает три artifact-а, проверяет имена, считает
`SHA256SUMS.txt` и публикует Релиз. Подтверждение остаётся одно на запуск.

**Why:** Подтверждение должно по-прежнему стоять до подписи APK и до
публикации, но не задерживать сборку Windows и Linux. Финальному job'у не нужны
секреты подписи и Flutter — только скачать готовые файлы и опубликовать.

**Blocked by:** 01 — три build-job'а и artifact-ы.

**Status:** done

## Гейт `approve`

- [x] Новый job `approve`: `needs: check`, условие push в `main` или
      `workflow_dispatch` на `main`, `runs-on: ubuntu-latest`,
      `environment: release`, `permissions: contents: read`, один шаг-заглушка
      (без секретов и checkout).
- [x] `build-android` получает `needs: [check, approve]`; `build-windows` и
      `build-linux` по-прежнему `needs: check`.
- [x] `environment: release` есть только у `approve`; у `release` его нет —
      подтверждение одно на запуск.
- [x] `release` получает `needs: [build-android, build-windows, build-linux]` и
      то же условие запуска; без подтверждения `approve` (или при его отказе)
      `build-android` и `release` не выполняются.

## Job `release`: только публикация

- [x] `release`: `runs-on: windows-latest`, `permissions: contents: write`,
      `concurrency: group: release-main, cancel-in-progress: false` — как
      раньше.
- [x] Из `release` удалены установка Flutter, установка Android SDK, сборка
      `build.ps1`, проверка подписи APK, упаковка Windows-zip и валидация
      секретов; секреты подписи в job не передаются.
- [x] `release` делает checkout (нужен скрипт `Invoke-NativeCommand.ps1`),
      читает версию из `app/pubspec.yaml` с прежней проверкой, скачивает
      artifact-ы `android-build`, `windows-build`, `linux-build` закреплённым
      `actions/download-artifact` в известные каталоги.
- [x] Проверяет, что в каждом каталоге ровно один файл с ожидаемым именем
      `work_rest_time_balancer-<version>-build.<run_number>-<android.apk|windows-x64.zip|linux-x64.tar.gz>`,
      и копирует их в релизную папку без переименования и переупаковки.
- [x] Пишет `SHA256SUMS.txt`: три строки `<hash>  <filename>`, хеш в нижнем
      регистре, UTF-8 без BOM, порядок APK → Windows-zip → Linux-`tar.gz`.
- [x] Публикация сохраняет прежнюю логику: проверка тега
      `v<version>+build.<run_number>` (чужой тег не двигается), `gh release
      create --generate-notes --latest` для нового Релиза, `gh release upload
      --clobber` + `gh release edit --draft=false` без `--latest` для
      существующего, `GH_TOKEN` из `github.token`.
- [x] Права `contents: write` есть только у `release`; все остальные job'ы —
      `contents: read`.

## Проверка

- [x] YAML валиден; граф `needs` не содержит циклов и неверных ссылок; на PR и
      не-main выполняется только `check`.
- [x] PowerShell-шаги `release` синтаксически корректны и не зависят от
      удалённых шагов и outputs.
- [x] Повторная публикация/проверка тега и `--clobber` не изменились по
      сравнению с текущим шагом `Publish GitHub release`.
- [x] Фактический прогон с подтверждением и публикацией — тикет 04 после мержа.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- Гейт `approve` — отдельный дешёвый job: так подтверждение явно относится к
  Релизу, а не к сборке Android, и `release` не получает второе подтверждение.
- `concurrency` остаётся на публикации: выполняющийся Релиз не обрывается,
  промежуточный push может остаться без Релиза — как и раньше (ADR-0009).
- Гейт подтверждается после `check`; если ревьюер задерживает подтверждение,
  сборка Android и публикация ждут, а Windows и Linux уже собираются.
- 2026-12-17: реализовано на ветке `feature/parallel-build`: `approve` с
  `environment: release`, параллельные сборки, `release` только скачивает
  artifact-ы и публикует. `Publish GitHub release` сохранён без изменений,
  `SHA256SUMS.txt` и outputs сверены моделированием; `.\check.ps1` —
  `core: OK`, `app: OK`. Фактический прогон — тикет 04 после мержа. Тикет
  закрыт.
