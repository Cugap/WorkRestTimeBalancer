import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';

/// Суммарная длительность плана: ротация покрывает ею свою границу.
Duration coveredDuration(List<Exercise> exercises) =>
    exercises.fold(Duration.zero, (sum, exercise) => sum + exercise.duration);

/// Инварианты плана ротации: план покрывает окно [window], внутри него нет
/// повторов, а соседние упражнения из разных категорий.
void expectRotationPlan(List<Exercise> exercises, {required Duration window}) {
  expect(
    coveredDuration(exercises),
    greaterThanOrEqualTo(window),
    reason: 'план покрывает окно ротации',
  );
  expect(
    exercises.map((exercise) => exercise.id).toSet(),
    hasLength(exercises.length),
    reason: 'внутри одного отдыха повторов нет',
  );
  for (var index = 1; index < exercises.length; index++) {
    expect(
      exercises[index].category,
      isNot(exercises[index - 1].category),
      reason: 'соседние упражнения из разных категорий',
    );
  }
}
