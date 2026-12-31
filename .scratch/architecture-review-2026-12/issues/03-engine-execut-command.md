**Status:** done

# 03: Execute — движок принимает свои команды

Движок сообщает в снапшоте, какие значения `WorkDayCommand` принимает, но
вызывающий код, держащий значение enum, не может вернуть его движку: три
дословных девяти-ручейных switch'а (`WorkDayViewModel.Dispatch`,
`RestViewModel.Dispatch`, `WorkDayScenarioTest.Dispatch`) переводят enum в
вызовы девяти методов; новая команда означает четыре согласованные правки.

## Что сделать

- На `WorkDayEngine`: `public WorkDayCommandResult Execute(WorkDayCommand
  command, DateTime now)` — switch по enum внутри движка, каждая ветка идёт
  через существующий приватный `Commanded(now, …)`, поэтому синхронизация
  часов (`SyncWithClock`) и пуш плана напоминаний (`PushReminderPlan`)
  остаются идентичными.
- Девять командных методов остаются `public`: их напрямую вызывают ~34
  тестовых файла и `DesktopShell.cs:420` (`FinishWorkDay` вне switch);
  интернализация вне объёма.
- `WorkDayViewModel.Dispatch` и `RestViewModel.Dispatch`: switch заменяется
  вызовом `Execute(command, now)`; пост-эффекты (Snapshot, ApplySnapshot,
  `RejectionReason`, `_onStateChanged`, `LeaveAfterRest`) не меняются.
- `WorkDayScenarioTest.Dispatch`: switch заменяется
  `engine.Execute(command.Value, now)` с сохранением `_ => null` для
  отсутствующей команды.

## Критерии приёмки

- Поведение не изменилось: существующие тесты проходят без правок.
- Новая команда движка правится в движке (enum + метод + ветка `Execute` +
  `AvailableCommands`), ViewModel и scenario-таблицы не трогаются.
- `dotnet test` зелёный.

## Comments
- 2026-12-31: реализовано в коммите 5e1a47f ветки refactor/architecture-review-2026-12 (PR #28), `dotnet test` зелёный.
