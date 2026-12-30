**Status:** done

# 06: .app-бандл, иконка и поставка

Собирать из self-contained-публикации `.app`-бандл и упаковывать в zip.

## Что сделать

- Скрипт/шаги сборки: из результата `dotnet publish -r osx-arm64` (и `osx-x64`)
  собрать `WorkRestTimeBalancer.app/Contents/{MacOS,Resources}`: бинарник и
  рантайм в `Contents/MacOS` (бит исполняемости), `Info.plist`, `AppIcon.icns`.
- `Info.plist`: `CFBundleIdentifier = com.cugap.work-rest-time-balancer`,
  `CFBundleName = WorkRestTimeBalancer`, `CFBundleExecutable =
  work_rest_time_balancer`, `CFBundleIconFile = AppIcon`, `LSUIElement = false`,
  `CFBundleShortVersionString`/`CFBundleVersion` из версии и номера сборки.
- `AppIcon.icns` из мастера `app_icon.png` (Android), лежит в `Assets/`.
- Упаковка: `…-macos-arm64.zip` и `…-macos-x64.zip`, в корне `WorkRestTimeBalancer.app`.

## Критерии приёмки

- `.app` запускается на macOS (Apple Silicon) из распакованного zip; иконка в Dock.
- `Info.plist` содержит перечисленные ключи; бандл unsigned.
- Архивы содержат `WorkRestTimeBalancer.app` целиком.
- Данные пишутся в `~/Library/Application Support/WorkRestTimeBalancer`.

## Comments

- 2026-12-30: выполнено, смержено в `feature/macos-support` (ed9efe0).
- Мастером `AppIcon.icns` взят `Assets/tray_icon.png` (256×256) вместо `app_icon.png` (48×48 — слишком мал для Dock); осознанное отклонение от формулировки спеки, задокументировано в `build/macos/make_icns.py`.
