# 08: Лицензия MIT

**What to build:** Файл `LICENSE` в корне репозитория с текстом MIT (год 2026, правообладатель — владелец репозитория) и упоминание открытой лицензии в README; проверка совместимости зависимостей.

**Why:** Проект планируется открытым (ADR-0015); сейчас файла лицензии нет, а без него код формально не открыт.

**Blocked by:** нет.

**Status:** done

- [x] `LICENSE` в корне содержит стандартный текст MIT с годом 2026 и владельцем репозитория (имя уточнить у владельца/из git-истории).
- [x] README содержит раздел/строку о лицензии MIT со ссылкой на `LICENSE`.
- [x] Проверено, что зависимости совместимы с MIT: Avalonia (MIT), .NET (MIT), CommunityToolkit.Mvvm (MIT), xUnit (Apache-2.0), Avalonia.Headless.XUnit (MIT); проприетарные инструменты не требуются.
- [x] В ADR-0015 зафиксировано, что проект открытый и все зависимости permissive (уже записано; сверить при выполнении).

## Comments

- 2026-12-29: реализовано на интеграционной ветке (merge `bf3dd5a`, коммит `a7aa4d4`): добавлены `LICENSE` (MIT, год 2026, правообладатель `Ruslan Sidorov` — имя из git-истории; при необходимости меняется одной строкой) и раздел «Лицензия» в README. Проверены лицензии зависимостей: Avalonia/.NET/CommunityToolkit.Mvvm/Tmds.DBus.Protocol/Avalonia.Headless.XUnit/Test.Sdk — MIT, xUnit/xunit.runner.visualstudio — Apache-2.0, Xamarin.AndroidX.* — MIT AND Apache-2.0, транзитивные нативные пакеты — MIT/BSD-3-Clause (permissive); проприетарные инструменты не требуются. Примечание: `AvaloniaUI.DiagnosticsSupport` (спайк, не входит в проекты `src/`) не имеет SPDX-выражения и в релиз не включается; `Microsoft.Windows.SDK.NET.Ref` — платформенный targeting pack. ADR-0015 уже фиксирует открытость и permissive-зависимости.
