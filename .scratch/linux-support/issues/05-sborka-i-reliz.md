# 05: Сборка и Релиз Linux

**What to build:** `build.ps1` собирает Linux-версию в `dist/linux/`, а
workflow `check.yml` получает job `build-linux` на Ubuntu 22.04, который
собирает `tar.gz` и отдаёт его artifact-ом. Релизный job скачивает artifact,
добавляет Linux-ассет в тот же GitHub Release и в общий `SHA256SUMS.txt`.

**Why:** Без сборки и публикации Linux-версии пользователь не получит Сборку из
Релиза. Отдельный Linux-job нужен, потому что Flutter не кросс-компилирует
Linux с Windows. `tar.gz` собирается на Linux, где сохраняются биты
исполняемости.

**Blocked by:** 01.

**Status:** done

## `build.ps1`

- [x] `-Target` принимает `linux`; справка и примеры в шапке скрипта
      обновлены.
- [x] Пути в скрипте перенесены на переносимые (`Join-Path` по частям, без
      обратных слэшей в строковых литералах путей), чтобы скрипт работал под
      `pwsh` на Linux; пути Android и Windows на Windows остаются теми же.
- [x] Цель `linux`: выполняется `flutter build linux --$mode` с
      `--build-name`/`--build-number`, если они заданы; bundle копируется из
      `app/build/linux/x64/<debug|release>/bundle` в
      `dist/linux/work_rest_time_balancer/` (старый `dist/linux` очищается);
      итог печатает путь.
- [x] `-Target all` на Windows по-прежнему собирает Android и Windows; на
      Linux `-Target all` собирает только Linux.
- [x] На не-Linux хосте `-Target linux` завершается понятной ошибкой до вызова
      Flutter (Linux-сборка возможна только на Linux).
- [x] `-Target android` и `-Target windows`, `-SplitPerAbi`, `-Mode`, вывод
      `dist/android` и `dist/windows` не меняются.

## Workflow: job `build-linux`

- [x] В `.github/workflows/check.yml` добавлен job `build-linux`:
      - `runs-on: ubuntu-22.04`;
      - `needs: check`;
      - условие то же, что у `release`:
        `github.ref == 'refs/heads/main' && (github.event_name == 'push' || github.event_name == 'workflow_dispatch')`;
      - права только на чтение.
- [x] Шаги `build-linux`:
      - checkout с тем же закреплённым по SHA `actions/checkout`;
      - установка зависимостей Linux-сборки: `clang`, `cmake`, `ninja-build`,
        `pkg-config`, `libgtk-3-dev`, `libx11-dev`, `libxi-dev`, `liblzma-dev`,
        `libstdc++-12-dev` (если `flutter doctor` на раннере требует другую
        версию libstdc++, состав корректируется по факту);
      - установка Flutter 3.47.9 тем же закреплённым `subosito/flutter-action`
        с `cache`/`pub-cache`;
      - чтение версии из `app/pubspec.yaml` с той же проверкой `x.y.z` и
        записью в `GITHUB_OUTPUT`;
      - `pwsh ./build.ps1 -Target linux -BuildName <version> -BuildNumber
        ${{ github.run_number }}`;
      - упаковка `dist/linux/work_rest_time_balancer` в
        `work_rest_time_balancer-<version>-build.<run_number>-linux-x64.tar.gz`
        (папка `work_rest_time_balancer/` в корне архива, бит исполняемости
        сохранён);
      - загрузка `tar.gz` artifact-ом закреплённой по SHA версией
        `actions/upload-artifact`.
- [x] `artifact` содержит только готовый `tar.gz` (не весь `dist`).

## Workflow: job `release`

- [x] `release` получает `needs: [check, build-linux]`; условие, `runs-on:
      windows-latest`, `environment: release`, `concurrency` и права остаются
      прежними.
- [x] В `release` добавлен шаг скачивания Linux-artifact-а (закреплённый по SHA
      `actions/download-artifact`) в известный каталог; файл `tar.gz` без
      распаковки переносится в релизную папку под своим именем.
- [x] `SHA256SUMS.txt` содержит три строки: APK, Windows-zip, Linux-`tar.gz`
      (формат `<hash>  <filename>` остаётся прежним).
- [x] `package` и `publish` передают и публикуют третий ассет Linux; создание и
      обновление Релиза, тег `v<version>+build.<run_number>`, проверка подписи
      APK и `--clobber` работают как раньше.
- [x] Ручное подтверждение Релиза одно: `environment: release` есть только у
      job `release`.

