import 'package:test/test.dart';
import 'package:work_rest_core/src/exercise_picker.dart';
import 'package:work_rest_core/work_rest_core.dart';

Exercise _exercise(
  String id,
  Duration duration, [
  ExerciseCategory category = ExerciseCategory.eyes,
]) => Exercise(
  id: id,
  name: id,
  description: id,
  duration: duration,
  category: category,
);

void main() {
  group('план ротации', () {
    test('план покрывает длительность точной суммой упражнений', () {
      final catalog = [
        _exercise('a', const Duration(seconds: 20)),
        _exercise('b', const Duration(seconds: 30), ExerciseCategory.hands),
        _exercise('c', const Duration(seconds: 40), ExerciseCategory.body),
      ];

      final plan = planExercises(
        catalog: catalog,
        startIndex: 0,
        duration: const Duration(seconds: 50),
      );

      expect(plan.exercises.map((exercise) => exercise.id), ['a', 'b']);
      expect(plan.nextIndex, 2);
    });

    test('последнее упражнение входит в план и обрезается его концом', () {
      final catalog = [
        _exercise('a', const Duration(seconds: 30)),
        _exercise('b', const Duration(seconds: 30), ExerciseCategory.hands),
      ];

      final plan = planExercises(
        catalog: catalog,
        startIndex: 0,
        duration: const Duration(seconds: 40),
      );

      // Второе упражнение длиннее остатка: оно всё равно входит в план, а
      // конец ротации обрежет его на 10-й секунде.
      expect(plan.exercises.map((exercise) => exercise.id), ['a', 'b']);
      expect(plan.nextIndex, 0);
    });

    test('на маленьком наборе план замыкает круг и идёт дальше', () {
      final catalog = [
        _exercise('a', const Duration(seconds: 20)),
        _exercise('b', const Duration(seconds: 20), ExerciseCategory.hands),
        _exercise('c', const Duration(seconds: 20), ExerciseCategory.body),
      ];

      final plan = planExercises(
        catalog: catalog,
        startIndex: 2,
        duration: const Duration(seconds: 50),
      );

      expect(plan.exercises.map((exercise) => exercise.id), ['c', 'a', 'b']);
      expect(plan.nextIndex, 2);
    });

    test('пустой каталог даёт пустой план и прежний курсор', () {
      final plan = planExercises(
        catalog: const <Exercise>[],
        startIndex: 2,
        duration: const Duration(minutes: 3),
      );

      expect(plan.exercises, isEmpty);
      expect(plan.nextIndex, 2);
    });

    test('нулевая длительность даёт пустой план и прежний курсор', () {
      final catalog = [_exercise('a', const Duration(seconds: 20))];

      final zero = planExercises(
        catalog: catalog,
        startIndex: 1,
        duration: Duration.zero,
      );
      final negative = planExercises(
        catalog: catalog,
        startIndex: 1,
        duration: const Duration(seconds: -5),
      );

      expect(zero.exercises, isEmpty);
      expect(zero.nextIndex, 1);
      expect(negative.exercises, isEmpty);
      expect(negative.nextIndex, 1);
    });
  });
}
