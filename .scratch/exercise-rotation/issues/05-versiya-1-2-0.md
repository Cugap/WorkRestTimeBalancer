# 05: Версия 1.2.0

**What to build:** Поднять `version` в `app/pubspec.yaml` с `1.1.0+1` до
`1.2.0+1`.

**Why:** Ротация упражнений, расширение набора и абсолютное время — минорное
продуктовое изменение. После мержа единственного PR автоматический Релиз
должен выйти как `v1.2.0+build.<run_number>`.

**Blocked by:** 01, 02, 03, 04.

**Status:** done

- [x] `app/pubspec.yaml` содержит `version: 1.2.0+1`.
- [x] Других правок версии нет: CI берёт `1.2.0` из pubspec и передаёт
      `-BuildNumber ${{ github.run_number }}`; суффикс `+1` остаётся для
      локальных сборок.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- Тег и имена файлов Релиза строятся из версии pubspec (ADR-0009).
- Один PR на всю фичу даёт один Релиз `v1.2.0+build.<run_number>`.
- 2026-12-10: реализовано в PR #13 (ветка `feature/exercise-rotation`);
  `.\check.ps1` — `core: OK`, `app: OK`.
