# 02: GitHub Actions запускает check.ps1

**What to build:** Workflow `.github/workflows/check.yml` на GitHub Actions: на каждый `push` во все ветки и на `pull_request` поднимает `ubuntu-latest`, ставит Flutter 3.47.9, кеширует pub-зависимости и запускает `pwsh ./check.ps1`. Сборки Android и Windows в workflow не входят. Локальная команда и CI — один и тот же скрипт, поэтому проверка не расходится.

**Why:** После удаления iOS-workflow в `c5ea98f` в репозитории не осталось ни одного автоматического прогона тестов и анализа. Прямые пуши в ветки, как в истории MVP, PR-only гейт не покрывает, поэтому workflow срабатывает и на push.

**Blocked by:** 01 — Скрипт проверки check.ps1.

**Status:** done

- [x] `.github/workflows/check.yml` запускается на `push` (все ветки) и `pull_request`.
- [x] Job использует `ubuntu-latest`, `actions/checkout` и `subosito/flutter-action` с закреплённой версией Flutter 3.47.9 и кешем pub.
- [x] Проверка выполняется одной командой `pwsh ./check.ps1`; команды из `check.ps1` в YAML не дублируются.
- [x] Сборки Android/Windows, публикация и секреты в workflow отсутствуют.
- [x] После пуша ветки workflow виден в GitHub Actions и завершается зелёным; ветка с намеренно сломанным тестом делает чек красным, после отката — снова зелёным. Финальный прогон на GitHub подтверждает человек.

## Comments

- 2026-12-05: workflow добавлен в `74f943f`, доработка `1d072e3`, смержено в `agent-environment` (`1f265c6`). Установка `pkg-config libgtk-3-dev libx11-dev libxi-dev` нужна нативным ассетам `cnativeapi` (через `tray_manager`) на Linux; это подготовка среды, а не дублирование проверки. Проверка выполняется одним шагом `pwsh ./check.ps1`; команды анализа и тестов в YAML не дублируются. Статическая проверка: YAML парсится; `push` (все ветки) и `pull_request`; `ubuntu-latest`; Flutter 3.47.9 с `cache`/`pub-cache`; сборок, публикации и секретов нет.
- 2026-12-05: ветка `agent-environment` запушена; прогон [47505815611](https://github.com/Cugap/WorkRestTimeBalancer/actions/runs/47505815611) на `2154ae8` — success, шаги `Checkout repository`, `Install Linux native build dependencies`, `Set up Flutter` и `Run check.ps1` зелёные. Закрытие тикета подтверждено владельцем по результату прогона.
