import 'dart:async';
import 'dart:convert';

import 'package:shared_preferences/shared_preferences.dart';

/// Одна запись журнала: когда и что произошло.
final class DiagnosticsEntry {
  const DiagnosticsEntry({required this.at, required this.message});

  final DateTime at;
  final String message;

  Map<String, Object?> toJson() => {
    'at': at.toIso8601String(),
    'message': message,
  };

  factory DiagnosticsEntry.fromJson(Map<String, Object?> json) =>
      DiagnosticsEntry(
        at: DateTime.parse(json['at']! as String),
        message: json['message']! as String,
      );
}

/// Хранилище журнала. В приложении — локальные настройки, в тестах — память.
abstract interface class DiagnosticsStore {
  Future<List<DiagnosticsEntry>> read();
  Future<void> write(List<DiagnosticsEntry> entries);
}

/// Хранилище журнала в локальных настройках устройства.
final class PreferencesDiagnosticsStore implements DiagnosticsStore {
  PreferencesDiagnosticsStore({
    SharedPreferencesAsync? preferences,
    this.key = defaultKey,
  }) : _preferences = preferences ?? SharedPreferencesAsync();

  static const String defaultKey = 'work_rest_diagnostics';

  final SharedPreferencesAsync _preferences;
  final String key;

  @override
  Future<List<DiagnosticsEntry>> read() async {
    final raw = await _preferences.getString(key);
    if (raw == null) {
      return const <DiagnosticsEntry>[];
    }
    try {
      final decoded = jsonDecode(raw);
      if (decoded is! List<Object?>) {
        return const <DiagnosticsEntry>[];
      }
      return [
        for (final item in decoded)
          if (item is Map<String, Object?>) DiagnosticsEntry.fromJson(item),
      ];
    } on Object {
      return const <DiagnosticsEntry>[];
    }
  }

  @override
  Future<void> write(List<DiagnosticsEntry> entries) => _preferences.setString(
    key,
    jsonEncode([for (final entry in entries) entry.toJson()]),
  );
}

/// Журнал последних событий приложения.
///
/// Хранится ограниченное число записей, и они переживают закрытие процесса:
/// после заморозки или падения видно, что успело произойти. Записи идут строго
/// по очереди, поздняя не обгоняет раннюю.
final class DiagnosticsLog {
  DiagnosticsLog({
    required this.store,
    this.limit = 200,
    DateTime Function()? now,
  }) : _now = now ?? DateTime.now;

  final DiagnosticsStore store;
  final int limit;
  final DateTime Function() _now;
  final List<DiagnosticsEntry> _entries = <DiagnosticsEntry>[];
  Future<void> _writes = Future<void>.value();

  List<DiagnosticsEntry> get entries => List<DiagnosticsEntry>.unmodifiable(
    _entries,
  );

  Future<void> load() async {
    try {
      final loaded = await store.read();
      _entries
        ..clear()
        ..addAll(
          loaded.length > limit
              ? loaded.sublist(loaded.length - limit)
              : loaded,
        );
    } on Object {
      // Журнал не должен мешать запуску приложения: начинаем с пустого.
    }
  }

  void record(String message) {
    _entries.add(DiagnosticsEntry(at: _now(), message: message));
    if (_entries.length > limit) {
      _entries.removeRange(0, _entries.length - limit);
    }
    final snapshot = List<DiagnosticsEntry>.of(_entries);
    _writes = _writes
        .then((_) => store.write(snapshot))
        .catchError((Object _) {
          // Сбой записи журнала не должен мешать приложению.
        });
  }

  Future<void> clear() async {
    _entries.clear();
    _writes = _writes
        .then((_) => store.write(const <DiagnosticsEntry>[]))
        .catchError((Object _) {});
    await _writes;
  }
}
