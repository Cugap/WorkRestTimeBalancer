import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';

DateTime _at(int hour, [int minute = 0, int second = 0]) =>
    DateTime(2026, 3, 4, hour, minute, second);

/// Настройки с включённым строгим режимом и ритмом по умолчанию.
const RhythmSettings _strict = RhythmSettings(strictMode: true);

WorkDayEngine _strictEngine() => WorkDayEngine(settings: _strict);

/// Движок, в котором короткие отдыхи не мешают проверять длинный.
WorkDayEngine _longOnlyStrictEngine() => WorkDayEngine(
  settings: _strict.copyWith(shortRestInterval: const Duration(hours: 12)),
);

/// Движок, в котором повторяющиеся отдыхи не мешают проверять обед.
WorkDayEngine _mealOnlyStrictEngine() => WorkDayEngine(
  settings: _strict.copyWith(
    shortRestInterval: const Duration(hours: 12),
    longRestInterval: const Duration(hours: 12),
  ),
);

/// День начат в 9:00, короткий отдых предложен в 9:25.
WorkDayEngine _offeredShortRest() => _strictEngine()
  ..startWorkDay(_at(9))
  ..snapshot(_at(9, 25));

RestReminder _short(DateTime at) =>
    RestReminder.planned(at: at, kind: RestKind.short, settings: _strict);

/// Суммарная длительность плана: ротация покрывает ею отдых.
Duration _covered(List<Exercise> exercises) =>
    exercises.fold(Duration.zero, (sum, exercise) => sum + exercise.duration);

/// Дать движку передать раскладку и снятие в порт: записи идут цепочкой
/// микротасок, поэтому достаточно опустошить очередь.
Future<void> _planApplied() => Future<void>.delayed(Duration.zero);

/// Порт, который запоминает ровно то, что ядро ему передало.
final class RecordingReminderPort implements RestReminderPort {
  final List<RestReminder> planned = <RestReminder>[];
  final List<RestReminder> dismissed = <RestReminder>[];

  /// Напоминание, которое последняя отмена попросила сохранить.
  RestReminder? lastKept;
  int cancelAllCalls = 0;

  @override
  Future<void> cancelAll({RestReminder? keep}) async {
    cancelAllCalls++;
    lastKept = keep;
    planned.clear();
  }

  @override
  Future<void> dismiss(RestReminder reminder) async => dismissed.add(reminder);

  @override
  Future<void> schedule(RestReminder reminder) async {
    planned.add(reminder);
  }
}

