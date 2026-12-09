import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:work_rest_core/work_rest_core.dart';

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

  static const MethodChannel _channel = MethodChannel('work_rest/android');

  @override
  Future<bool> setEnabled(bool enabled) async {
    if (defaultTargetPlatform != TargetPlatform.android) {
      return true;
    }
    try {
      return await _channel.invokeMethod<bool>(
            'setStrictBackgroundService',
            enabled,
          ) ??
          false;
    } on MissingPluginException catch (error) {
      debugPrint('strict mode: background channel unavailable: $error');
      return false;
    } on PlatformException catch (error) {
      debugPrint('strict mode: background service failed: $error');
      return false;
    }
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

  /// Последнее решение; null — порт ещё не вызывали.
  bool? _enabled;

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
  Future<void> sync(WorkDaySnapshot snapshot, {bool force = false}) async {
    final enabled = shouldRun(snapshot);
    if (!force && enabled == _enabled) {
      return;
    }
    // Решение запоминаем до вызова: параллельные тики не должны запускать
    // сервис повторно. Неудачный запуск повторит force при возврате.
    _enabled = enabled;
    try {
      final started = await port.setEnabled(enabled);
      onDiagnostic?.call(
        'foreground-сервис ${enabled ? 'включён' : 'выключен'}: '
        '${started ? 'да' : 'система отказала'}',
      );
    } on Object catch (error) {
      debugPrint('strict mode: background service failed: $error');
      onDiagnostic?.call('foreground-сервис: ошибка $error');
    }
  }

  /// Выключить сервис при уничтожении оболочки: процесс завершается.
  Future<void> release() async {
    if (_enabled != true) {
      return;
    }
    _enabled = false;
    try {
      await port.setEnabled(false);
      onDiagnostic?.call('foreground-сервис выключен при выходе');
    } on Object catch (error) {
      debugPrint('strict mode: cannot stop background service: $error');
    }
  }
}
