# 05: Сборка, проверка и CI нового стека

**What to build:** Решение .NET в корне, общие свойства `Directory.Build.props` (`net10.0`, nullable, warnings-as-errors, место версии), единая команда проверки `dotnet test` из корня решения, команды `dotnet publish` self-contained под `win-x64`, `linux-x64` и Android без Native AOT/ReadyToRun/trim/single-file и временный workflow `.github/workflows/dotnet-check.yml` для нового кода на время миграции.

**Why:** Требование — одна команда проверки и одна ОС сборки; рабочий процесс Flutter (`Check`, `run_number`, Релизы) нельзя трогать до cutover (ADR-0009/0014).

**Blocked by:** 01 — spike go/no-go.

**Status:** ready-for-agent

- [ ] В корне лежит решение .NET, включающее проекты `src/` и `tests/`; `Directory.Build.props` задаёт `net10.0`, `Nullable`, `TreatWarningsAsErrors` и единое место версии.
- [ ] `dotnet test` из корня решения — единственная команда проверки (тесты и анализаторы через сборку); работает одинаково на Linux и Windows, без PowerShell-обвязки.
- [ ] Команды `dotnet publish -c Release -r win-x64` и `-r linux-x64` (self-contained, без Native AOT/ReadyToRun/trim/single-file) и сборка Android (`-f net10.0-android`) выполняются на Linux; команды и требования к тулчейну записаны.
- [ ] `.github/workflows/dotnet-check.yml` с отдельным именем (не `Check`) запускается на PR и push с `src/**`, `tests/**`, файлами решения и workflow; job'ы: `dotnet test` на `ubuntu-latest` и smoke `dotnet test` на `windows-latest`; артефактов, секретов и релиза нет.
- [ ] Существующий `.github/workflows/check.yml` и Flutter-пайплайн не меняются; имя `Check` и `run_number` сохраняются.
- [ ] Установка .NET SDK/Android workload/Android SDK/JDK в CI закреплена версиями; локальные требования описаны.
- [ ] CI зелёный на обеих ОС.

## Comments

- Версия 2.0.0 выставляется при cutover (тикет 06); здесь важно место хранения версии.