## Проверка

- [x] YAML workflow и PowerShell-синтаксис корректны; существующие
      Windows/Android-ветки `build.ps1` не затронуты.
- [ ] После мержа (или ручного `workflow_dispatch` на `main`) job `build-linux`
      зелёный, в Релизе четыре файла с ожидаемыми именами, хеш `tar.gz`
      совпадает с `SHA256SUMS.txt`.
- [ ] Локально на Linux (или в Linux-контейнере) `pwsh ./build.ps1 -Target
      linux` собирает `dist/linux/work_rest_time_balancer/`.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- `tar.gz` собирается именно на Linux-раннере: на Windows при скачивании
  artifact-а и упаковке легко потерять биты исполняемости. Windows-job только
  скачивает готовый архив и кладёт его в Релиз.
- `tar.gz` лежит рядом с Windows-zip по духу одинаково: внутри папка
  `work_rest_time_balancer/` целиком.
- Нумерация и тег не меняются (ADR-0009): `run_number` общий для workflow,
  поэтому Linux, APK и Windows-zip одного Релиза получают один номер сборки.
- 2026-12-16: реализованы сборка и Релиз Linux. В `build.ps1` добавлена цель
  `linux`: определяется Linux-хост (`$IsLinux` в pwsh 7 с фолбэком по
  платформе для Windows PowerShell 5.1), на не-Linux хосте `-Target linux`
  завершается понятной ошибкой до вызова Flutter; пути собраны через
  `Join-PathParts` (`Join-Path` по частям, без обратных слэшей в литералах
  путей); для Linux выполняется `flutter build linux --<mode>` с
  `--build-name`/`--build-number`, старый `dist/linux` очищается, bundle
  копируется в `dist/linux/work_rest_time_balancer/`, главному файлу
  выставляется `chmod +x`, итог печатает путь; на Linux `-Target all` собирает
  только Linux, на Windows `-Target all` по-прежнему собирает Android и
  Windows. В `.github/workflows/check.yml` добавлен job `build-linux` на
  `ubuntu-22.04` с `needs: check`, тем же условием, что у `release`, правами
  `contents: read`: зависимости `clang cmake ninja-build pkg-config
  libgtk-3-dev libx11-dev libxi-dev liblzma-dev libstdc++-12-dev`, Flutter
  3.47.9, чтение версии из `app/pubspec.yaml` с проверкой `x.y.z`, сборка,
  упаковка `tar -C dist/linux -czf ... work_rest_time_balancer` в
  `work_rest_time_balancer-<version>-build.<run_number>-linux-x64.tar.gz` с
  проверкой бита исполняемости и загрузка только этого архива artifact-ом
  `linux-build` (`actions/upload-artifact` `v7.0.2`, SHA
  `cf430e030ddbb5b0abf93d22962f4752f3646cd9`). `release` теперь
  `needs: [check, build-linux]`, скачивает artifact через
  `actions/download-artifact` `v8.0.2` (SHA
  `9000827ccba6bdab643e8b6fd33ac0654aef8333`) в `RUNNER_TEMP/linux-artifact`,
  переносит `tar.gz` без распаковки в релизную папку под своим именем,
  добавляет третью строку в `SHA256SUMS.txt` и третий ассет в `package` и
  `publish`; тег, `--clobber`, проверка подписи APK и `environment: release`
  только у `release` сохранены. Проверка: PyYAML разбирает workflow,
  PowerShell-парсер — `build.ps1`, `check.ps1` и встроенные pwsh-блоки
  workflow; `build.ps1` прогнан с фейковым Flutter на Windows для `-Target all`,
  `windows -Mode debug`, `android -SplitPerAbi` (аргументы и `dist` прежние) и
  с имитацией Linux-хоста для `-Target linux`/`-Target all` (аргументы,
  копирование, очистка `dist/linux`, `chmod`); шаг упаковки проверен в Git
  Bash (папка `work_rest_time_balancer/` в корне архива, бит исполняемости на
  месте), шаг `package` — с фейковым artifact-ом (три строки `SHA256SUMS.txt`,
  имена ассетов); `.\check.ps1` — `core: OK`, `app: OK` (первый запуск в новом
  worktree упал на symlink-поддержке, повторный прошёл). Не отмечены пункты,
  требующие Linux/CI: локальная сборка `pwsh ./build.ps1 -Target linux` и
  зелёный `build-linux` с проверкой четырёх файлов Релиза после мержа или
  ручного `workflow_dispatch` на `main`.
