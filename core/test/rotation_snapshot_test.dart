import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';

DateTime _at(int hour, [int minute = 0, int second = 0]) =>
    DateTime(2026, 3, 4, hour, minute, second);

/// Набор с известными длительностями: цикл из трёх упражнений занимает 2
/// минуты, поэтому план длинного отдыха детерминирован.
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

/// Движок с коротким отдыхом на 90 секунд: план из трёх упражнений (120 с)
/// обрезается концом отдыха.
WorkDayEngine _shortOnlyEngine() => WorkDayEngine(
  settings: RhythmSettings(
    longRestInterval: const Duration(hours: 12),
    shortRestDuration: const Duration(seconds: 90),
  ),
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
      // 10 минут при цикле набора в 2 минуты — пять полных кругов.
      expect(snapshot.exercises, hasLength(15));
      expect(snapshot.exercises.take(3).toList(), _catalog);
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
      expect(snapshot.nextExercise, _catalog[2]);
    });

    test('после последнего упражнения ротация закончилась, план сохранён', () {
      final engine = _longOnlyEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(10, 30));
      engine.startRest(_at(10, 30));

      final lastSecond = engine.snapshot(_at(10, 39, 59));

      expect(lastSecond.phase, WorkDayPhase.resting);
      expect(lastSecond.currentExercise, _catalog[2]);
      expect(lastSecond.remainingExercise, const Duration(seconds: 1));
      expect(lastSecond.nextExercise, isNull);
      expect(lastSecond.exercises, hasLength(15));

      final afterRest = engine.snapshot(_at(10, 40));

      expect(afterRest.phase, WorkDayPhase.running);
      expect(afterRest.currentExercise, isNull);
      expect(afterRest.remainingExercise, isNull);
      expect(afterRest.nextExercise, isNull);
      expect(afterRest.exercises, isEmpty);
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

    test('короткий отдых: последнее упражнение обрезается его концом', () {
      final engine = _shortOnlyEngine()..startWorkDay(_at(9));
      engine.snapshot(_at(9, 25));
      engine.startRest(_at(9, 25));

      final started = engine.snapshot(_at(9, 25));
      expect(started.exercises, hasLength(3));
      expect(started.currentExercise, _catalog[0]);
      expect(started.remainingExercise, const Duration(seconds: 30));
      expect(started.nextExercise, _catalog[1]);

      // Отдых длится 90 секунд: третье упражнение начинается на 70-й секунде
      // и обрезается концом ротации на 90-й, а не идёт все свои 50 секунд.
      final lastSlot = engine.snapshot(_at(9, 26, 20));
      expect(lastSlot.phase, WorkDayPhase.resting);
      expect(lastSlot.currentExercise, _catalog[2]);
      expect(lastSlot.remainingExercise, const Duration(seconds: 10));
      expect(lastSlot.nextExercise, isNull);
      expect(lastSlot.remainingRest, const Duration(seconds: 10));

      final afterRest = engine.snapshot(_at(9, 26, 30));
      expect(afterRest.phase, WorkDayPhase.running);
      expect(afterRest.currentExercise, isNull);
      expect(afterRest.remainingExercise, isNull);
      expect(afterRest.nextExercise, isNull);
    });
  });
}
