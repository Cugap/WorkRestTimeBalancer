# 06: Cutover и Релиз 2.0.0

**What to build:** Переключение репозитория и Релиз-пайплайна с Flutter на Avalonia после паритета: удаление Flutter-кода и скриптов, перевод workflow `Check` на .NET с сохранением имени, `run_number`, гейта `approve`, форматов и имён ассетов, сборка всех трёх артефактов на Linux-раннерах, версия 2.0.0 и ручная проверка Релиза на Windows, Linux и Android.

**Why:** Пользователи должны получить обновление с тем же `applicationId` и монотонным `versionCode`, а Релиз-процесс — сохранить контракты ADR-0009/0010/0014, но собираться с Linux.

**Blocked by:** 01, 02, 03, 04, 05 — паритет и новая сборка; 07 — документация и чек-листы.

**Status:** ready-for-agent

- [ ] Flutter-код (`app/`, `core/`, `check.ps1`, `build.ps1`) удалён после подтверждения паритета (тикеты 02–05 закрыты).
- [ ] `.github/workflows/check.yml` переведён на .NET: имя `Check` не изменено; триггеры — PR и push в `main` с `src/**`, `tests/**` и инфраструктурой; job `check` — `dotnet test`; гейт `approve` (`environment: release`) сохранён перед подписью Android и публикацией.
- [ ] `build-android` (`ubuntu-latest`), `build-windows` (`ubuntu-latest`, кросс-публикация `win-x64` с Linux), `build-linux` (`ubuntu-22.04` ради glibc 2.35) собирают те же артефакты: подписанный upload-ключом APK, `windows-x64.zip`, `linux-x64.tar.gz`; `release` на Ubuntu считает `SHA256SUMS.txt` и публикует Релиз; имена ассетов и тег `v<version>+build.<run_number>` не меняются.
- [ ] `windows-latest` остаётся только job'ом smoke-тестов (`dotnet test`), без производства артефактов.
- [ ] Временный `.github/workflows/dotnet-check.yml` удалён.
- [ ] Версия в источнике версии — `2.0.0`; Android `versionName` — 2.0.0, `versionCode` — `run_number`; `applicationId` `com.cugap.work_rest_time_balancer` и upload-ключ не изменились; APK ставится поверх 1.4.0.
- [ ] Поставка: self-contained папки x64, бит исполняемости в Linux-`tar.gz`, универсальный APK; без установщиков и подписи Windows.
- [ ] `workflow_dispatch` на `main` публикует Релиз 2.0.0; ручная проверка на Windows 11, Linux (X11 и Wayland) и Android пройдена по чек-листам (тикет 07): основной сценарий, напоминания, трей, автозапуск, строгий режим в текущих границах, экспорт/импорт и перенос данных.
- [ ] Ссылки на ADR и README согласованы с тикетом 07.

## Comments

- `run_number` сквозной для workflow `Check`; переименование workflow или сброс нумерации недопустимы (ADR-0009).
