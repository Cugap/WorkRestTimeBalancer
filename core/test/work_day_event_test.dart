import 'package:test/test.dart';
import 'package:work_rest_core/work_rest_core.dart';

DateTime _at(int hour, [int minute = 0]) => DateTime(2026, 3, 4, hour, minute);

void main() {
  group('причина начала отдыха', () {
    test('по умолчанию отдых начат вручную', () {
      final event = WorkDayEvent.restStarted(_at(9, 25), RestKind.short);

      expect(event.restStartCause, RestStartCause.manual);
    });

    test('причина участвует в равенстве, hashCode и toString', () {
      final manual = WorkDayEvent.restStarted(
        _at(9, 25),
        RestKind.short,
        plannedDuration: const Duration(minutes: 3),
      );
      final strict = WorkDayEvent.restStarted(
        _at(9, 25),
        RestKind.short,
        plannedDuration: const Duration(minutes: 3),
        restStartCause: RestStartCause.strict,
      );

      expect(strict, isNot(manual));
      expect(strict.hashCode, isNot(manual.hashCode));
      expect(strict.toString(), contains('$RestStartCause.strict'));
      expect(manual.toString(), contains('$RestStartCause.manual'));
      expect(
        WorkDayEvent.restStarted(
          _at(9, 25),
          RestKind.short,
          plannedDuration: const Duration(minutes: 3),
          restStartCause: RestStartCause.manual,
        ),
        manual,
      );
    });

    test('события вне начала отдыха не несут причину', () {
      expect(
        WorkDayEvent.restOffered(_at(9, 25), RestKind.short).restStartCause,
        isNull,
      );
      expect(
        WorkDayEvent.restSkipped(_at(9, 25), RestKind.short).restStartCause,
        isNull,
      );
      expect(
        WorkDayEvent.restPostponed(_at(9, 25), RestKind.short).restStartCause,
        isNull,
      );
      expect(
        WorkDayEvent.restFinished(_at(9, 28), RestKind.short).restStartCause,
        isNull,
      );
      expect(WorkDayEvent.started(_at(9)).restStartCause, isNull);
    });
  });
}
