import 'package:flutter/foundation.dart';
import 'package:work_rest_core/work_rest_core.dart';

import '../latched_port.dart';

/// Удержание окна во время строгого отдыха. Порт отделён от экранов, чтобы
/// правило «когда держать» проверялось тестом, а платформа подменялась фейком.
abstract interface class StrictHoldPort {
  /// Включить или снять удержание окна. Повторный вызов с тем же значением
  /// допустим: раннер сам делает вход и выход идемпотентными.
  Future<void> setHold(bool hold);
}

/// Правило удержания: пока действует строгий режим и идёт отдых, окно
/// удерживается на переднем плане (на Windows и Linux — в пределах
/// возможностей платформы). Синхронизация идёт по снимку ядра, поэтому
/// удержание снимается само при завершении отдыха, смене фазы, завершении дня
/// и выключении строгого режима.
///
/// Порт вызывается только при смене состояния: тик оболочки не должен
/// переставлять окно каждую секунду. Ошибки платформы логируются и не срывают
/// отдых — удержание остаётся лучшим усилием, как и записано в ADR-0008 и
/// ADR-0013.
final class StrictHoldController {
  StrictHoldController(this._port);

  final StrictHoldPort _port;

  /// Начальное «не удерживаем» не отправляется: приложение и так стартует
  /// без удержания.
  late final LatchedPort _latch = LatchedPort(
    onSet: _port.setHold,
    onError: (enabled, error) => debugPrint(
      'strict hold: cannot ${enabled ? 'enter' : 'leave'}: $error',
    ),
    initial: false,
  );

  /// Привести удержание к состоянию [snapshot]. Вызывается оболочкой на каждом
  /// тике строгого режима.
  Future<void> sync(WorkDaySnapshot snapshot) {
    final desired =
        snapshot.settings.strictModeActive &&
        snapshot.phase == WorkDayPhase.resting;
    return _latch.set(desired);
  }

  /// Снять удержание, не дожидаясь снимка: выход из приложения или смена
  /// платформы. Повторный вызов ничего не отправляет.
  Future<void> release() => _latch.release();
}
