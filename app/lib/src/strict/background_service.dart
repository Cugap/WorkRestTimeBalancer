import 'package:flutter/foundation.dart';
import 'package:work_rest_core/work_rest_core.dart';

import '../android/android_runner.dart';
import '../latched_port.dart';

/// Держит процесс приложения живым, пока действует строгий режим.
///
/// На Android без этого система замораживает фоновый процесс: секундный тикер
/// останавливается, предложение и автостарт не наступают, а full-screen intent
/// после долгого фона может не поднять Activity. Порт только включает и
/// выключает сервис; сам сервис ничего не решает.
abstract interface class StrictBackgroundPort {
  /// Включить или выключить сервис. False — система не разрешила запуск
  /// (например, foreground-сервис из фона); следующая попытка будет при
  /// возврате в приложение.
  Future<bool> setEnabled(bool enabled);
}

/// Порт без сервиса: платформы без него и тесты без подмены.
final class NoopStrictBackground implements StrictBackgroundPort {
  const NoopStrictBackground();

  @override
  Future<bool> setEnabled(bool enabled) async => true;
}

/// Android: канал раннера `work_rest/android`, foreground-сервис раннера.
final class AndroidStrictBackground implements StrictBackgroundPort {
  const AndroidStrictBackground();

  static const AndroidRunner _runner = AndroidRunner();

  @override
  Future<bool> setEnabled(bool enabled) async {
    if (defaultTargetPlatform != TargetPlatform.android) {
      return true;
    }
    return _runner.setStrictBackgroundService(enabled);
  }
}

/// Приводит foreground-сервис к состоянию снимка: он нужен, пока действует
/// строгий режим и день активен — идёт, предложен отдых или идёт отдых.
///
/// Контроллер чистый: повторный снимок с тем же решением порт не трогает.
/// Ошибка запуска не срывает отдых; при возврате в приложение оболочка просит
/// повторить попытку с force.
final class StrictBackgroundController {
  StrictBackgroundController({required this.port, this.onDiagnostic});

  final StrictBackgroundPort port;

  /// Диагностика: удалось ли системе запустить сервис. Null — журнал не ведётся.
  final void Function(String message)? onDiagnostic;

  /// Последнее решение хранит защёлка: порт зовётся только на переходах.
  late final LatchedPort _latch = LatchedPort(
    onSet: (enabled) async {
      final started = await port.setEnabled(enabled);
      onDiagnostic?.call(
        'foreground-сервис ${enabled ? 'включён' : 'выключен'}: '
        '${started ? 'да' : 'система отказала'}',
      );
    },
    onError: (enabled, error) {
      debugPrint('strict mode: background service failed: $error');
      onDiagnostic?.call('foreground-сервис: ошибка $error');
    },
  );

  static bool shouldRun(WorkDaySnapshot snapshot) =>
      snapshot.settings.strictModeActive &&
      (snapshot.phase == WorkDayPhase.running ||
          snapshot.phase == WorkDayPhase.restOffered ||
          snapshot.phase == WorkDayPhase.resting);

  /// Привести сервис к состоянию из снимка. Никогда не бросает.
  ///
  /// [force] — повторить, даже если решение не изменилось: так оболочка
  /// повторяет запуск, который система запретила из фона, при возврате в
  /// приложение.
  Future<void> sync(WorkDaySnapshot snapshot, {bool force = false}) =>
      _latch.set(shouldRun(snapshot), force: force);

  /// Выключить сервис при уничтожении оболочки: процесс завершается.
  Future<void> release() => _latch.release();
}
