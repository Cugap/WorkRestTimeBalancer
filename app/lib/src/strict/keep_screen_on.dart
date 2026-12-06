import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:work_rest_core/work_rest_core.dart';

/// Удержание экрана включённым: платформенный порт, который оболочка дёргает
/// по фазе рабочего дня.
///
/// На Android это `FLAG_KEEP_SCREEN_ON` окна Activity; на других платформах
/// удержание не нужно, поэтому [AndroidKeepScreenOn] там ничего не делает.
/// Ошибки платформы логируются и не срывают отдых.
abstract interface class KeepScreenOnPort {
  /// Включить или снять удержание экрана.
  Future<void> setEnabled(bool enabled);
}

/// Порт без удержания: платформы без флага и тесты без подмены.
final class NoopKeepScreenOn implements KeepScreenOnPort {
  const NoopKeepScreenOn();

  @override
  Future<void> setEnabled(bool enabled) async {}
}

/// Android: канал раннера `work_rest/android`.
///
/// Флаг ставится на окно Activity, а не через `WAKE_LOCK`: разрешения и
/// сервисы не нужны, а система сама снимает удержание, когда окно уходит в
/// фон.
final class AndroidKeepScreenOn implements KeepScreenOnPort {
  const AndroidKeepScreenOn();

  static const MethodChannel _channel = MethodChannel('work_rest/android');

  @override
  Future<void> setEnabled(bool enabled) async {
    if (defaultTargetPlatform != TargetPlatform.android) {
      return;
    }
    try {
      await _channel.invokeMethod<void>('setKeepScreenOn', enabled);
    } on MissingPluginException catch (error) {
      debugPrint('strict mode: android channel unavailable: $error');
    } on PlatformException catch (error) {
      debugPrint('strict mode: android channel failed: $error');
    }
  }
}

/// Держит экран включённым, пока на экране строгое предложение или строгий
/// отдых, и снимает флаг вне их.
///
/// Контроллер чистый: он смотрит только на снимок ядра и вызывает порт при
/// смене решения. Повторная синхронизация с тем же решением порт не трогает,
/// а любая ошибка порта проглатывается — удержание не должно срывать отдых.
final class KeepScreenOnController {
  KeepScreenOnController({required this.port});

  final KeepScreenOnPort port;

  /// Последнее запрошенное удержание; null — порт ещё не вызывали.
  bool? _enabled;

  /// Действующий строгий режим удерживает экран только в предложении и во
  /// время отдыха; на паузе, в работе и после дня флаг снят.
  static bool shouldHold(WorkDaySnapshot snapshot) =>
      snapshot.settings.strictModeActive &&
      (snapshot.phase == WorkDayPhase.restOffered ||
          snapshot.phase == WorkDayPhase.resting);

  /// Привести платформу к состоянию из снимка. Никогда не бросает.
  Future<void> sync(WorkDaySnapshot snapshot) async {
    final enabled = shouldHold(snapshot);
    if (enabled == _enabled) {
      return;
    }
    // Решение запоминаем до вызова: параллельная синхронизация не должна
    // отправить то же состояние второй раз.
    _enabled = enabled;
    try {
      await port.setEnabled(enabled);
    } on Object catch (error) {
      debugPrint('strict mode: keep-screen-on failed: $error');
    }
  }

  /// Снять удержание при уничтожении оболочки: процесс мог остаться с
  /// включённым флагом, если экран отдыха так и не закрылся.
  Future<void> release() async {
    if (_enabled != true) {
      return;
    }
    _enabled = false;
    try {
      await port.setEnabled(false);
    } on Object catch (error) {
      debugPrint('strict mode: cannot release keep-screen-on: $error');
    }
  }
}