void main() {
  test('strictGrace — 15 секунд и не настраивается', () {
    expect(strictGrace, const Duration(seconds: 15));
  });

  group('автостарт по видам отдыха', () {
    test('короткий отдых начинается сам через 15 секунд', () {
      final engine = WorkDayEngine(settings: _strict)..startWorkDay(_at(9));

      final offered = engine.snapshot(_at(9, 25));
      expect(offered.phase, WorkDayPhase.restOffered);
      expect(offered.untilAutoStart, strictGrace);
      expect(offered.untilAutoStart, const Duration(seconds: 15));

      final beforeDeadline = engine.snapshot(_at(9, 25, 14));
      expect(beforeDeadline.phase, WorkDayPhase.restOffered);
      expect(beforeDeadline.untilAutoStart, const Duration(seconds: 1));

      final started = engine.snapshot(_at(9, 25, 15));

      expect(started.phase, WorkDayPhase.resting);
      expect(started.restKind, RestKind.short);
      expect(started.untilAutoStart, isNull);
      expect(started.remainingRest, const Duration(minutes: 3));
      expect(started.currentExercise, started.exercises.first);
      expect(
        _covered(started.exercises),
        greaterThanOrEqualTo(const Duration(minutes: 3)),
      );
      expect(
        started.events.last,
        WorkDayEvent.restStarted(
          _at(9, 25, 15),
          RestKind.short,
          plannedDuration: const Duration(minutes: 3),
          restStartCause: RestStartCause.strict,
        ),
      );
    });

    test('длинный отдых начинается сам через 15 секунд', () {
      final engine = _longOnlyStrictEngine()..startWorkDay(_at(9));

      final offered = engine.snapshot(_at(10, 30));
      expect(offered.phase, WorkDayPhase.restOffered);
      expect(offered.restKind, RestKind.long);
      expect(offered.untilAutoStart, strictGrace);

      final started = engine.snapshot(_at(10, 30, 15));

      expect(started.phase, WorkDayPhase.resting);
      expect(started.restKind, RestKind.long);
      expect(started.restDuration, const Duration(minutes: 10));
      expect(started.remainingRest, const Duration(minutes: 10));
      expect(started.exercises.length, greaterThan(2));
      expect(
        _covered(started.exercises),
        greaterThanOrEqualTo(const Duration(minutes: 10)),
      );
      expect(
        started.events.last,
        WorkDayEvent.restStarted(
          _at(10, 30, 15),
          RestKind.long,
          plannedDuration: const Duration(minutes: 10),
          restStartCause: RestStartCause.strict,
        ),
      );
    });

    test('обед начинается сам через 15 секунд и считается состоявшимся', () {
      final engine = _mealOnlyStrictEngine()..startWorkDay(_at(9));

      final offered = engine.snapshot(_at(13));
      expect(offered.phase, WorkDayPhase.restOffered);
      expect(offered.restKind, RestKind.meal);
      expect(offered.untilAutoStart, strictGrace);

      final started = engine.snapshot(_at(13, 0, 15));

      expect(started.phase, WorkDayPhase.resting);
      expect(started.restKind, RestKind.meal);
      expect(started.restDuration, const Duration(minutes: 60));
      expect(started.remainingRest, const Duration(minutes: 60));
      expect(started.exercises.length, greaterThan(3));
      expect(
        _covered(started.exercises),
        greaterThanOrEqualTo(const Duration(minutes: 5)),
      );
      expect(
        started.events.last,
        WorkDayEvent.restStarted(
          _at(13, 0, 15),
          RestKind.meal,
          plannedDuration: const Duration(minutes: 60),
          restStartCause: RestStartCause.strict,
        ),
      );

      // Обед состоялся по обычным правилам: повторно он не предлагается и не
      // начинается вручную.
      engine.finishRest(_at(13, 0, 15));
      final afterMeal = engine.snapshot(_at(13, 0, 20));
      expect(afterMeal.phase, WorkDayPhase.running);
      expect(
        (engine.startMeal(_at(13, 0, 20)) as WorkDayCommandRejected).reason,
        RejectionReason.mealAlreadyTaken,
      );
    });
  });

  group('отмена автостарта', () {
    test('ручной старт до дедлайна отменяет автостарт', () {
      final engine = _offeredShortRest();

      expect(engine.startRest(_at(9, 25, 10)), isA<WorkDayCommandAccepted>());
      final started = engine.snapshot(_at(9, 25, 10));

      expect(started.phase, WorkDayPhase.resting);
      expect(started.untilAutoStart, isNull);
      expect(started.events.last.restStartCause, RestStartCause.manual);

      // Старый дедлайн прошёл, но отдых уже идёт вручную.
      final afterDeadline = engine.snapshot(_at(9, 25, 20));
      expect(afterDeadline.phase, WorkDayPhase.resting);
      expect(
        afterDeadline.events.where(
          (event) => event.restStartCause == RestStartCause.strict,
        ),
        isEmpty,
      );
    });

    test(
      'отложение отменяет автостарт, следующее предложение снова ждёт 15с',
      () {
        final engine = _offeredShortRest();

        expect(
          engine.postponeRest(_at(9, 25, 10)),
          isA<WorkDayCommandAccepted>(),
        );
        final postponed = engine.snapshot(_at(9, 25, 10));

        expect(postponed.phase, WorkDayPhase.running);
        expect(postponed.untilAutoStart, isNull);
        expect(engine.snapshot(_at(9, 25, 20)).phase, WorkDayPhase.running);

        final offeredAgain = engine.snapshot(_at(9, 30, 10));
        expect(offeredAgain.phase, WorkDayPhase.restOffered);
        expect(offeredAgain.untilAutoStart, strictGrace);

        final started = engine.snapshot(_at(9, 30, 25));
        expect(started.phase, WorkDayPhase.resting);
        expect(started.events.last.restStartCause, RestStartCause.strict);
      },
    );

    test('пропуск отменяет автостарт', () {
      final engine = _offeredShortRest();

      expect(engine.skipRest(_at(9, 25, 10)), isA<WorkDayCommandAccepted>());
      final skipped = engine.snapshot(_at(9, 25, 10));

      expect(skipped.phase, WorkDayPhase.running);
      expect(skipped.untilAutoStart, isNull);
      expect(engine.snapshot(_at(9, 25, 20)).phase, WorkDayPhase.running);
      expect(
        skipped.events.where(
          (event) => event.restStartCause == RestStartCause.strict,
        ),
        isEmpty,
      );
    });

    test('после двух отложений третье предложение всё равно стартует само', () {
      final engine = _offeredShortRest();

      expect(
        engine.postponeRest(_at(9, 25, 10)),
        isA<WorkDayCommandAccepted>(),
      );
      final secondOffer = engine.snapshot(_at(9, 30, 10));
      expect(secondOffer.phase, WorkDayPhase.restOffered);
      expect(
        engine.postponeRest(_at(9, 30, 10)),
        isA<WorkDayCommandAccepted>(),
      );

      final thirdOffer = engine.snapshot(_at(9, 35, 10));
      expect(thirdOffer.phase, WorkDayPhase.restOffered);
      expect(thirdOffer.remainingPostponements, 0);
      expect(thirdOffer.untilAutoStart, strictGrace);

      final started = engine.snapshot(_at(9, 35, 25));

      expect(started.phase, WorkDayPhase.resting);
      expect(started.remainingPostponements, 2);
      expect(
        started.events.where(
          (event) => event.type == WorkDayEventType.restPostponed,
        ),
        hasLength(2),
      );
      expect(
        started.events.last,
        WorkDayEvent.restStarted(
          _at(9, 35, 25),
          RestKind.short,
          plannedDuration: const Duration(minutes: 3),
          restStartCause: RestStartCause.strict,
        ),
      );
    });

    test(
      'пауза приостанавливает отсчёт, возобновление даёт новые 15 секунд',
      () {
        final engine = _offeredShortRest();

        final beforePause = engine.snapshot(_at(9, 25, 5));
        expect(beforePause.untilAutoStart, const Duration(seconds: 10));

        expect(engine.pause(_at(9, 25, 10)), isA<WorkDayCommandAccepted>());
        final paused = engine.snapshot(_at(9, 26));

        expect(paused.phase, WorkDayPhase.paused);
        expect(paused.untilAutoStart, isNull);
        expect(paused.restKind, RestKind.short);
        expect(
          paused.events.where(
            (event) => event.restStartCause == RestStartCause.strict,
          ),
          isEmpty,
        );

        expect(engine.resume(_at(9, 26)), isA<WorkDayCommandAccepted>());
        final resumed = engine.snapshot(_at(9, 26));

        expect(resumed.phase, WorkDayPhase.restOffered);
        expect(resumed.untilAutoStart, strictGrace);

        expect(
          engine.snapshot(_at(9, 26, 14)).untilAutoStart,
          const Duration(seconds: 1),
        );
        expect(engine.snapshot(_at(9, 26, 15)).phase, WorkDayPhase.resting);
      },
    );

    test('завершение рабочего дня отменяет автостарт', () {
      final engine = _offeredShortRest();

      expect(
        engine.finishWorkDay(_at(9, 25, 10)),
        isA<WorkDayCommandAccepted>(),
      );
      final finished = engine.snapshot(_at(9, 25, 30));

      expect(finished.phase, WorkDayPhase.finished);
      expect(finished.untilAutoStart, isNull);
      expect(
        finished.events.where(
          (event) => event.restStartCause == RestStartCause.strict,
        ),
        isEmpty,
      );
    });

    test('конец рабочего окна отменяет автостарт и закрывает день', () {
      // Отдых предложен в 9:29:50, а окно кончается в 9:30: дедлайн автостарта
      // ещё не наступил, и конец окна должен победить.
      final engine = WorkDayEngine(
        settings: _strict.copyWith(
          workEnd: const ClockTime(9, 30),
          shortRestInterval: const Duration(minutes: 29, seconds: 50),
          longRestInterval: const Duration(hours: 12),
        ),
      )..startWorkDay(_at(9));

      final offered = engine.snapshot(_at(9, 29, 50));
      expect(offered.phase, WorkDayPhase.restOffered);
      expect(offered.untilAutoStart, strictGrace);

      final closed = engine.snapshot(_at(9, 30));

      expect(closed.phase, WorkDayPhase.finished);
      expect(closed.finishedAt, _at(9, 30));
      expect(closed.untilAutoStart, isNull);
      expect(
        closed.events.where(
          (event) => event.restStartCause == RestStartCause.strict,
        ),
        isEmpty,
      );
      expect(
        closed.events.where(
          (event) => event.type == WorkDayEventType.workDayFinished,
        ),
        [
          WorkDayEvent.finished(
            _at(9, 30),
            WorkDayFinishReason.workWindowEnded,
          ),
        ],
      );
    });

    test('команда после дедлайна застаёт уже начавшийся отдых', () {
      final engine = _offeredShortRest();

      // Синхронизация перед командой сама начинает отдых; отложить идущий
      // отдых уже нельзя.
      final result = engine.postponeRest(_at(9, 25, 15));

      expect(
        (result as WorkDayCommandRejected).reason,
        RejectionReason.restInProgress,
      );
      final snapshot = engine.snapshot(_at(9, 25, 15));
      expect(snapshot.phase, WorkDayPhase.resting);
      expect(snapshot.events.last.restStartCause, RestStartCause.strict);
    });
  });

  group('включение и выключение строгого режима', () {
    test('выключенный строгий режим не начинает отдых', () {
      final engine = WorkDayEngine()..startWorkDay(_at(9));
      expect(engine.snapshot(_at(9, 25)).phase, WorkDayPhase.restOffered);

      final later = engine.snapshot(_at(9, 40));

      expect(later.phase, WorkDayPhase.restOffered);
      expect(later.untilAutoStart, isNull);
      expect(
        later.events.where(
          (event) => event.restStartCause == RestStartCause.strict,
        ),
        isEmpty,
      );
    });

    test('строгий режим без включённых напоминаний не действует', () {
      final engine = WorkDayEngine(
        settings: _strict.copyWith(notificationsEnabled: false),
      )..startWorkDay(_at(9));
      expect(engine.snapshot(_at(9, 25)).phase, WorkDayPhase.restOffered);

      final later = engine.snapshot(_at(9, 40));

      expect(later.phase, WorkDayPhase.restOffered);
      expect(later.untilAutoStart, isNull);
      expect(
        later.events.where(
          (event) => event.restStartCause == RestStartCause.strict,
        ),
        isEmpty,
      );
    });

    test(
      'включение режима при ожидающем предложении даёт полные 15 секунд',
      () {
        final engine = WorkDayEngine()..startWorkDay(_at(9));
        engine.snapshot(_at(9, 25));
        expect(engine.snapshot(_at(9, 25, 30)).phase, WorkDayPhase.restOffered);

        expect(
          engine.updateSettings(_at(9, 25, 30), _strict),
          isA<WorkDayCommandAccepted>(),
        );
        final enabled = engine.snapshot(_at(9, 25, 30));

        expect(enabled.settings.strictModeActive, isTrue);
        expect(enabled.phase, WorkDayPhase.restOffered);
        expect(enabled.untilAutoStart, strictGrace);

        expect(
          engine.snapshot(_at(9, 25, 44)).untilAutoStart,
          const Duration(seconds: 1),
        );
        expect(engine.snapshot(_at(9, 25, 45)).phase, WorkDayPhase.resting);
      },
    );

    test('импорт, включающий режим, тоже даёт полные 15 секунд', () {
      final engine = WorkDayEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(9, 25));

      final current = engine.document();
      final imported = current.withSettingsAndJournal(_strict, current.journal);
      expect(
        engine.applyImportedDocument(_at(9, 25, 30), imported),
        isA<WorkDayCommandAccepted>(),
      );

      final enabled = engine.snapshot(_at(9, 25, 30));
      expect(enabled.phase, WorkDayPhase.restOffered);
      expect(enabled.untilAutoStart, strictGrace);

      expect(engine.snapshot(_at(9, 25, 45)).phase, WorkDayPhase.resting);
      expect(
        engine.snapshot(_at(9, 25, 45)).events.last.restStartCause,
        RestStartCause.strict,
      );
    });

    test('выключение режима отменяет автостарт, но оставляет предложение', () {
      final engine = _offeredShortRest();
      expect(
        engine.snapshot(_at(9, 25, 10)).untilAutoStart,
        const Duration(seconds: 5),
      );

      expect(
        engine.updateSettings(_at(9, 25, 10), RhythmSettings.defaults),
        isA<WorkDayCommandAccepted>(),
      );

      final disabled = engine.snapshot(_at(9, 25, 10));
      expect(disabled.settings.strictModeActive, isFalse);
      expect(disabled.phase, WorkDayPhase.restOffered);
      expect(disabled.untilAutoStart, isNull);

      final afterOldDeadline = engine.snapshot(_at(9, 25, 30));
      expect(afterOldDeadline.phase, WorkDayPhase.restOffered);
      expect(
        afterOldDeadline.events.where(
          (event) => event.restStartCause == RestStartCause.strict,
        ),
        isEmpty,
      );
    });

    test('выключение режима во время отдыха не обрывает отдых', () {
      final engine = _offeredShortRest();
      expect(engine.snapshot(_at(9, 25, 15)).phase, WorkDayPhase.resting);

      expect(
        engine.updateSettings(_at(9, 25, 20), RhythmSettings.defaults),
        isA<WorkDayCommandAccepted>(),
      );
      final duringRest = engine.snapshot(_at(9, 25, 20));

      expect(duringRest.phase, WorkDayPhase.resting);
      expect(duringRest.restKind, RestKind.short);
      expect(duringRest.remainingRest, const Duration(minutes: 2, seconds: 55));
      expect(duringRest.untilAutoStart, isNull);
      expect(duringRest.events.last.type, WorkDayEventType.settingsChanged);

      final afterRest = engine.snapshot(_at(9, 28, 15));
      expect(afterRest.phase, WorkDayPhase.running);
      expect(
        afterRest.lastRestFinished?.restFinishReason,
        RestFinishReason.natural,
      );
    });

    test('другие изменения настроек не сбрасывают отсчёт автостарта', () {
      final engine = _offeredShortRest();
      expect(
        engine.snapshot(_at(9, 25, 5)).untilAutoStart,
        const Duration(seconds: 10),
      );

      expect(
        engine.updateSettings(
          _at(9, 25, 5),
          _strict.copyWith(shortRestDuration: const Duration(minutes: 5)),
        ),
        isA<WorkDayCommandAccepted>(),
      );
      final updated = engine.snapshot(_at(9, 25, 5));

      expect(updated.untilAutoStart, const Duration(seconds: 10));
      expect(engine.snapshot(_at(9, 25, 15)).phase, WorkDayPhase.resting);
    });
  });

  group('восстановление и разрывы наблюдений', () {
    PersistedDocument roundTrip(PersistedDocument document) =>
        PersistedDocument.fromJsonString(document.toJsonString());

    test(
      'после восстановления ожидающее предложение получает свежие 15 секунд',
      () {
        final engine = _offeredShortRest();
        engine.snapshot(_at(9, 25, 5));
        final restored = WorkDayEngine.restore(roundTrip(engine.document()));

        final snapshot = restored.snapshot(_at(9, 27));

        expect(snapshot.phase, WorkDayPhase.restOffered);
        expect(snapshot.restKind, RestKind.short);
        expect(snapshot.untilAutoStart, strictGrace);
        expect(
          snapshot.events.where(
            (event) => event.restStartCause == RestStartCause.strict,
          ),
          isEmpty,
        );

        final started = restored.snapshot(_at(9, 27, 15));
        expect(started.phase, WorkDayPhase.resting);
        expect(started.events.last.restStartCause, RestStartCause.strict);
      },
    );

    test(
      'автостарт после восстановления снимает показанное напоминание',
      () async {
        final first = _offeredShortRest();
        first.snapshot(_at(9, 25, 5));

        final port = RecordingReminderPort();
        final restored = WorkDayEngine.restore(
          roundTrip(first.document()),
          reminders: port,
        );

        // Первый снимок восстанавливает объект показанного напоминания.
        expect(restored.snapshot(_at(9, 27)).untilAutoStart, strictGrace);
        expect(port.dismissed, isEmpty);

        expect(restored.snapshot(_at(9, 27, 15)).phase, WorkDayPhase.resting);
        await _planApplied();

        expect(port.dismissed, [_short(_at(9, 25))]);
      },
    );

    test('разрыв наблюдений больше 15 секунд начинает отсчёт заново', () {
      final engine = _offeredShortRest();

      // Между наблюдениями прошло 15 минут: приложение было заморожено, и
      // отсчёт не шёл. Отдых не стартует мгновенно.
      final afterGap = engine.snapshot(_at(9, 40));

      expect(afterGap.phase, WorkDayPhase.restOffered);
      expect(afterGap.untilAutoStart, strictGrace);

      final started = engine.snapshot(_at(9, 40, 15));
      expect(started.phase, WorkDayPhase.resting);
      expect(started.events.last.restStartCause, RestStartCause.strict);
    });

    test('разрыв ровно 15 секунд не начинает отсчёт заново', () {
      final engine = _offeredShortRest();

      final started = engine.snapshot(_at(9, 25, 15));

      expect(started.phase, WorkDayPhase.resting);
      expect(
        started.events.last,
        WorkDayEvent.restStarted(
          _at(9, 25, 15),
          RestKind.short,
          plannedDuration: const Duration(minutes: 3),
          restStartCause: RestStartCause.strict,
        ),
      );
    });

    test('разрыв меньше 15 секунд продолжает отсчёт', () {
      final engine = _offeredShortRest();

      expect(
        engine.snapshot(_at(9, 25, 14)).untilAutoStart,
        const Duration(seconds: 1),
      );
      expect(engine.snapshot(_at(9, 25, 15)).phase, WorkDayPhase.resting);
    });

    test('предложение, созданное догоном, тоже получает 15 секунд', () {
      final first = _strictEngine()..startWorkDay(_at(9));
      final restored = WorkDayEngine.restore(roundTrip(first.document()));

      // За закрытие пропущены точки 9:25, 9:50 и 10:15. Догон показывает
      // ровно один текущий отдых, и его отсчёт начинается с появления.
      final caughtUp = restored.snapshot(_at(10, 20));

      expect(caughtUp.phase, WorkDayPhase.restOffered);
      expect(caughtUp.untilAutoStart, strictGrace);
      expect(
        caughtUp.events.where(
          (event) => event.type == WorkDayEventType.restOffered,
        ),
        hasLength(1),
        reason:
            '9:25, 9:50 и 10:15 стали пропусками, 10:20 — единственным '
            'текущим предложением',
      );
      expect(
        caughtUp.events.where(
          (event) => event.type == WorkDayEventType.restSkipped,
        ),
        hasLength(3),
      );

      expect(restored.snapshot(_at(10, 20, 15)).phase, WorkDayPhase.resting);
    });
  });

  group('untilAutoStart', () {
    test('убывает от 15 секунд и пропадает вне предложения', () {
      final engine = _strictEngine()..startWorkDay(_at(9));

      expect(engine.snapshot(_at(9, 20)).untilAutoStart, isNull);
      expect(engine.snapshot(_at(9, 25)).untilAutoStart, strictGrace);
      expect(
        engine.snapshot(_at(9, 25, 5)).untilAutoStart,
        const Duration(seconds: 10),
      );
      expect(
        engine.snapshot(_at(9, 25, 10)).untilAutoStart,
        const Duration(seconds: 5),
      );

      final started = engine.snapshot(_at(9, 25, 15));
      expect(started.untilAutoStart, isNull);

      final finished = engine.snapshot(_at(9, 28, 15));
      expect(finished.phase, WorkDayPhase.running);
      expect(finished.untilAutoStart, isNull);
    });

    test('на паузе и при выключенном режиме отсутствует', () {
      final strictEngine = _offeredShortRest();
      strictEngine.pause(_at(9, 25, 10));
      expect(strictEngine.snapshot(_at(9, 25, 10)).untilAutoStart, isNull);

      final normalEngine = WorkDayEngine()..startWorkDay(_at(9));
      expect(normalEngine.snapshot(_at(9, 25)).untilAutoStart, isNull);
    });
  });

  group('журнал и напоминания при автостарте', () {
    test(
      'автостарт пишет причину strict и обновляет раскладку порта',
      () async {
        final port = RecordingReminderPort();
        final engine = WorkDayEngine(settings: _strict, reminders: port);
        engine.startWorkDay(_at(9));
        await _planApplied();
        engine.snapshot(_at(9, 25));
        await _planApplied();

        expect(port.dismissed, isEmpty);
        // Действующий строгий режим не отменяет будильник предложения: тик
        // мог заметить его, когда приложение не показывает экран.
        expect(port.lastKept, _short(_at(9, 25)));

        final started = engine.snapshot(_at(9, 25, 15));
        await _planApplied();

        expect(started.phase, WorkDayPhase.resting);
        expect(started.events.last.restStartCause, RestStartCause.strict);
        expect(port.dismissed, [_short(_at(9, 25))]);
        // Автостарт снимает напоминание, как ручной ответ: после него
        // сохранять в раскладке больше нечего.
        expect(port.lastKept, isNull);
        // Раскладка идущего отдыха начинается от его конца, а не от старой
        // точки предложения.
        expect(port.planned.first, _short(_at(9, 53, 15)));
        expect(port.planned, isNot(contains(_short(_at(9, 25)))));
      },
    );

    test(
      'после восстановления снимается то же напоминание, что было предложено',
      () async {
        final first = _offeredShortRest();
        first.snapshot(_at(9, 25, 5));

        final port = RecordingReminderPort();
        final restored = WorkDayEngine.restore(
          first.document(),
          reminders: port,
        );
        restored.snapshot(_at(9, 27));
        restored.snapshot(_at(9, 27, 15));
        await _planApplied();

        expect(port.dismissed, [
          RestReminder(
            at: _at(9, 25),
            kind: RestKind.short,
            duration: const Duration(minutes: 3),
            playSound: true,
          ),
        ]);
      },
    );
  });
}
