import 'dart:convert';

import 'package:test/test.dart';
import 'package:work_rest_core/src/rest_kind_profile.dart';
import 'package:work_rest_core/work_rest_core.dart';

DateTime _at(int hour, [int minute = 0, int second = 0]) =>
    DateTime(2026, 3, 4, hour, minute, second);

/// Суммарная длительность плана: ротация покрывает ею свою границу.
Duration _covered(List<Exercise> exercises) =>
    exercises.fold(Duration.zero, (sum, exercise) => sum + exercise.duration);

/// Движок с коротким отдыхом заданной длительности и редкими другими
/// отдыхами: проще считать, какое упражнение показать следующим.
WorkDayEngine _shortEngine({
  Duration shortRestDuration = const Duration(seconds: 90),
}) => WorkDayEngine(
  settings: RhythmSettings(
    shortRestInterval: const Duration(minutes: 1),
    shortRestDuration: shortRestDuration,
    longRestInterval: const Duration(hours: 12),
  ),
);

/// Движок, в котором повторяющиеся отдыхи не мешают проверять обед.
WorkDayEngine _mealOnlyEngine() => WorkDayEngine(
  settings: const RhythmSettings(
    shortRestInterval: Duration(hours: 12),
    longRestInterval: Duration(hours: 12),
  ),
);

/// Начать день в 9:00 и дождаться короткого отдыха в 9:01.
DateTime _offerAndStartRest(WorkDayEngine engine) {
  final start = _at(9);
  engine.startWorkDay(start);
  engine.snapshot(_at(9, 1));
  expect(engine.startRest(_at(9, 1)), isA<WorkDayCommandAccepted>());
  return _at(9, 1);
}

