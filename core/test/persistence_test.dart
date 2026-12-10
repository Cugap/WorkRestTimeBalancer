import 'dart:convert';

import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';

/// Порт хранения в памяти: тесты не трогают ни файлы, ни настройки платформы.
final class FakeStore implements LocalDocumentStore {
  FakeStore([this.document]);

  String? document;
  int writes = 0;

  @override
  Future<String?> read() async => document;

  @override
  Future<void> write(String document) async {
    writes++;
    this.document = document;
  }
}

DateTime _at(int hour, [int minute = 0]) => DateTime(2026, 3, 4, hour, minute);

/// Настройки без обеденного предложения: формат документа проверяется отдельно
/// от ритма.
const RhythmSettings _quietSettings = RhythmSettings(
  shortRestInterval: Duration(hours: 12),
  longRestInterval: Duration(hours: 12),
);

PersistedDocument _sampleDocument() {
  final engine = WorkDayEngine(settings: _quietSettings);
  engine.startWorkDay(_at(9));
  engine.snapshot(_at(9, 30));
  return engine.document();
}

void main() {
  group('документ хранилища', () {
    test('настройки и журнал переживают запись и чтение', () {
      final source = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          shortRestInterval: const Duration(minutes: 30),
          notificationsEnabled: false,
        ),
        journal: [
          WorkDayEvent.started(_at(9)),
          WorkDayEvent.paused(_at(10)),
          WorkDayEvent.resumed(_at(10, 5)),
          WorkDayEvent.restOffered(
            _at(10, 30),
            RestKind.long,
            plannedDuration: const Duration(minutes: 10),
          ),
          WorkDayEvent.restStarted(
            _at(10, 30),
            RestKind.long,
            plannedDuration: const Duration(minutes: 10),
          ),
          WorkDayEvent.restFinished(
            _at(10, 37),
            RestKind.long,
            restFinishReason: RestFinishReason.early,
            plannedDuration: const Duration(minutes: 10),
            actualDuration: const Duration(minutes: 7),
          ),
          WorkDayEvent.settingsChanged(_at(11)),
          WorkDayEvent.finished(_at(18), WorkDayFinishReason.workWindowEnded),
        ],
        day: null,
      );

      final restored = PersistedDocument.fromJsonString(source.toJsonString());

      expect(restored.settings, source.settings);
      expect(restored.journal, source.journal);
      expect(restored.day, isNull);
      expect(restored, source);
    });

    test('настройки трея и автозапуска переживают запись и чтение', () {
      final source = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          minimizeToTray: false,
          launchAtStartup: true,
        ),
        journal: const [],
        day: null,
      );

      final restored = PersistedDocument.fromJsonString(source.toJsonString());

      expect(restored.settings.minimizeToTray, isFalse);
      expect(restored.settings.launchAtStartup, isTrue);
    });

    test('документ без настроек трея читается со значениями по умолчанию', () {
      final json = _sampleDocument().toJson();
      final settings = json['settings']! as Map<String, Object?>;
      settings
        ..remove('minimizeToTray')
        ..remove('launchAtStartup');

      final restored = PersistedDocument.fromJsonString(jsonEncode(json));

      expect(restored.settings.minimizeToTray, isFalse);
      expect(restored.settings.launchAtStartup, isFalse);
    });

    test('состояние дня переживает запись и чтение без потерь', () {
      final source = _sampleDocument();
      expect(source.day, isNotNull);

      final restored = PersistedDocument.fromJsonString(source.toJsonString());

      expect(restored.day, source.day);
      expect(restored.day!.lastObservedAt, _at(9, 30));
      expect(restored.day!.phase, WorkDayPhase.running);
      expect(restored.journal, source.journal);
    });

    test('документ с workedMs читается, поле игнорируется', () {
      // Документы, записанные до удаления показателя, содержат workedMs.
      // Парсер обязан их прочитать, а новый документ — не писать это поле.
      final json = _sampleDocument().toJson();
      final day = json['day']! as Map<String, Object?>;
      day['workedMs'] = const Duration(minutes: 30).inMilliseconds;

      final restored = PersistedDocument.fromJsonString(jsonEncode(json));

      expect(restored.day!.phase, WorkDayPhase.running);
      expect(restored.day!.lastObservedAt, _at(9, 30));
      expect(
        (restored.toJson()['day']! as Map<String, Object?>).containsKey(
          'workedMs',
        ),
        isFalse,
        reason: 'показатель работы больше не пишется',
      );

      final engine = WorkDayEngine.restore(restored);
      expect(engine.snapshot(_at(9, 35)).phase, WorkDayPhase.running);
    });

    test('документ содержит явную версию формата', () {
      final json = _sampleDocument().toJson();

      expect(json['formatVersion'], PersistedDocument.formatVersion);
      expect(PersistedDocument.formatVersion, 1);
    });

    test('настройки и журнал выбираются отдельно от состояния дня', () {
      final source = _sampleDocument();
      final withoutDay = source.withDay(null);

      expect(withoutDay.settings, source.settings);
      expect(withoutDay.journal, source.journal);
      expect(withoutDay.day, isNull);

      final withOtherJournal = source.withSettingsAndJournal(
        RhythmSettings.defaults,
        [WorkDayEvent.started(DateTime(2026, 3, 5, 9))],
      );
      expect(withOtherJournal.settings, RhythmSettings.defaults);
      expect(withOtherJournal.journal, hasLength(1));
      expect(withOtherJournal.day, source.day);
    });

    test('неизвестная версия отклоняется, данные не меняются', () {
      final json = _sampleDocument().toJson()..['formatVersion'] = 99;

      expect(
        () => PersistedDocument.fromJsonString(jsonEncode(json)),
        throwsA(
          isA<DocumentFormatException>().having(
            (error) => error.reason,
            'причина',
            DocumentRejection.unsupportedVersion,
          ),
        ),
      );
    });

    test('повреждённый JSON отклоняется', () {
      expect(
        () => PersistedDocument.fromJsonString('{не json'),
        throwsA(
          isA<DocumentFormatException>().having(
            (error) => error.reason,
            'причина',
            DocumentRejection.malformed,
          ),
        ),
      );
    });

    test('документ без обязательных полей отклоняется', () {
      for (final source in <String>[
        '{}',
        '[]',
        '{"formatVersion":1}',
        '{"formatVersion":1,"settings":{},"journal":[]}',
      ]) {
        expect(
          () => PersistedDocument.fromJsonString(source),
          throwsA(
            isA<DocumentFormatException>().having(
              (error) => error.reason,
              'причина',
              DocumentRejection.malformed,
            ),
          ),
          reason: source,
        );
      }
    });

    test('неизвестный тип события отклоняется', () {
      final json = _sampleDocument().toJson();
      (json['journal']! as List<Object?>)[0] = {
        'type': 'что-то новое',
        'at': _at(9).toIso8601String(),
      };

      expect(
        () => PersistedDocument.fromJsonString(jsonEncode(json)),
        throwsA(isA<DocumentFormatException>()),
      );
    });

    test('неизвестная фаза дня отклоняется', () {
      final json = _sampleDocument().toJson();
      (json['day']! as Map<String, Object?>)['phase'] = 'телепорт';

      expect(
        () => PersistedDocument.fromJsonString(jsonEncode(json)),
        throwsA(isA<DocumentFormatException>()),
      );
    });

    test('непригодные для движка настройки отклоняются', () {
      final json = _sampleDocument().toJson();
      (json['settings']! as Map<String, Object?>)['workStart'] = '18:00';
      (json['settings']! as Map<String, Object?>)['workEnd'] = '09:00';

      expect(
        () => PersistedDocument.fromJsonString(jsonEncode(json)),
        throwsA(
          isA<DocumentFormatException>().having(
            (error) => error.reason,
            'причина',
            DocumentRejection.malformed,
          ),
        ),
      );
    });
  });

  group('строгий режим и причина старта', () {
    test('strictMode переживает запись и чтение', () {
      final source = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(strictMode: true),
        journal: const <WorkDayEvent>[],
      );

      final json = source.toJson();
      final settingsJson = json['settings']! as Map<String, Object?>;
      expect(settingsJson['strictMode'], isTrue);
      expect(json['formatVersion'], 1);

      final restored = PersistedDocument.fromJsonString(jsonEncode(json));

      expect(restored.settings.strictMode, isTrue);
      expect(restored.settings.strictModeActive, isTrue);
      expect(restored.settings, source.settings);
    });

    test('выключенные напоминания не мешают хранить строгий режим', () {
      final source = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          strictMode: true,
          notificationsEnabled: false,
        ),
        journal: const <WorkDayEvent>[],
      );

      final restored = PersistedDocument.fromJsonString(source.toJsonString());

      expect(restored.settings.strictMode, isTrue);
      expect(restored.settings.strictModeActive, isFalse);
    });

    test('документ без strictMode читается выключенным', () {
      final json = _sampleDocument().toJson();
      final settings = json['settings']! as Map<String, Object?>;
      settings.remove('strictMode');

      final restored = PersistedDocument.fromJsonString(jsonEncode(json));

      expect(restored.settings.strictMode, isFalse);
      expect(restored.settings.strictModeActive, isFalse);
      expect(restored.settings.notificationsEnabled, isTrue);
    });

    test('причина старта отдыха переживает запись и чтение', () {
      final strict = WorkDayEvent.restStarted(
        _at(9, 25),
        RestKind.short,
        plannedDuration: const Duration(minutes: 3),
        restStartCause: RestStartCause.strict,
      );
      final manual = WorkDayEvent.restStarted(
        _at(9, 50),
        RestKind.short,
        plannedDuration: const Duration(minutes: 3),
      );
      final source = PersistedDocument(
        settings: RhythmSettings.defaults,
        journal: [strict, manual],
      );

      final restored = PersistedDocument.fromJsonString(source.toJsonString());

      expect(restored.journal, [strict, manual]);
      expect(restored.journal[0].restStartCause, RestStartCause.strict);
      expect(restored.journal[1].restStartCause, RestStartCause.manual);
    });

    test('старый документ без причины старта читается как ручной', () {
      final json = PersistedDocument(
        settings: RhythmSettings.defaults,
        journal: [
          WorkDayEvent.restStarted(
            _at(9, 25),
            RestKind.short,
            plannedDuration: const Duration(minutes: 3),
          ),
        ],
      ).toJson();
      final event =
          (json['journal']! as List<Object?>).single as Map<String, Object?>;
      event.remove('restStartCause');

      final restored = PersistedDocument.fromJsonString(jsonEncode(json));

      expect(restored.journal.single.restStartCause, RestStartCause.manual);
      expect(
        restored.journal.single,
        WorkDayEvent.restStarted(
          _at(9, 25),
          RestKind.short,
          plannedDuration: const Duration(minutes: 3),
        ),
      );
    });

    test('поле причины пишется только у события начала отдыха', () {
      final json = PersistedDocument(
        settings: RhythmSettings.defaults,
        journal: [
          WorkDayEvent.started(_at(9)),
          WorkDayEvent.restOffered(
            _at(9, 25),
            RestKind.short,
            plannedDuration: const Duration(minutes: 3),
          ),
          WorkDayEvent.restStarted(
            _at(9, 25),
            RestKind.short,
            plannedDuration: const Duration(minutes: 3),
            restStartCause: RestStartCause.strict,
          ),
          WorkDayEvent.restFinished(
            _at(9, 28),
            RestKind.short,
            plannedDuration: const Duration(minutes: 3),
            actualDuration: const Duration(minutes: 3),
          ),
        ],
      ).toJson();

      for (final item in json['journal']! as List<Object?>) {
        final event = item as Map<String, Object?>;
        if (event['type'] == WorkDayEventType.restStarted.name) {
          expect(event['restStartCause'], RestStartCause.strict.name);
        } else {
          expect(event.containsKey('restStartCause'), isFalse);
        }
      }
    });
  });

  group('курсор начала ротации', () {
    WorkDayEngine restingEngine() {
      final engine = WorkDayEngine(
        settings: const RhythmSettings(
          shortRestInterval: Duration(minutes: 25),
          longRestInterval: Duration(hours: 12),
        ),
      );
      engine.startWorkDay(_at(9));
      engine.snapshot(_at(9, 25));
      engine.startRest(_at(9, 25));
      return engine;
    }

    test('курсор начала ротации переживает запись и чтение', () {
      final source = restingEngine().document();
      expect(source.day!.restExerciseStartIndex, 0);

      final json = source.toJson();
      expect(
        (json['day']! as Map<String, Object?>)['restExerciseStartIndex'],
        0,
      );

      final restored = PersistedDocument.fromJsonString(jsonEncode(json));

      expect(restored.day, source.day);
      expect(restored.day!.restExerciseStartIndex, 0);
    });

    test('документ без restExerciseStartIndex читается с null', () {
      final json = restingEngine().document().toJson();
      (json['day']! as Map<String, Object?>)
        ..remove('restExerciseStartIndex')
        ..['nextExerciseIndex'] = 5;

      final restored = PersistedDocument.fromJsonString(jsonEncode(json));

      expect(restored.day!.restExerciseStartIndex, isNull);
      expect(restored.day!.nextExerciseIndex, 5);
    });

    test('состояния с разным курсором начала не равны', () {
      WorkDayState stateWith(int? startIndex) => WorkDayState(
        lastObservedAt: _at(9, 25),
        phase: WorkDayPhase.resting,
        restExerciseStartIndex: startIndex,
        nextExerciseIndex: 3,
      );

      expect(stateWith(0), stateWith(0));
      expect(stateWith(0).hashCode, stateWith(0).hashCode);
      expect(stateWith(0), isNot(stateWith(null)));
      expect(stateWith(0), isNot(stateWith(1)));
    });

    test('конец отдыха сбрасывает курсор начала ротации', () {
      final engine = restingEngine();
      engine.finishRest(_at(9, 26));

      expect(engine.document().day!.restExerciseStartIndex, isNull);
    });
  });

  group('порт хранения', () {
    test('фейковый порт возвращает записанный документ', () async {
      final store = FakeStore();
      expect(await store.read(), isNull);

      final document = _sampleDocument().toJsonString();
      await store.write(document);

      expect(await store.read(), document);
      expect(store.writes, 1);
      expect(
        PersistedDocument.fromJsonString((await store.read())!).journal,
        _sampleDocument().journal,
      );
    });
  });

  group('журнал событий', () {
    test('в журнале есть все события рабочего дня, отдыха и обеда', () {
      final engine = WorkDayEngine(
        settings: RhythmSettings(
          shortRestInterval: const Duration(minutes: 25),
          longRestInterval: const Duration(minutes: 50),
        ),
      );
      engine.startWorkDay(_at(9));
      engine.snapshot(_at(9, 25));
      engine.postponeRest(_at(9, 25));
      engine.startRest(_at(9, 30));
      engine.finishRest(_at(9, 32));
      engine.pause(_at(9, 40));
      engine.resume(_at(9, 45));
      engine.snapshot(_at(10, 15));
      engine.skipRest(_at(10, 15));
      engine.startMeal(_at(11));
      engine.finishRest(_at(11, 30));
      engine.updateSettings(
        _at(11, 35),
        RhythmSettings(
          shortRestInterval: const Duration(minutes: 30),
          longRestInterval: const Duration(minutes: 60),
        ),
      );
      engine.finishWorkDay(_at(12));
      engine.recordExport(_at(12, 5));
      // Импорт собственного документа заменяет настройки и журнал теми же
      // данными и дописывает событие импорта: так в журнале оказываются все
      // виды событий, включая перенос.
      engine.applyImportedDocument(_at(12, 10), engine.document());

      final events = engine.document().journal;
      final types = events.map((event) => event.type).toSet();
      expect(types, WorkDayEventType.values.toSet());

      for (final event in events) {
        expect(event.at, isNotNull);
      }
      for (final event in events.where(
        (event) =>
            event.type != WorkDayEventType.workDayStarted &&
            event.type != WorkDayEventType.workDayPaused &&
            event.type != WorkDayEventType.workDayResumed &&
            event.type != WorkDayEventType.workDayFinished &&
            event.type != WorkDayEventType.settingsChanged &&
            event.type != WorkDayEventType.dataExported &&
            event.type != WorkDayEventType.dataImported,
      )) {
        expect(event.restKind, isNotNull, reason: '${event.type}');
        expect(event.plannedDuration, isNotNull, reason: '${event.type}');
      }
      final finished = events
          .where((event) => event.type == WorkDayEventType.restFinished)
          .first;
      expect(finished.restFinishReason, RestFinishReason.early);
      expect(finished.actualDuration, const Duration(minutes: 2));
      final dayFinished = events.singleWhere(
        (event) => event.type == WorkDayEventType.workDayFinished,
      );
      expect(dayFinished.finishReason, WorkDayFinishReason.manual);
    });
  });
}
