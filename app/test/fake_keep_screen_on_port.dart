import 'package:work_rest_time_balancer/src/strict/keep_screen_on.dart';

/// Порт удержания экрана, который запоминает вызовы и умеет падать.
///
/// Фейк стоит на границе платформы: тесты проверяют, что оболочка включает и
/// снимает флаг по фазе и настройке, не поднимая Android-канал.
final class FakeKeepScreenOnPort implements KeepScreenOnPort {
  FakeKeepScreenOnPort({this.failure});

  /// Ошибка, которую бросит следующий вызов порта; null — вызовы успешны.
  Object? failure;

  /// Все запрошенные состояния по порядку.
  final List<bool> calls = <bool>[];

  /// Последнее запрошенное состояние: false, пока вызовов не было.
  bool get enabled => calls.isNotEmpty && calls.last;

  /// Сколько раз просили включить удержание.
  int get enableCalls => calls.where((value) => value).length;

  @override
  Future<void> setEnabled(bool enabled) async {
    calls.add(enabled);
    final failure = this.failure;
    if (failure != null) {
      throw failure;
    }
  }
}
