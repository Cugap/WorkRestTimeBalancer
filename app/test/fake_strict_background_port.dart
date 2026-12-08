import 'package:work_rest_time_balancer/src/strict/background_service.dart';

/// Порт foreground-сервиса, который запоминает вызовы.
final class FakeStrictBackgroundPort implements StrictBackgroundPort {
  final List<bool> calls = <bool>[];
  bool result = true;
  Object? failure;

  @override
  Future<bool> setEnabled(bool enabled) async {
    calls.add(enabled);
    final error = failure;
    if (error != null) {
      throw error;
    }
    return result;
  }
}
