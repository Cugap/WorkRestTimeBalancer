**Status:** done

# 03: macOS-напоминания и честный статус

Реализация напоминаний для macOS по образцу Linux: таймеры в процессе + показ
через `osascript`.

## Что сделать

- `MacRestNotificationPlatform : IRestNotificationPlatform` (в `App/Notifications`):
  таймеры через `IAppTimerFactory`, как `LinuxRestNotificationPlatform`;
  `schedule`/`cancel`/`cancelAll`/`keepId`/прошедшее-время — те же правила.
- Показ: `Process` → `osascript -e 'display notification "<body>" with title
  "<title>"'`; ошибки логируются, не роняют приложение.
- `RestNotificationPlatformSelector`: ветка `PlatformKind.MacOS` →
  `MacRestNotificationPlatform`.
- `ReminderStatus.OnlyWhileRunning = true` для macOS; экран разрешений и
  диагностика показывают честную строку «напоминания работают, пока приложение
  запущено», без Android-блоков.
- `scheduleTestNotification` из диагностики идёт тем же путём.

## Критерии приёмки

- На macOS напоминание приходит в срок, пока приложение запущено; после выхода —
  нет; при перезапуске раскладка строится заново.
- Клик по уведомлению окно не поднимает (зафиксировано как ограничение).
- Настройки и диагностика macOS не показывают Android-разрешения.
- Тесты на фейке `MacOS`: планирование/снятие таймеров, `OnlyWhileRunning`,
  выбор платформы в селекторе — по образцу `LinuxRestNotificationPlatformTest`.

## Comments

- 2026-12-30: выполнено, смержено в `feature/macos-support` (0172318).
