import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';

/// Движок с коротким ритмом и рабочим окном на все сутки: тесты набора
/// упражнений проходят много отдыхов и не должны упираться в конец окна.
WorkDayEngine _engine() => WorkDayEngine(
  settings: RhythmSettings(
    workStart: const ClockTime(0, 0),
    workEnd: const ClockTime(23, 59),
    shortRestInterval: const Duration(minutes: 1),
    shortRestDuration: const Duration(seconds: 20),
    longRestInterval: const Duration(hours: 12),
  ),
);

/// Суммарная длительность плана: ротация должна покрыть ею свою границу.
Duration _covered(List<Exercise> exercises) =>
    exercises.fold(Duration.zero, (sum, exercise) => sum + exercise.duration);

void main() {
  group('набор упражнений', () {
    test('набор поставляется с приложением: 40–80 упражнений', () {
      expect(exerciseCatalog.length, inInclusiveRange(40, 80));
    });

    test('в каждой категории ровно 20 упражнений', () {
      for (final category in ExerciseCategory.values) {
        final count = exerciseCatalog
            .where((exercise) => exercise.category == category)
            .length;

        expect(count, 20, reason: 'категория ${category.name}');
      }
    });

    test('id упражнения начинается с имени его категории', () {
      for (final exercise in exerciseCatalog) {
        expect(
          exercise.id,
          startsWith('${exercise.category.name}-'),
          reason: exercise.id,
        );
      }
    });

    test('соседние упражнения из разных категорий, включая замыкание', () {
      for (var i = 0; i < exerciseCatalog.length; i++) {
        final current = exerciseCatalog[i];
        final next = exerciseCatalog[(i + 1) % exerciseCatalog.length];

        expect(
          next.category,
          isNot(current.category),
          reason: '${current.id} → ${next.id}',
        );
      }
    });

    test('у упражнения есть название, описание, длительность и категория', () {
      for (final exercise in exerciseCatalog) {
        expect(exercise.id, isNotEmpty);
        expect(exercise.name.trim(), isNotEmpty);
        expect(exercise.description.trim(), isNotEmpty);
        expect(exercise.duration, greaterThan(Duration.zero));
      }
    });

    test('в наборе есть упражнения всех трёх категорий', () {
      final categories = exerciseCatalog
          .map((exercise) => exercise.category)
          .toSet();

      expect(categories, ExerciseCategory.values.toSet());
    });

    test('идентификаторы упражнений уникальны', () {
      final ids = exerciseCatalog.map((exercise) => exercise.id).toSet();

      expect(ids, hasLength(exerciseCatalog.length));
    });
  });

  group('план упражнений короткого отдыха', () {
    test('план покрывает весь короткий отдых и начинается с курсора', () {
      final engine = _engine();
      var now = DateTime(2026, 3, 4);
      engine.startWorkDay(now);
      now = now.add(const Duration(minutes: 1));
      engine.snapshot(now);
      engine.startRest(now);

      final snapshot = engine.snapshot(now);

      expect(snapshot.phase, WorkDayPhase.resting);
      expect(snapshot.exercises, isNotEmpty);
      expect(snapshot.exercises.first, exerciseCatalog.first);
      expect(
        _covered(snapshot.exercises),
        greaterThanOrEqualTo(const Duration(seconds: 20)),
      );
      expect(snapshot.currentExercise, exerciseCatalog.first);
      // Первое упражнение длиннее 20-секундного отдыха: остаток обрезан его
      // концом, а не полной длительностью упражнения.
      expect(snapshot.remainingExercise, const Duration(seconds: 20));
    });

    test('текущее упражнение меняется по истечении его длительности', () {
      // Короткий отдых 90 секунд: первые три упражнения набора идут по 30.
      final engine = WorkDayEngine(
        settings: RhythmSettings(
          shortRestInterval: const Duration(minutes: 1),
          shortRestDuration: const Duration(seconds: 90),
          longRestInterval: const Duration(hours: 12),
        ),
      );
      var now = DateTime(2026, 3, 4, 9);
      engine.startWorkDay(now);
      now = now.add(const Duration(minutes: 1));
      engine.snapshot(now);
      engine.startRest(now);

      final started = engine.snapshot(now);
      expect(started.currentExercise, exerciseCatalog[0]);
      expect(started.remainingExercise, const Duration(seconds: 30));
      expect(started.nextExercise, exerciseCatalog[1]);

      final afterFirst = engine.snapshot(now.add(const Duration(seconds: 30)));
      expect(afterFirst.currentExercise, exerciseCatalog[1]);
      expect(afterFirst.remainingExercise, const Duration(seconds: 30));
      expect(afterFirst.nextExercise, exerciseCatalog[2]);
      expect(afterFirst.exercises, hasLength(3));

      final afterSecond = engine.snapshot(now.add(const Duration(seconds: 60)));
      expect(afterSecond.currentExercise, exerciseCatalog[2]);
      expect(afterSecond.remainingExercise, const Duration(seconds: 30));
      expect(afterSecond.nextExercise, isNull);
    });

    test('вне отдыха упражнений и ротации нет', () {
      final engine = _engine();
      var now = DateTime(2026, 3, 4);
      engine.startWorkDay(now);

      final notStarted = engine.snapshot(now);
      expect(notStarted.exercises, isEmpty);
      expect(notStarted.currentExercise, isNull);
      expect(notStarted.remainingExercise, isNull);
      expect(notStarted.nextExercise, isNull);

      now = now.add(const Duration(minutes: 1));
      final offered = engine.snapshot(now);
      expect(offered.phase, WorkDayPhase.restOffered);
      expect(offered.exercises, isEmpty);

      engine.startRest(now);
      engine.finishRest(now);

      final afterRest = engine.snapshot(now);
      expect(afterRest.phase, WorkDayPhase.running);
      expect(afterRest.exercises, isEmpty);
      expect(afterRest.currentExercise, isNull);
    });

    test('естественный конец отдыха сдвигает курсор за план', () {
      final engine = _engine();
      var now = DateTime(2026, 3, 4);
      engine.startWorkDay(now);

      final shown = <Exercise>[];
      for (var i = 0; i < 3; i++) {
        now = now.add(const Duration(minutes: 1));
        engine.snapshot(now);
        engine.startRest(now);
        shown.add(engine.snapshot(now).currentExercise!);
        now = now.add(const Duration(seconds: 20));
        expect(engine.snapshot(now).phase, WorkDayPhase.running);
      }

      expect(shown, exerciseCatalog.take(3));
    });

    test('после конца набора круг начинается заново', () {
      final engine = _engine();
      var now = DateTime(2026, 3, 4);
      engine.startWorkDay(now);

      final shown = <Exercise>[];
      for (var i = 0; i <= exerciseCatalog.length; i++) {
        now = now.add(const Duration(minutes: 1));
        engine.snapshot(now);
        engine.startRest(now);
        shown.add(engine.snapshot(now).currentExercise!);
        now = now.add(const Duration(seconds: 20));
        engine.snapshot(now);
      }

      expect(shown.sublist(0, exerciseCatalog.length), exerciseCatalog);
      expect(shown.last, exerciseCatalog.first);
    });

    test('упражнение не повторяет упражнение предыдущего отдыха', () {
      final engine = _engine();
      var now = DateTime(2026, 3, 4);
      engine.startWorkDay(now);

      Exercise nextExercise() {
        now = now.add(const Duration(minutes: 1));
        engine.snapshot(now);
        engine.startRest(now);
        final exercise = engine.snapshot(now).currentExercise!;
        now = now.add(const Duration(seconds: 20));
        engine.snapshot(now);
        return exercise;
      }

      Exercise? previous;
      for (var i = 0; i < exerciseCatalog.length; i++) {
        final exercise = nextExercise();
        expect(exercise, isNot(previous), reason: 'отдых $i повторил прошлое');
        previous = exercise;
      }
    });

    test('пропущенный отдых не расходует упражнение', () {
      final engine = _engine();
      var now = DateTime(2026, 3, 4);
      engine.startWorkDay(now);

      now = now.add(const Duration(minutes: 1));
      engine.snapshot(now);
      engine.skipRest(now);

      now = now.add(const Duration(minutes: 1));
      engine.snapshot(now);
      engine.startRest(now);

      expect(engine.snapshot(now).currentExercise, exerciseCatalog.first);
    });
  });
}
