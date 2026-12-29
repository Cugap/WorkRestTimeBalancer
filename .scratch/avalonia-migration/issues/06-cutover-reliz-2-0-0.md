# 06: Cutover и Релиз 2.0.0

**What to build:** Переключение репозитория и Релиз-пайплайна с Flutter на Avalonia после паритета: удаление Flutter-кода и скриптов, перевод workflow `Check` на .NET с сохранением имени, `run_number`, гейта `approve`, форматов и имён ассетов, сборка всех трёх артефактов на Linux-раннерах, версия 2.0.0 и ручная проверка Релиза на Windows, Linux и Android.

**Why:** Пользователи должны получить обновление с тем же `applicationId` и монотонным `versionCode`, а Релиз-процесс — сохранить контракты ADR-0009/0010/0014, но собираться с Linux.

**Blocked by:** 01, 02, 03, 04, 05 — паритет и новая сборка; 07 — документация и чек-листы.

**Status:** done

- [x] Flutter-код (`app/`, `core/`, `check.ps1`, `build.ps1`) удалён после подтверждения паритета (тикеты 02–05 закрыты).
- [x] `.github/workflows/check.yml` переведён на .NET: имя `Check` не изменено; триггеры — PR и push с `src/**`, `tests/**` и инфраструктурой решения (push любого филиала запускает проверку; Релиз — только на `main`); job `check` — `dotnet test`; `check-windows` (`windows-latest`) — smoke `dotnet test`; гейт `approve` (`environment: release`) сохранён перед подписью Android и публикацией.
- [x] `build-android` (`ubuntu-latest`), `build-windows` (`ubuntu-latest`, кросс-публикация `win-x64` с Linux), `build-linux` (`ubuntu-22.04` ради glibc 2.35) собирают те же артефакты: подписанный upload-ключом APK, `windows-x64.zip`, `linux-x64.tar.gz`; `release` на Ubuntu считает `SHA256SUMS.txt` и публикует Релиз; имена ассетов и тег `v<version>+build.<run_number>` не меняются.
- [x] `windows-latest` остаётся только job'ом smoke-тестов (`dotnet test`), без производства артефактов.
- [x] Временный `.github/workflows/dotnet-check.yml` удалён.
- [x] Версия в источнике версии — `2.0.0`; Android `versionName` — 2.0.0, `versionCode` — `run_number`; `applicationId` `com.cugap.work_rest_time_balancer` и upload-ключ не изменились; подпись upload-ключом проверена локальной симуляцией с временным keystore; в универсальном APK восстановлен `armeabi-v7a` рядом с `arm64-v8a` и `x86_64`.
- [ ] APK ставится поверх 1.4.0 на устройстве (установка на реальном устройстве — в рамках ручной проверки ниже).
- [x] Поставка: self-contained папки x64, бит исполняемости в Linux-`tar.gz`, универсальный APK; без установщиков и подписи Windows.
- [ ] `workflow_dispatch` на `main` публикует Релиз 2.0.0; ручная проверка на Windows 11, Linux (X11 и Wayland) и Android пройдена по чек-листам (тикет 07): основной сценарий, напоминания, трей, автозапуск, строгий режим в текущих границах, экспорт/импорт и перенос данных.
- [x] Ссылки на ADR и README согласованы с тикетом 07.

## Comments

- `run_number` сквозной для workflow `Check`; переименование workflow или сброс нумерации недопустимы (ADR-0009).
- 2026-12-29: реализовано на интеграционной ветке (merge `e452651`, коммиты `3668d49`, `e100da0`, `6458d2e`; исправления по code review — merge `4961dbe`). Удалены `app/`, `core/`, `check.ps1`, `build.ps1`, `.github/scripts/*` и временный `dotnet-check.yml`; `dependabot.yml` переведён на NuGet; `Directory.Build.props` — версия `2.0.0`; Desktop-сборка — `work_rest_time_balancer`/`work_rest_time_balancer.exe`; `.github/workflows/check.yml` (`name: Check`) переписан на .NET: `check` (`dotnet test`), `check-windows` (smoke), `approve` (`environment: release`), параллельные `build-android`/`build-windows`/`build-linux` на Linux-раннерах, `release` на Ubuntu с `SHA256SUMS.txt`; подпись Android тем же upload-ключом через `AndroidSigning*` с `env:`-паролями, проверка подписи apksigner/keytool. Локально проверены: `dotnet test` (294 + 349), publish трёх платформ, упаковка zip/tar.gz и `sha256sum -c`, подпись временным JKS/PKCS12-keystore, YAML/`bash -n`. После ревью: `.github/**` убран из push-триггеров (CI-only push не создаёт Релиз; проверяется на PR/`workflow_dispatch`), в APK возвращён `armeabi-v7a`. Не проверены здесь: реальный прогон GitHub Actions на ubuntu-latest/windows-latest/ubuntu-22.04, `workflow_dispatch` и публикация Релиза 2.0.0 (нужны мерж в main, секреты и доступ к GitHub), установка APK поверх 1.4.0 и ручные проверки на Windows 11, Linux X11/Wayland и Android-устройстве по чек-листам `docs/agents/*-verification.md` — остаётся владельцу после мержа.
