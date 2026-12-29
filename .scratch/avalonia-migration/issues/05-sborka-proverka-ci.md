# 05: Сборка, проверка и CI нового стека

**What to build:** Решение .NET в корне, общие свойства `Directory.Build.props` (`net10.0`, nullable, warnings-as-errors, место версии), единая команда проверки `dotnet test` из корня решения, команды `dotnet publish` self-contained под `win-x64`, `linux-x64` и Android без Native AOT/ReadyToRun/trim/single-file и временный workflow `.github/workflows/dotnet-check.yml` для нового кода на время миграции.

**Why:** Требование — одна команда проверки и одна ОС сборки; рабочий процесс Flutter (`Check`, `run_number`, Релизы) нельзя трогать до cutover (ADR-0009/0014).

**Blocked by:** 01 — spike go/no-go.

**Status:** done

- [x] В корне лежит решение .NET, включающее проекты `src/` и `tests/`; `Directory.Build.props` задаёт `net10.0`, `Nullable`, `TreatWarningsAsErrors` и единое место версии.
- [x] `dotnet test` из корня решения — единственная команда проверки (тесты и анализаторы через сборку); работает одинаково на Linux и Windows, без PowerShell-обвязки.
- [x] Команды `dotnet publish -c Release -r win-x64` и `-r linux-x64` (self-contained, без Native AOT/ReadyToRun/trim/single-file) и сборка Android (`-f net10.0-android`) выполняются на Linux; команды и требования к тулчейну записаны.
- [x] `.github/workflows/dotnet-check.yml` с отдельным именем (не `Check`) запускается на PR и push с `src/**`, `tests/**`, файлами решения и workflow; job'ы: `dotnet test` на `ubuntu-latest` и smoke `dotnet test` на `windows-latest`; артефактов, секретов и релиза нет.
- [x] Существующий `.github/workflows/check.yml` и Flutter-пайплайн не меняются; имя `Check` и `run_number` сохраняются.
- [x] Установка .NET SDK/Android workload/Android SDK/JDK в CI закреплена версиями; локальные требования описаны.
- [x] CI зелёный на обеих ОС.

## Comments

- Версия 2.0.0 выставляется при cutover (тикет 06); здесь важно место хранения версии.
- 2026-12-29: реализовано на интеграционной ветке (merge `33155f2`, коммиты `572707a`, `c85dafe`, `c03ba46`). Добавлены `Directory.Build.props` (общие свойства, `TreatWarningsAsErrors`, единый `<Version>`, явные `Publish* = false`), `Directory.Packages.props` (CPM), `global.json` (SDK 10.0.405), `docs/build.md` с командами и требованиями, `.github/workflows/dotnet-check.yml` (`Dotnet Check`, job `test` на ubuntu-latest и windows-latest с закреплёнными .NET SDK 10.0.405, Temurin JDK 21, workload android и Android SDK platform android-36/build-tools 36.0.0; без артефактов и секретов). `dotnet test` из корня — 294 + 349; `dotnet publish` Linux (~106 МиБ), Windows-кросс (~233 МиБ) и Android выполняется на Linux; `check.yml` Flutter не тронут. Временный workflow удалён в тикете 06 и заменён `Check` на .NET.
- 2026-12-29: CI зелёный подтверждён после мержа PR #25: workflow `Check` на PR (run 52444436245) — `Check` и `Windows smoke` успешно; на push в `main` (run 52445532898) успешно прошли все job'ы: `Check`, `Windows smoke`, `Approve release`, `Build Android`, `Build Windows`, `Build Linux`, `Release`.
