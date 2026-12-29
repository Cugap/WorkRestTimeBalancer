# 02: Перенос ядра на C# с тестами паритета

**What to build:** Новый проект `src/WorkRestTimeBalancer.Core` (class library на `net10.0`, без зависимостей от Avalonia) — перенос `core/` 1:1 по поведению и границам: ритм и рабочий день, события и команды, снимок, настройки и валидация, упражнения и ротация, журнал, документ `formatVersion: 1` и экспорт/импорт, напоминания и правило 15 секунд строгого режима, порты `LocalDocumentStore`, файловый шлюз и напоминания. Все тест-кейсы `core/test` переносятся в `tests/WorkRestTimeBalancer.Core.Tests` (xUnit) как контракт паритета.

**Why:** Ядро — источник поведения приложения; перенос с тестами фиксирует паритет 1.4.0 и отвязывает оболочку от Flutter (спецификация, «Ядро и данные»).

**Blocked by:** 01 — spike go/no-go.

**Status:** ready-for-agent

## Перенос

- [ ] `src/WorkRestTimeBalancer.Core` создан; `net10.0`, `nullable` включён, предупреждения — ошибки; ссылок на Avalonia нет.
- [ ] Перенесены понятия и правила `core/lib/src`: `clock_time`, `work_window`, `work_day_engine` (движок и планировщик), `work_day_command`, `work_day_event`, `work_day_snapshot`, `rest_kind`, `rest_kind_profile`, `rest_counters`, `rest_reminder`, `rest_reminder_port`, `rhythm_settings`, `settings_validation`, `exercise`, `exercise_catalog`, `exercise_picker`, `persisted_document`, `document_transfer`, `local_document_store`, `document_file_gateway`.
- [ ] Семантика совпадает с Dart-версией и `GLOSSARY.md`: ритм без долга, короткий/длинный отдых/обед, отложение, пропуск, пауза/завершение, ротация упражнений и курсор, журнал, восстановление документа, правило 15 секунд.
- [ ] API на C#-идиомах (async `Task`, nullable, records/immutable-модели), но без перепроектирования домена и без новых слоёв.
- [ ] JSON документа и `work-rest-backup.json` совместим с текущим (`formatVersion: 1`, имена полей); повреждённый или чужой документ отклоняется без потери данных; экспорт содержит настройки и журнал без текущего дня, импорт не трогает идущий день.
- [ ] Даты, время (абсолютное время) и часовой пояс сериализуются совместимо.

## Тесты

- [ ] Все тест-кейсы `core/test` (18 тестовых файлов и support) перенесены в xUnit `tests/WorkRestTimeBalancer.Core.Tests`; поведенческие сценарии сохранены.
- [ ] `dotnet test` из корня решения проходит на Linux (и на Windows для smoke).

## Comments

- Исходник — `core/`; после cutover (тикет 06) он удаляется.
