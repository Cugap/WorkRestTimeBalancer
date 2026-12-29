**Status:** ready-for-agent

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
