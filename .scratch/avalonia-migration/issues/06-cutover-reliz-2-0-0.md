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
- [x] Релиз 2.0.0 опубликован: PR #25 влит в `main` (squash `0590799`), workflow `Check` на push в `main` (run 52445532898) прошёл все job'ы, Релиз `v2.0.0+build.80` содержит `work_rest_time_balancer-2.0.0-build.80-android.apk`, `work_rest_time_balancer-2.0.0-build.80-windows-x64.zip`, `work_rest_time_balancer-2.0.0-build.80-linux-x64.tar.gz` и `SHA256SUMS.txt`. `workflow_dispatch` на `main` отдельно не запускался: публикация прошла штатным путём push в `main` через тот же job `release`.
- [ ] Ручная проверка на Windows 11, Linux (X11 и Wayland) и Android пройдена по чек-листам (тикет 07): основной сценарий, напоминания, трей, автозапуск, строгий режим в текущих границах, экспорт/импорт и перенос данных.
- [x] Ссылки на ADR и README согласованы с тикетом 07.

## Comments

- `run_number` сквозной для workflow `Check`; переименование workflow или сброс нумерации недопустимы (ADR-0009).
- 2026-12-29: реализовано на интеграционной ветке (merge `e452651`, коммиты `3668d49`, `e100da0`, `6458d2e`; исправления по code review — merge `4961dbe`). Удалены `app/`, `core/`, `check.ps1`, `build.ps1`, `.github/scripts/*` и временный `dotnet-check.yml`; `dependabot.yml` переведён на NuGet; `Directory.Build.props` — версия `2.0.0`; Desktop-сборка — `work_rest_time_balancer`/`work_rest_time_balancer.exe`; `.github/workflows/check.yml` (`name: Check`) переписан на .NET: `check` (`dotnet test`), `check-windows` (smoke), `approve` (`environment: release`), параллельные `build-android`/`build-windows`/`build-linux` на Linux-раннерах, `release` на Ubuntu с `SHA256SUMS.txt`; подпись Android тем же upload-ключом через `AndroidSigning*` с `env:`-паролями, проверка подписи apksigner/keytool. Локально проверены: `dotnet test` (294 + 349), publish трёх платформ, упаковка zip/tar.gz и `sha256sum -c`, подпись временным JKS/PKCS12-keystore, YAML/`bash -n`. После ревью: `.github/**` убран из push-триггеров (CI-only push не создаёт Релиз; проверяется на PR/`workflow_dispatch`), в APK возвращён `armeabi-v7a`.
- 2026-12-29: после мержа PR #25 в `main` и публикации Релиза `v2.0.0+build.80` (run 52445532898: `Check`, `Windows smoke`, `Approve release`, `Build Android`, `Build Windows`, `Build Linux`, `Release` — все успешны; в Релизе четыре ожидаемых файла) подтверждены прогон GitHub Actions и публикация Релиза. Открытыми остаются пункты, требующие ручной проверки: установка APK поверх 1.4.0 и чек-листы Windows 11 / Linux X11+Wayland / Android.
