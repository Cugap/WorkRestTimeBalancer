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

**Status:** ready-for-agent

## `build.ps1`

- [ ] `-Target` принимает `linux`; справка и примеры в шапке скрипта
      обновлены.
- [ ] Пути в скрипте перенесены на переносимые (`Join-Path` по частям, без
      обратных слэшей в строковых литералах путей), чтобы скрипт работал под
      `pwsh` на Linux; пути Android и Windows на Windows остаются теми же.
- [ ] Цель `linux`: выполняется `flutter build linux --$mode` с
      `--build-name`/`--build-number`, если они заданы; bundle копируется из
      `app/build/linux/x64/<debug|release>/bundle` в
      `dist/linux/work_rest_time_balancer/` (старый `dist/linux` очищается);
      итог печатает путь.
- [ ] `-Target all` на Windows по-прежнему собирает Android и Windows; на
      Linux `-Target all` собирает только Linux.
- [ ] На не-Linux хосте `-Target linux` завершается понятной ошибкой до вызова
      Flutter (Linux-сборка возможна только на Linux).
- [ ] `-Target android` и `-Target windows`, `-SplitPerAbi`, `-Mode`, вывод
      `dist/android` и `dist/windows` не меняются.

## Workflow: job `build-linux`

- [ ] В `.github/workflows/check.yml` добавлен job `build-linux`:
      - `runs-on: ubuntu-22.04`;
      - `needs: check`;
      - условие то же, что у `release`:
        `github.ref == 'refs/heads/main' && (github.event_name == 'push' || github.event_name == 'workflow_dispatch')`;
      - права только на чтение.
- [ ] Шаги `build-linux`:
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
- [ ] `artifact` содержит только готовый `tar.gz` (не весь `dist`).

## Workflow: job `release`

- [ ] `release` получает `needs: [check, build-linux]`; условие, `runs-on:
      windows-latest`, `environment: release`, `concurrency` и права остаются
      прежними.
- [ ] В `release` добавлен шаг скачивания Linux-artifact-а (закреплённый по SHA
      `actions/download-artifact`) в известный каталог; файл `tar.gz` без
      распаковки переносится в релизную папку под своим именем.
- [ ] `SHA256SUMS.txt` содержит три строки: APK, Windows-zip, Linux-`tar.gz`
      (формат `<hash>  <filename>` остаётся прежним).
- [ ] `package` и `publish` передают и публикуют третий ассет Linux; создание и
      обновление Релиза, тег `v<version>+build.<run_number>`, проверка подписи
      APK и `--clobber` работают как раньше.
- [ ] Ручное подтверждение Релиза одно: `environment: release` есть только у
      job `release`.

## Проверка

- [ ] YAML workflow и PowerShell-синтаксис корректны; существующие
      Windows/Android-ветки `build.ps1` не затронуты.
- [ ] После мержа (или ручного `workflow_dispatch` на `main`) job `build-linux`
      зелёный, в Релизе четыре файла с ожидаемыми именами, хеш `tar.gz`
      совпадает с `SHA256SUMS.txt`.
- [ ] Локально на Linux (или в Linux-контейнере) `pwsh ./build.ps1 -Target
      linux` собирает `dist/linux/work_rest_time_balancer/`.
- [ ] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- `tar.gz` собирается именно на Linux-раннере: на Windows при скачивании
  artifact-а и упаковке легко потерять биты исполняемости. Windows-job только
  скачивает готовый архив и кладёт его в Релиз.
- `tar.gz` лежит рядом с Windows-zip по духу одинаково: внутри папка
  `work_rest_time_balancer/` целиком.
- Нумерация и тег не меняются (ADR-0009): `run_number` общий для workflow,
  поэтому Linux, APK и Windows-zip одного Релиза получают один номер сборки.
