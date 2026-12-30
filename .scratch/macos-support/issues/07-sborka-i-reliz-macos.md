**Status:** done

# 07: Сборка и Релиз macOS

Добавить macOS в CI-конвейер `Check` на Linux-раннере и в публикацию Релиза.

## Что сделать

- `.github/workflows/check.yml`: job `build-macos` на `ubuntu-latest`,
  `needs: check`, условие запуска как у `release`; `dotnet publish` для
  `osx-arm64` и `osx-x64`, сборка `.app` (тикеты 06), упаковка в два zip,
  загрузка артефактами.
- Job `release`: `needs` включает `build-macos`; скачивает оба macOS-архива и
  кладёт в Релиз; `SHA256SUMS.txt` — 5 строк (APK, Windows-zip, Linux-tar.gz,
  macOS-arm64.zip, macOS-x64.zip), порядок фиксирован, нижний регистр, два пробела.
- Имена ассетов: `work_rest_time_balancer-<version>-build.<run_number>-macos-arm64.zip`
  и `…-macos-x64.zip`.

## Критерии приёмки

- Push в `main` (или `workflow_dispatch`) собирает macOS-архивы на Linux-раннере
  и публикует их в том же Релизе, что остальные; `SHA256SUMS.txt` — 5 строк.
- macOS-Сборка не требует macOS-раннера и секретов подписи.
- Существующие job'ы (android/windows/linux/release) не сломаны.

## Comments

- 2026-12-30: выполнено, смержено в `feature/macos-support` (9ecb267).
