**Status:** done

# 01: PlatformKind.MacOS, детект и композиция

Добавить macOS как различаемую платформу в seams и композицию desktop-головы,
не изменив поведение Windows/Linux/Android.

## Что сделать

- `PlatformKind` (`src/WorkRestTimeBalancer.App/Desktop/PlatformKind.cs`): член `MacOS`.
- `Program.DetectPlatform()`: возвращать `MacOS` при `OperatingSystem.IsMacOS()`
  (проверку поставить до `IsLinux()`).
- `DesktopShell`: `IsSupported` включает `MacOS`; `SupportsStrictMode` — `false`
  для macOS; `TrayNeedsStatusNotifierHost` — `false`; `TrayIconPath` для macOS —
  `assets/tray_icon.png`; `StartAsync` для macOS идёт по Windows-ветке (трей
  поднимается сразу, без D-Bus-пробы).
- `DesktopWindowActivator`: разрешить `MacOS` в показе окна.
- `Program.CreateServicesAsync`: macOS-ветки в switch'ах уведомлений (см. тикет 03),
  автозапуска (см. тикет 04) и пробы трея (`UnavailableTrayHostProbe`).
- `BuildAvaloniaApp()`: `UseWaylandWithFallback()` только при `OperatingSystem.IsLinux()`.

## Критерии приёмки

- На macOS `PlatformContext.Kind == MacOS`; `IsSupported == true`;
  `SupportsStrictMode == false`; `TrayNeedsStatusNotifierHost == false`.
- Поведение Windows/Linux/Android не изменилось (существующие тесты зелёные).
- `dotnet test` из корня проходит на Linux.
- Добавлены тесты на `PlatformKind.MacOS` для `DesktopShell` (признаки
  поддержки, путь иконки) по образцу `DesktopShellLinuxTest`.

## Comments

- 2026-12-30: выполнено, смержено в `feature/macos-support` (b545c38).
