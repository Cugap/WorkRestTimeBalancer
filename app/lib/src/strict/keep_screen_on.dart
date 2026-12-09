import 'package:flutter/foundation.dart';
import 'package:work_rest_core/work_rest_core.dart';

import '../android/android_runner.dart';
import '../latched_port.dart';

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

  static const AndroidRunner _runner = AndroidRunner();

  @override
  Future<void> setEnabled(bool enabled) async {
    if (defaultTargetPlatform != TargetPlatform.android) {
      return;
    }
    await _runner.setKeepScreenOn(enabled);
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

  /// Последнее решение хранит защёлка: порт зовётся только на переходах.
  late final LatchedPort _latch = LatchedPort(
    onSet: port.setEnabled,
    onError: (enabled, error) => debugPrint(
      enabled
          ? 'strict mode: keep-screen-on failed: $error'
          : 'strict mode: cannot release keep-screen-on: $error',
    ),
  );

  /// Действующий строгий режим удерживает экран только в предложении и во
  /// время отдыха; на паузе, в работе и после дня флаг снят.
  static bool shouldHold(WorkDaySnapshot snapshot) =>
      snapshot.settings.strictModeActive &&
      (snapshot.phase == WorkDayPhase.restOffered ||
          snapshot.phase == WorkDayPhase.resting);

  /// Привести платформу к состоянию из снимка. Никогда не бросает.
  Future<void> sync(WorkDaySnapshot snapshot) =>
      _latch.set(shouldHold(snapshot));

  /// Снять удержание при уничтожении оболочки: процесс мог остаться с
  /// включённым флагом, если экран отдыха так и не закрылся.
  Future<void> release() => _latch.release();
}
