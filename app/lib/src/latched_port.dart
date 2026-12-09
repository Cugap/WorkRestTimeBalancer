/// Булев порт с защёлкой: решение запоминается до вызова, а платформа
/// вызывается только при его смене.
///
/// Удержание экрана, foreground-сервис и удержание окна сводятся к одному
/// правилу: желаемое состояние вычисляется из снимка ядра, повторный снимок с
/// тем же решением порт не трогает, а ошибка платформы логируется и не срывает
/// отдых.
final class LatchedPort {
  LatchedPort({required this.onSet, required this.onError, bool? initial})
    : _state = initial;

  /// Вызов порта: включить или выключить.
  final Future<void> Function(bool enabled) onSet;

  /// Ошибка порта: логирование и диагностика. Получает запрошенное
  /// состояние, чтобы сообщение называло действие.
  final void Function(bool enabled, Object error) onError;

  bool? _state;

  /// Последнее запрошенное состояние; null — порт ещё не вызывали.
  bool? get state => _state;

  /// Привести порт к [desired]. [force] повторяет вызов, даже если решение не
  /// изменилось: так оболочка повторяет запуск, который система запретила из
  /// фона.
  Future<void> set(bool desired, {bool force = false}) async {
    if (!force && desired == _state) {
      return;
    }
    // Решение запоминаем до вызова: параллельная синхронизация не должна
    // отправить то же состояние второй раз.
    _state = desired;
    try {
      await onSet(desired);
    } on Object catch (error) {
      onError(desired, error);
    }
  }

  /// Снять удержание: порт вызывается, только если он был включён.
  Future<void> release() async {
    if (_state != true) {
      return;
    }
    await set(false);
  }
}
