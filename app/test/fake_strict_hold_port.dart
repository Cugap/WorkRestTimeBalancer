import 'package:work_rest_time_balancer/src/desktop/strict_hold.dart';

/// Порт удержания окна, который запоминает запросы и умеет «отказать»
/// вместо платформы. Общий для тестов правила удержания, тикера и оболочки.
final class FakeStrictHoldPort implements StrictHoldPort {
  final List<bool> calls = <bool>[];

  /// Ошибка, которую порт бросит на следующем вызове; null — вызов проходит.
  Object? failure;

  @override
  Future<void> setHold(bool hold) async {
    calls.add(hold);
    final error = failure;
    if (error != null) {
      throw error;
    }
  }
}
