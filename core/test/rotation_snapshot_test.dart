import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';

DateTime _at(int hour, [int minute = 0, int second = 0]) =>
    DateTime(2026, 3, 4, hour, minute, second);

/// Набор с известными длительностями: длинный отдых берёт первые два
/// упражнения разных категорий.
const List<Exercise> _catalog = [
  Exercise(
    id: 'eyes-one',
    name: 'eyes-one',
    description: 'eyes-one',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-one',
    name: 'hands-one',
    description: 'hands-one',
    duration: Duration(seconds: 40),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-one',
    name: 'body-one',
    description: 'body-one',
    duration: Duration(seconds: 50),
    category: ExerciseCategory.body,
  ),
];

/// Движок, в котором короткие отдыхи не мешают проверять длинный.
WorkDayEngine _longOnlyEngine() => WorkDayEngine(
  settings: RhythmSettings(shortRestInterval: const Duration(hours: 12)),
  catalog: _catalog,
);

/// Движок, в котором длинные отдыхи не мешают проверять короткий.
WorkDayEngine _shortOnlyEngine() => WorkDayEngine(
  settings: RhythmSettings(longRestInterval: const Duration(hours: 12)),
  catalog: _catalog,
);

void main() {
  group('ротация в снимке', () {
    test('в начале длинного отдыха текущее — первое упражнение плана', () {
      final engine = _longOnlyEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(10, 30));
      engine.startRest(_at(10, 30));

      final snapshot = engine.snapshot(_at(10, 30));

      expect(snapshot.phase, WorkDayPhase.resting);
      expect(snapshot.exercises, hasLength(2));
      expect(snapshot.currentExercise, _catalog[0]);
      expect(snapshot.remainingExercise, const Duration(seconds: 30));
      expect(snapshot.nextExercise, _catalog[1]);
    });

    test('после длительности первого текущим становится второе', () {
      final engine = _longOnlyEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(10, 30));
      engine.startRest(_at(10, 30));

      final snapshot = engine.snapshot(_at(10, 30, 30));

      expect(snapshot.currentExercise, _catalog[1]);
      expect(snapshot.remainingExercise, const Duration(seconds: 40));
      expect(snapshot.nextExercise, isNull);
    });

    test('после последнего упражнения ротация закончилась, план сохранён', () {
      final engine = _longOnlyEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(10, 30));
      engine.startRest(_at(10, 30));

      final snapshot = engine.snapshot(_at(10, 31, 10));

      expect(snapshot.phase, WorkDayPhase.resting);
      expect(snapshot.currentExercise, isNull);
      expect(snapshot.remainingExercise, isNull);
      expect(snapshot.nextExercise, isNull);
      expect(snapshot.exercises, hasLength(2));
      expect(snapshot.remainingRest, const Duration(minutes: 8, seconds: 50));
    });

    test('вне отдыха все поля ротации null, упражнений нет', () {
      final engine = _longOnlyEngine();

      final notStarted = engine.snapshot(_at(9));
      expect(notStarted.currentExercise, isNull);
      expect(notStarted.remainingExercise, isNull);
      expect(notStarted.nextExercise, isNull);
      expect(notStarted.exercises, isEmpty);

      engine.startWorkDay(_at(9));
      final running = engine.snapshot(_at(9, 30));
      expect(running.phase, WorkDayPhase.running);
      expect(running.currentExercise, isNull);
      expect(running.remainingExercise, isNull);
      expect(running.nextExercise, isNull);
      expect(running.exercises, isEmpty);

      final offered = engine.snapshot(_at(10, 30));
      expect(offered.phase, WorkDayPhase.restOffered);
      expect(offered.currentExercise, isNull);
      expect(offered.remainingExercise, isNull);
      expect(offered.nextExercise, isNull);

      engine.startRest(_at(10, 30));
      engine.finishRest(_at(10, 31));
      final afterRest = engine.snapshot(_at(10, 31));
      expect(afterRest.phase, WorkDayPhase.running);
      expect(afterRest.currentExercise, isNull);
      expect(afterRest.remainingExercise, isNull);
      expect(afterRest.nextExercise, isNull);
      expect(afterRest.exercises, isEmpty);
    });

    test('после восстановления посреди отдыха текущее упражнение то же', () {
      final engine = _longOnlyEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(10, 30));
      engine.startRest(_at(10, 30));
      final before = engine.snapshot(_at(10, 30, 45));

      final document = PersistedDocument.fromJsonString(
        engine.document().toJsonString(),
      );
      final restored = WorkDayEngine.restore(document, catalog: _catalog);
      final after = restored.snapshot(_at(10, 30, 45));

      expect(before.currentExercise, _catalog[1]);
      expect(before.remainingExercise, const Duration(seconds: 25));
      expect(after.phase, WorkDayPhase.resting);
      expect(after.currentExercise, before.currentExercise);
      expect(after.remainingExercise, before.remainingExercise);
      expect(after.nextExercise, before.nextExercise);

      final later = restored.snapshot(_at(10, 31));
      expect(later.currentExercise, _catalog[1]);
      expect(later.remainingExercise, const Duration(seconds: 10));
    });

    test('короткий отдых: после единственного упражнения ротация пуста', () {
      final engine = _shortOnlyEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(9, 25));
      engine.startRest(_at(9, 25));

      final started = engine.snapshot(_at(9, 25));
      expect(started.currentExercise, _catalog[0]);
      expect(started.remainingExercise, const Duration(seconds: 30));
      expect(started.nextExercise, isNull);

      final afterExercise = engine.snapshot(_at(9, 25, 30));
      expect(afterExercise.phase, WorkDayPhase.resting);
      expect(afterExercise.currentExercise, isNull);
      expect(afterExercise.remainingExercise, isNull);
      expect(afterExercise.nextExercise, isNull);
      expect(
        afterExercise.remainingRest,
        const Duration(minutes: 2, seconds: 30),
      );
    });
  });
}
