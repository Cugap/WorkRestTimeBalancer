# 04: Версия 1.4.0

**What to build:** Версия для людей в `app/pubspec.yaml` поднимается до
`1.4.0`, чтобы Релиз со строгим режимом на Linux вышел с тегом
`v1.4.0+build.<run_number>`.

**Why:** Версия меняется вручную в PR (ADR-0009); прошлые фичи выходили как
1.1.0, 1.2.0 и 1.3.0, следующая версия — 1.4.0. Без подъёма версии Релиз
останется `v1.3.0+build.<n>` и будет неотличим по версии от предыдущего.

**Blocked by:** 01, 02, 03.

**Status:** done

- [x] `app/pubspec.yaml`: `version: 1.4.0+1`.
- [x] Версия `1.4.0` попадает в Сборки всех платформ (APK `versionName`,
      файловая версия Windows-.exe, `--build-name` Linux) и в имя тега Релиза.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- Номер сборки (`+build.<run_number>`) по-прежнему задаёт CI; суффикс `+1` в
  pubspec нужен только локальным сборкам.
- Релиз 1.4.0 собирается новой параллельной схемой (ADR-0014): PR
  `.scratch/parallel-build/` уже смержен до этого PR.
- 2026-12-17: реализовано на ветке `feature/linux-strict-mode`.
  `app/pubspec.yaml`: `version: 1.4.0+1`. Существующие
  `Get-PubspecVersion.ps1`, `build.ps1` и `check.yml` передают `1.4.0` в
  Android `versionName`, файловую версию Windows, Linux `--build-name` и тег
  Релиза `v1.4.0+build.<n>`; скрипты не менялись. `.\check.ps1` — `core: OK`,
  `app: OK`.
