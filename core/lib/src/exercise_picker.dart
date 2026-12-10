import 'exercise.dart';

/// Построить план ротации: упражнения подряд с [startIndex], пока сумма их
/// длительностей не покроет [duration].
///
/// Последнее упражнение может выйти за границу [duration]: оно обрезается
/// концом отдыха или концом ротации. Каталог идёт по кругу, поэтому маленький
/// набор может замкнуться и пойти на второй круг.
///
/// Возвращает план и [nextIndex] — упражнение после последнего в плане.
({List<Exercise> exercises, int nextIndex}) planExercises({
  required List<Exercise> catalog,
  required int startIndex,
  required Duration duration,
}) {
  if (catalog.isEmpty || duration <= Duration.zero) {
    return (exercises: const <Exercise>[], nextIndex: startIndex);
  }
  var cursor = startIndex;
  final taken = <Exercise>[];
  var covered = Duration.zero;
  while (covered < duration) {
    final exercise = catalog[cursor];
    taken.add(exercise);
    covered += exercise.duration;
    cursor = (cursor + 1) % catalog.length;
  }
  return (exercises: List<Exercise>.unmodifiable(taken), nextIndex: cursor);
}
