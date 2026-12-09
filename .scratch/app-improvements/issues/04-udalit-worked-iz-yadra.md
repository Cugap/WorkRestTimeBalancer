# 04: Удалить worked из ядра, персистентности и экрана

**What to build:** Полное удаление накопленного показателя работы:
`WorkDaySnapshot.worked`, `WorkDayEngine._worked` и всех его обновлений,
`WorkDayState.worked` и JSON-поля `workedMs`, строки «Отработано» на экране
рабочего дня. Старые документы с `workedMs` читаются с игнором поля.

**Why:** Приложение не наблюдает фактическую работу человека; аккумулятор
включает простой, время в предложении отдыха и время закрытого приложения.
Показывать его как «отработано» — вводить в заблуждение (ADR-0011).

**Status:** done

## Ядро

- [x] `WorkDaySnapshot` не содержит `worked`; конструктор и все создания
      снапшота обновлены (`core/lib/src/work_day_snapshot.dart:42-43`,
      `core/lib/src/work_day_engine.dart:724`).
- [x] `WorkDayEngine._worked` удалён: инкременты при старте отдыха (`:379`),
      паузе (`:541`), завершении дня (`:615-618`) и конце окна (`:1237-1240`),
      сброс при старте (`:326`), восстановление (`:270`), `_workedAt`
      (`:1408-1414`).
- [x] `WorkDayState.worked` удалён из `toJson`, `fromJson`, `==` и `hashCode`;
      `workedMs` больше не пишется (`core/lib/src/persisted_document.dart:67,
      97-98, 125, 153, 176, 217`).
- [x] Документ без `workedMs` читается; документ с `workedMs` читается с
      игнором поля; `formatVersion` не меняется.
- [x] Экспорт/импорт не изменились: блок дня и так не экспортируется.

## Приложение

- [x] Строка «Отработано» удалена из `app/lib/src/work_day_screen.dart:379-383`.
- [x] Виджет-тест: ни в одной фазе экрана нет текста «Отработано».
- [x] Тесты, читающие `snapshot.worked`, переписаны на другие проверки:
      `app/test/persistence_test.dart:21`,
      `app/test/persistence_widget_test.dart:53`; тесты ядра — все вхождения.

## Проверка

- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.
- [x] Новый тест: старый JSON с `workedMs` загружается без ошибки и без
      показателя.

## Comments

- Удаление строки на экране входит в этот тикет, потому что удаление поля
  снапшота ломает сборку приложения; иначе `check.ps1` не станет зелёным.
- Журнал событий не трогаем; `untilNextRest == 0` в `restOffered` остаётся.
- 2026-12-09: `WorkDaySnapshot.worked`, `WorkDayEngine._worked` со всеми
  обновлениями и `WorkDayState.worked`/`workedMs` удалены; `formatVersion`
  остался 1. Старый JSON с `workedMs` проверен тестом
  `core/test/persistence_test.dart` («документ с workedMs читается, поле
  игнорируется»): документ читается, движок из него восстанавливается, новый
  документ поле не пишет. Виджет-тест в `app/test/work_day_screen_test.dart`
  проходит все достижимые фазы (notStarted, running, restOffered, resting,
  paused, finished) и не находит «Отработано». Тесты ядра, читавшие
  `snapshot.worked`, переписаны на наблюдаемый ритм (`phase`, `untilNextRest`,
  `nextRestAt`, `workIntervalStartedAt`, события). `.\check.ps1` —
  `core: OK`, `app: OK`.
- Остаточный риск: в сценариях ядра удалены только проверки `worked`; сами
  сценарии по-прежнему проверяют фазы и ритм. Часы системного времени назад
  теперь проверяются равенством `untilNextRest`, а не накопленного значения.
