# Спецификация: окружение агента

**Status:** ready-for-agent

## Problem Statement

В MVP проверка была ручной: тесты и анализ запускались отдельными командами, CI
не было. Документация трекера расходилась с фактическими файлами. Знания о
проверке напоминаний на Android остались разбросаны по истории тикетов 14/16 и
22–25.

## Solution

Четыре задачи:

1. `check.ps1` — одна команда проверки обоих пакетов из корня репозитория.
2. GitHub Actions запускает тот же `check.ps1`.
3. Формат статусов трекера согласован с файлами.
4. `docs/agents/android-verification.md` — справочник ручной проверки на Android.

## Tickets

- [01: Скрипт проверки check.ps1](issues/01-skript-proverki.md)
- [02: GitHub Actions запускает check.ps1](issues/02-github-actions.md)
- [03: Согласовать формат трекера с файлами](issues/03-format-trekera.md)
- [04: Документ проверки напоминаний на Android](issues/04-proverka-android.md)

## Out of Scope

- Сборки Android и Windows в CI.
- Публикация сборок и секреты.
- Изменение поведения приложения и ядра.
