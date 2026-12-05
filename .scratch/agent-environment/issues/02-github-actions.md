# 02: GitHub Actions запускает check.ps1

**What to build:** Workflow `.github/workflows/check.yml` на GitHub Actions: на каждый `push` во все ветки и на `pull_request` поднимает `ubuntu-latest`, ставит Flutter 3.47.9, кеширует pub-зависимости и запускает `pwsh ./check.ps1`. Сборки Android и Windows в workflow не входят. Локальная команда и CI — один и тот же скрипт, поэтому проверка не расходится.

**Why:** После удаления iOS-workflow в `c5ea98f` в репозитории не осталось ни одного автоматического прогона тестов и анализа. Прямые пуши в ветки, как в истории MVP, PR-only гейт не покрывает, поэтому workflow срабатывает и на push.

**Blocked by:** 01 — Скрипт проверки check.ps1.

**Status:** ready-for-agent

- [ ] `.github/workflows/check.yml` запускается на `push` (все ветки) и `pull_request`.
- [ ] Job использует `ubuntu-latest`, `actions/checkout` и `subosito/flutter-action` с закреплённой версией Flutter 3.47.9 и кешем pub.
- [ ] Проверка выполняется одной командой `pwsh ./check.ps1`; команды из `check.ps1` в YAML не дублируются.
- [ ] Сборки Android/Windows, публикация и секреты в workflow отсутствуют.
- [ ] После пуша ветки workflow виден в GitHub Actions и завершается зелёным; ветка с намеренно сломанным тестом делает чек красным, после отката — снова зелёным. Финальный прогон на GitHub подтверждает человек.