void main() {
  group('курсор ротации', () {
    test('досрочное завершение оставляет курсор на первом непоказанном', () {
      final engine = _shortEngine();
      _offerAndStartRest(engine);

      // Через 40 секунд начались два первых упражнения по 30 секунд; третье
      // зритель ещё не видел.
      expect(engine.finishRest(_at(9, 1, 40)), isA<WorkDayCommandAccepted>());

      engine.snapshot(_at(9, 2, 40));
      expect(engine.startRest(_at(9, 2, 40)), isA<WorkDayCommandAccepted>());

      final next = engine.snapshot(_at(9, 2, 40));
      expect(next.currentExercise, exerciseCatalog[2]);
    });

    test('досрочное завершение сразу после старта не сдвигает курсор', () {
      final engine = _shortEngine();
      _offerAndStartRest(engine);

      // Ни одно упражнение ещё не началось: первым же и продолжим.
      expect(engine.finishRest(_at(9, 1)), isA<WorkDayCommandAccepted>());

      engine.snapshot(_at(9, 2));
      expect(engine.startRest(_at(9, 2)), isA<WorkDayCommandAccepted>());

      expect(engine.snapshot(_at(9, 2)).currentExercise, exerciseCatalog[0]);
    });

    test('естественное завершение уводит курсор за весь план', () {
      final engine = _shortEngine();
      _offerAndStartRest(engine);

      final afterRest = engine.snapshot(_at(9, 2, 30));
      expect(afterRest.phase, WorkDayPhase.running);

      engine.snapshot(_at(9, 3, 30));
      expect(engine.startRest(_at(9, 3, 30)), isA<WorkDayCommandAccepted>());

      // План 90 секунд — ровно первые три упражнения.
      expect(
        engine.snapshot(_at(9, 3, 30)).currentExercise,
        exerciseCatalog[3],
      );
    });

    test('завершение рабочего дня во время отдыха перематывает курсор', () {
      final engine = _shortEngine();
      _offerAndStartRest(engine);

      expect(
        engine.finishWorkDay(_at(9, 1, 40)),
        isA<WorkDayCommandAccepted>(),
      );

      final day = engine.document().day!;
      expect(day.phase, WorkDayPhase.finished);
      expect(day.restExerciseStartIndex, isNull);
      expect(day.nextExerciseIndex, 2);
    });

    test('конец рабочего окна во время отдыха уводит курсор за план', () {
      final engine = WorkDayEngine(
        settings: RhythmSettings(
          workStart: const ClockTime(9, 0),
          workEnd: const ClockTime(9, 10),
          shortRestInterval: const Duration(minutes: 5),
          shortRestDuration: const Duration(minutes: 10),
          longRestInterval: const Duration(hours: 12),
        ),
      )..startWorkDay(_at(9));

      engine.snapshot(_at(9, 5));
      expect(engine.startRest(_at(9, 5)), isA<WorkDayCommandAccepted>());
      final planLength = engine.snapshot(_at(9, 5)).exercises.length;

      final afterWindow = engine.snapshot(_at(9, 15));

      expect(afterWindow.phase, WorkDayPhase.finished);
      expect(afterWindow.finishedAt, _at(9, 10));
      final day = engine.document().day!;
      expect(day.nextExerciseIndex, planLength);
      expect(day.restExerciseStartIndex, isNull);
    });

    test(
      'старый документ без restExerciseStartIndex не перематывает курсор',
      () {
        final engine = _shortEngine();
        _offerAndStartRest(engine);
        expect(engine.document().day!.restExerciseStartIndex, 0);

        final json = engine.document().toJson();
        final day = json['day']! as Map<String, Object?>;
        day
          ..remove('restExerciseStartIndex')
          ..['nextExerciseIndex'] = 7;

        final restored = WorkDayEngine.restore(
          PersistedDocument.fromJsonString(jsonEncode(json)),
        );
        final duringRest = restored.snapshot(_at(9, 1, 40));

        // План сохранён, поэтому ротация показывает упражнение по времени.
        expect(duringRest.phase, WorkDayPhase.resting);
        expect(duringRest.currentExercise, exerciseCatalog[1]);
        expect(restored.document().day!.restExerciseStartIndex, isNull);

        expect(
          restored.finishRest(_at(9, 1, 40)),
          isA<WorkDayCommandAccepted>(),
        );

        expect(restored.document().day!.nextExerciseIndex, 7);
      },
    );
  });

  group('план фиксируется на момент начала', () {
    test('изменение настроек не переписывает идущую ротацию', () {
      final engine = _shortEngine();
      _offerAndStartRest(engine);
      final plan = engine.snapshot(_at(9, 1)).exercises;

      expect(
        engine.updateSettings(
          _at(9, 1, 30),
          RhythmSettings.defaults.copyWith(
            shortRestDuration: const Duration(minutes: 5),
          ),
        ),
        isA<WorkDayCommandAccepted>(),
      );

      final duringRest = engine.snapshot(_at(9, 1, 30));
      expect(duringRest.exercises, plan);
      expect(duringRest.remainingRest, const Duration(minutes: 1));
      expect(duringRest.currentExercise, exerciseCatalog[1]);

      // Отдых доигрывает прежние 90 секунд, несмотря на новые настройки.
      expect(engine.snapshot(_at(9, 2, 30)).phase, WorkDayPhase.running);
    });
  });

  group('обед и ротация', () {
    test('через 5 минут ротация заканчивается, а обед продолжается', () {
      final engine = _mealOnlyEngine()..startWorkDay(_at(9));
      expect(engine.startMeal(_at(9, 10)), isA<WorkDayCommandAccepted>());

      final plan = engine.snapshot(_at(9, 10)).exercises;
      expect(plan, isNotEmpty);
      expect(_covered(plan), greaterThanOrEqualTo(mealRotationDuration));

      final beforeEnd = engine.snapshot(_at(9, 14, 59));
      expect(beforeEnd.currentExercise, isNotNull);
      expect(beforeEnd.remainingExercise, const Duration(seconds: 1));

      final afterEnd = engine.snapshot(_at(9, 15));
      expect(afterEnd.phase, WorkDayPhase.resting);
      expect(afterEnd.currentExercise, isNull);
      expect(afterEnd.remainingExercise, isNull);
      expect(afterEnd.nextExercise, isNull);
      expect(afterEnd.remainingRest, const Duration(minutes: 55));
      expect(afterEnd.exercises, plan);
    });
  });

  group('производственный набор в ротации', () {
    test(
      'на длинном отдыхе по максимуму нет повторов и категории чередуются',
      () {
        final engine = WorkDayEngine(
          settings: const RhythmSettings(
            shortRestInterval: Duration(hours: 12),
            longRestDuration: Duration(minutes: 15),
          ),
        )..startWorkDay(_at(9));

        engine.snapshot(_at(10, 30));
        expect(engine.startRest(_at(10, 30)), isA<WorkDayCommandAccepted>());
        final exercises = engine.snapshot(_at(10, 30)).exercises;

        expect(
          _covered(exercises),
          greaterThanOrEqualTo(const Duration(minutes: 15)),
        );
        expect(exercises.length, lessThanOrEqualTo(45));
        expect(
          exercises.map((exercise) => exercise.id).toSet(),
          hasLength(exercises.length),
          reason: 'план не длиннее каталога, повторов нет',
        );
        for (var index = 1; index < exercises.length; index++) {
          expect(
            exercises[index].category,
            isNot(exercises[index - 1].category),
            reason: '${exercises[index - 1].id} → ${exercises[index].id}',
          );
        }
      },
    );

    test('на обеде первые 5 минут без повторов и с чередованием категорий', () {
      final engine = _mealOnlyEngine()..startWorkDay(_at(9));
      engine.startMeal(_at(9, 10));
      final exercises = engine.snapshot(_at(9, 10)).exercises;

      expect(
        exercises.map((exercise) => exercise.id).toSet(),
        hasLength(exercises.length),
      );
      for (var index = 1; index < exercises.length; index++) {
        expect(exercises[index].category, isNot(exercises[index - 1].category));
      }
    });
  });
}
