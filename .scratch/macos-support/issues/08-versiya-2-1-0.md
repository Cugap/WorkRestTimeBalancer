**Status:** ready-for-agent

# 08: Версия 2.1.0

Поднять версию приложения для macOS-фичи.

## Что сделать

- `<Version>` в `Directory.Build.props`: `2.0.0` → `2.1.0` (единственный источник
  версии; macOS `CFBundleShortVersionString` берёт её же).

## Критерии приёмки

- `dotnet test` зелёный; версия видна в macOS-бандле и совпадает с тегом Релиза
  `v2.1.0+build.<n>`.
