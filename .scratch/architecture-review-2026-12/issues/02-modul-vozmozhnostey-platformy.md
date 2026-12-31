**Status:** done

# 02: Модуль возможностей платформы

Правило «строгий режим требует работающий трей на Linux и отсутствует на
macOS; сворачивание в трей требует трей; на macOS закрытие окна всегда прячет»
не имеет дома: формула `StrictModeAvailable = SupportsStrictMode &&
(!TrayNeedsStatusNotifierHost || TrayAvailable)` байт-в-байт живёт в
`DesktopShell` и в `FakeDesktopPreferences`; путь импорта заново реализует
отключение недоступных настроек со своим wording; `SettingsViewModel`
перепроверяет interlock в четырёх местах и переключает Mac/Linux тексты в пяти.
Обзор: это даёт правилам дом, а не пересматривает ADR-0013/ADR-0016.

## Что сделать

- Новый чистый модуль `PlatformCapabilities` в `App/Desktop` (без Avalonia):
  вход — вид платформы и факты о трее (доступность, результат probe); выходы:
  - выводимая доступность (формула `StrictModeAvailable` и спутники);
  - одна функция согласования «желаемые настройки + возможности →
    скорректированные настройки + список предупреждений» — её используют и
    путь старта (`DesktopShell.DisableUnavailableSettingsAsync`), и путь
    импорта (`SettingsViewModel.ConfirmImportAsync`); wording старта и импорта
    становится общим;
  - платформенный wording (русские строки: «На macOS строгий режим пока
    недоступен», требование StatusNotifierHost, оговорка Wayland, недоступный
    трей) — внутри модуля.
- `DesktopShell` делегирует вывод возможностей модулю (сам формулу не
  вычисляет); `IDesktopPreferences` остаётся портом.
- `SettingsViewModel`: четыре места перепроверок (subtitles, import,
  `SetNotificationsEnabledAsync`/`SetStrictModeAsync`,
  `EnsureTrayForStrictModeAsync`) и текстовые switch'и становятся вызовами
  модуля; VM сохраняет парсинг, импорт/экспорт и вызовы движка.
- `FakeDesktopPreferences` перестаёт копировать формулу: фейк даёт сырые факты
  (вид платформы, доступность трея), а выводимые свойства берёт из настоящего
  модуля.

## Критерии приёмки

- Правило interlock и формула доступности записаны в коде ровно один раз.
- Пути старта и импорта используют одно согласование; wording импорта
  совпадает со стартовым.
- `SettingsViewModel` не содержит формулы и платформенных текстовых switch'ей.
- Тесты: assertions на wording и interlock — чистые юнит-тесты модуля;
  headless `SettingsScreenTest` остаётся сквозным smoke нескольких сценариев;
  `DesktopShellLinuxTest`/`DesktopShellMacTest` проходят без изменения
  поведения.
- `dotnet test` зелёный.

## Comments
- 2026-12-31: реализовано в коммите 2dd6626 ветки refactor/architecture-review-2026-12 (PR #28), `dotnet test` зелёный.
