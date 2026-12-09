import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_time_balancer/src/diagnostics/diagnostics_log.dart';

import 'fake_diagnostics_store.dart';

void main() {
  test('журнал сохраняет записи и переживает перезапуск', () async {
    final store = FakeDiagnosticsStore();
    final log = DiagnosticsLog(
      store: store,
      now: () => DateTime(2026, 3, 4, 9),
    );

    log.record('старт');
    log.record('пауза');
    await Future<void>.delayed(Duration.zero);

    expect(store.entries.map((entry) => entry.message), ['старт', 'пауза']);

    final restored = DiagnosticsLog(store: store);
    await restored.load();
    expect(restored.entries.map((entry) => entry.message), ['старт', 'пауза']);
  });

  test('журнал хранит только последние записи', () async {
    final store = FakeDiagnosticsStore();
    final log = DiagnosticsLog(
      store: store,
      limit: 2,
      now: () => DateTime(2026, 3, 4, 9),
    );

    log.record('1');
    log.record('2');
    log.record('3');
    await Future<void>.delayed(Duration.zero);

    expect(log.entries.map((entry) => entry.message), ['2', '3']);
    expect(store.entries.map((entry) => entry.message), ['2', '3']);
  });

  test('очистка журнала сохраняется', () async {
    final store = FakeDiagnosticsStore()
      ..entries = [
        DiagnosticsEntry(at: DateTime(2026, 3, 4), message: 'старое'),
      ];
    final log = DiagnosticsLog(store: store);
    await log.load();

    await log.clear();

    expect(log.entries, isEmpty);
    expect(store.entries, isEmpty);
  });
}
