import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';

/// Перехватить сообщения `debugPrint` до конца текущего теста. Возвращает
/// список, в который они записываются; исходный вывод восстанавливается
/// автоматически.
List<String> captureDebugPrint() {
  final logs = <String>[];
  final original = debugPrint;
  debugPrint = (String? message, {int? wrapWidth}) {
    logs.add(message ?? '');
  };
  addTearDown(() => debugPrint = original);
  return logs;
}
