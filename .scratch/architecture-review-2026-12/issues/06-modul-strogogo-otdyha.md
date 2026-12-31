**Status:** done

# 06: Модуль строгого отдыха

Ответ на вопрос «строгий отдых начался и удерживает внимание» скачет по шести
модулям: `StrictModeTicker` (конструктор с 12 параметрами, из них 9
колбэков/портов), `StrictHoldController` (создаётся внутри тикера),
`KeepScreenOnController` и `StrictBackgroundController` (создаются в
`ShellViewModel`), сам `ShellViewModel` (дублирование `WindowHoldSupported ×2`
— два независимых источника). Фазовые правила повторены четырежды: тикер
`R|RO|R`, `StrictBackgroundController` `R|RO|R`, `KeepScreenOnController`
`RO|R`, `StrictHoldController` `R`.

## Что сделать

- Новый модуль `StrictRestController` (в `App/Strict/`): владеет секундным
  таймером (`IAppTimerFactory`) и политикой строгого отдыха — tick, hold,
  keep-screen-on, выход на передний план, открытие предложения; управляется
  снапшотом движка; фазовые предикаты живут в нём один раз.
- Порты `IStrictHoldPort`, `IKeepScreenOnPort`, `IStrictBackgroundPort`
  остаются портами голов (с `LatchedPort` как сейчас) — модуль получает
  порты, а не колбэки.
- `StrictModeTicker`, `StrictHoldController`, `KeepScreenOnController`,
  `StrictBackgroundController` поглощаются модулем и удаляются.
- `ShellViewModel` подключает модуль; дублирование `WindowHoldSupported ×2`
  схлопывается в один источник.
- 15-секундное правило (`StrictGrace`) остаётся в Core без изменений
  (ADR-0008/ADR-0013).

## Критерии приёмки

- Фазовые предикаты строгого отдыха записаны один раз.
- Конструктора с пучком колбэков нет; тесты модуля — фейки трёх портов, а не
  harness из счётчиков на каждый тест.
- Поведение не изменилось: hold окна, keep-screen-on, фоновый сервис, выход на
  передний план и открытие предложения работают как раньше.
- Тесты: `StrictModeTickerTest` (11) переписан против модуля;
  `StrictHoldTest` (12), `KeepScreenOnTest` (10), `BackgroundServiceTest` (6)
  слиты в набор модуля; headless `StrictModeShellTest` остаётся сквозным;
  Core `StrictModeTest` (29) не тронут.
- `dotnet test` зелёный.

## Comments
- 2026-12-31: реализовано в коммите 1daf51e ветки refactor/architecture-review-2026-12 (PR #28), `dotnet test` зелёный.
