import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_time_balancer/src/labels.dart';

void main() {
  group('formatWallClock', () {
    test('показывает часы и минуты с ведущими нулями', () {
      expect(formatWallClock(DateTime(2026, 3, 4, 9, 5)), '09:05');
      expect(formatWallClock(DateTime(2026, 3, 4, 0, 0)), '00:00');
      expect(formatWallClock(DateTime(2026, 3, 4, 23, 59)), '23:59');
    });

    test('показывает время в 24-часовом формате без секунд', () {
      expect(formatWallClock(DateTime(2026, 3, 4, 14, 35)), '14:35');
      expect(formatWallClock(DateTime(2026, 3, 4, 9, 5, 42, 123)), '09:05');
    });
  });
}
