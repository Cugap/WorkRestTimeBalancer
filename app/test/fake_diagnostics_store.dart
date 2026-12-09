import 'package:work_rest_time_balancer/src/diagnostics/diagnostics_log.dart';

/// Хранилище журнала в памяти: проверки не трогают локальные настройки.
final class FakeDiagnosticsStore implements DiagnosticsStore {
  List<DiagnosticsEntry> entries = <DiagnosticsEntry>[];
  int writes = 0;

  @override
  Future<List<DiagnosticsEntry>> read() async =>
      List<DiagnosticsEntry>.of(entries);

  @override
  Future<void> write(List<DiagnosticsEntry> value) async {
    writes++;
    entries = List<DiagnosticsEntry>.of(value);
  }
}
