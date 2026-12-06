# 01: Ядро и документ: настройка строгого режима и причина старта

**What to build:** Ядро хранит настройку `strictMode` (по умолчанию выключена) и умеет отличать отдых, начатый вручную, от отдыха, начатого строгим режимом. Настройка и причина старта переживают сохранение, экспорт и импорт; старые документы без новых полей читаются с умолчаниями. Правила автостарта появятся в тикете 02 — здесь только данные и их транспорт.

**Blocked by:** None (can start immediately).

**Status:** done

- [x] `RhythmSettings.strictMode` — поле по умолчанию `false`, участвует в `copyWith`, `==`, `hashCode` и `toString`.
- [x] Геттер `RhythmSettings.strictModeActive` возвращает `strictMode && notificationsEnabled` — действующий строгий режим, общий для ядра и оболочки.
- [x] Документ пишет `strictMode` в настройках; при чтении отсутствующее поле даёт `false`. `formatVersion` остаётся `1`, старые документы читаются без ошибки.
- [x] Новое перечисление `RestStartCause { manual, strict }`; `WorkDayEvent.restStarted` принимает необязательную причину со значением по умолчанию `manual`.
- [x] Причина участвует в `==`, `hashCode` и `toString` события.
- [x] JSON события `restStarted` пишет `restStartCause`; отсутствие поля читается как `manual`; для остальных событий поле не пишется.
- [x] Экспорт и импорт переносят `strictMode` и причину старта; импорт документа без новых полей не меняет поведение.
- [x] Тесты ядра: умолчание настройки, круговой рейс `RhythmSettings`, чтение документа без `strictMode`, круговой рейс причины, старый документ без поля причины.
- [x] `dart analyze` и `dart test` в `core` проходят.

## Comments

- Реализовано в ветке `strict-mode/01-core-settings-and-journal`. `RhythmSettings` получил `strictMode` (по умолчанию `false`) и геттер `strictModeActive`; поле участвует в `copyWith`, `==`, `hashCode` и `toString`. Документ пишет `strictMode` в настройках и читает отсутствующее поле как `false`; `formatVersion` остался `1`.
- Добавлены `RestStartCause { manual, strict }` и `WorkDayEvent.restStartCause` со значением по умолчанию `manual`; причина участвует в `==`, `hashCode` и `toString`, пишется в JSON только у `restStarted` (поле `restStartCause`) и читается из старого документа без поля как `manual`. Экспорт и импорт переносят новые значения через общий `PersistedDocument`, правки `DocumentTransfer` не потребовались.
- Тесты: `core/test/settings_test.dart` (умолчание, `strictModeActive`, `copyWith`/равенство, `updateSettings`, сброс), `core/test/work_day_event_test.dart` (причина по умолчанию, равенство, `toString`, отсутствие причины у других событий), `core/test/persistence_test.dart` (круговой рейс `strictMode` и причины, документ без новых полей, поле только у `restStarted`), `core/test/transfer_test.dart` (экспорт и импорт, старый документ).
- Проверка: `dart analyze` — без замечаний; `dart test --reporter failures-only` — 223 теста, все прошли.
