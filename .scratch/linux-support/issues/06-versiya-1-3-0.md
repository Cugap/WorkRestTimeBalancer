# 06: Версия 1.3.0

**What to build:** Версия для людей в `app/pubspec.yaml` поднимается до
`1.3.0`, чтобы Релиз с поддержкой Linux вышел с тегом
`v1.3.0+build.<run_number>`.

**Why:** Версия меняется вручную в PR (ADR-0009); прошлые фичи выходили как
1.1.0 и 1.2.0, поддержка новой платформы — следующая версия 1.3.0. Без подъёма
версии Релиз останется `v1.2.0+build.<n>` и будет неотличим по версии от
предыдущего.

**Blocked by:** 01, 02, 03, 04, 05.

**Status:** done

- [x] `app/pubspec.yaml`: `version: 1.3.0+1`.
- [x] Версия `1.3.0` попадает в Сборки всех платформ (APK `versionName`,
      файловая версия Windows-.exe, `--build-name` Linux) и в имя тега Релиза.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- Номер сборки (`+build.<run_number>`) по-прежнему задаёт CI; суффикс `+1` в
  pubspec нужен только локальным сборкам.
- Если владелец захочет другую версию, меняется только это значение.
- 2026-12-16: `app/pubspec.yaml`: `version` поднят с `1.2.0+1` до `1.3.0+1`.
  Других правок версии нет: Android берёт `versionName` из `flutter.versionName`
  (`app/android/app/build.gradle.kts`), Windows получает файловую версию из
  `FLUTTER_VERSION*` (`app/windows/runner/CMakeLists.txt` и `Runner.rc`), CI
  читает версию из pubspec и передаёт её в `build.ps1` как `-BuildName` для
  Android, Windows и Linux (`--build-name`), а также использует её в именах
  файлов и теге `v1.3.0+build.<run_number>`. Проверка: `.\check.ps1` —
  `core: OK`, `app: OK` (первый запуск в новом worktree упал на symlink-поддержке
  Flutter, повторный прошёл).
