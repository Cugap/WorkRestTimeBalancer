import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_core/src/rest_kind_profile.dart';

void main() {
  group('длительность ротации', () {
    test('короткий отдых ротируется всю плановую длительность', () {
      final settings = RhythmSettings.defaults.copyWith(
        shortRestDuration: const Duration(minutes: 4),
      );

      expect(
        restRotationDuration(RestKind.short, settings),
        const Duration(minutes: 4),
      );
    });

    test('длинный отдых ротируется всю плановую длительность', () {
      final settings = RhythmSettings.defaults.copyWith(
        longRestDuration: const Duration(minutes: 15),
      );

      expect(
        restRotationDuration(RestKind.long, settings),
        const Duration(minutes: 15),
      );
    });

    test('обед ротируется первые 5 минут', () {
      expect(mealRotationDuration, const Duration(minutes: 5));
      expect(
        restRotationDuration(RestKind.meal, RhythmSettings.defaults),
        mealRotationDuration,
      );
    });

    test('короткий обед ротируется целиком', () {
      final settings = RhythmSettings.defaults.copyWith(
        mealDuration: const Duration(minutes: 3),
      );

      expect(
        restRotationDuration(RestKind.meal, settings),
        const Duration(minutes: 3),
      );
    });

    test('плановая длительность отдыха не меняется', () {
      expect(
        restDuration(RestKind.short, RhythmSettings.defaults),
        const Duration(minutes: 3),
      );
      expect(
        restDuration(RestKind.long, RhythmSettings.defaults),
        const Duration(minutes: 10),
      );
      expect(
        restDuration(RestKind.meal, RhythmSettings.defaults),
        const Duration(minutes: 60),
      );
    });
  });
}
