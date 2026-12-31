**Status:** done

# 04: Состояние Ритма одним модулем

`RestCounters` компактно кодирует правила прогрессии Ритма, но движок хранит
состояние россыпью (`_nextShortRestAt`, `_nextLongRestAt`, `_nextMealAt`,
`_mealTaken`, плюс якорь предложения/отложений `_nextRestAt`, `_offerKind`,
`_postponesUsed`) и упаковывает/распаковывает его в `RestCounters` в пяти
местах (`SkipAt`, `ReminderCounters`, `EndRest`, `ScheduleNextOffer`,
повторный вывод `MealCandidateAt`). Правило сдвига после паузы существует дважды
в разных формах: `ResumeAt` вручную выкраивает исключение «момент обеда —
настенное время», а ветка Resting в `ReminderCounters` выводит заново через
`AfterRest`.

## Что сделать

- Внутренний модуль `RhythmState` в Core: `RestCounters` + meal-taken + якорь
  предложения/отложений. Движок хранит один его экземпляр вместо россыпи
  полей.
- Pack/unpack в пяти местах и повторный вывод `MealCandidateAt` исчезают;
  сидинг в `Start`, `BeginRest`, `PostponeRestAt`, rebase в
  `ApplySettingsToSchedule`, `ClearSchedule` — операции над `RhythmState`.
- Правило сдвига после паузы звучит в модуле один раз: `Resume(pausedFor)` с
  исключением «момент обеда — настенное время» внутри модуля (ручная выкройка
  в `ResumeAt` уходит); ветка Resting остаётся выводом через `AfterRest`
  (отдых доигрывает до планового конца — другая семантика), но вызывается как
  операция модуля.
- Инварианты: публичный интерфейс движка не меняется; `WorkDayState` и
  JSON-ключи (`nextShortRestAt`, `nextLongRestAt`, `nextMealAt`, `mealTaken`,
  `nextRestAt`, `offerKind`, `postponesUsed`) не меняются; `State()`/
  `ApplyState()` мапят состояние ровно один раз.

## Критерии приёмки

- Поведение не изменилось: эквивалентность держат существующие тесты движка,
  проходящие без правок (включая `StrictModeTest`, `PostponeTest`,
  `RestoreTest`, `TransferTest`, `PersistenceTest`).
- Правила Ритма (прогрессия, сдвиг паузы, «обед — настенное время»)
  переформулируются в одном модуле, а не пере-выводятся на каждом вызове.
- `dotnet test` зелёный.

## Comments
- 2026-12-31: реализовано в коммите 1a1d85a ветки refactor/architecture-review-2026-12 (PR #28), `dotnet test` зелёный.
