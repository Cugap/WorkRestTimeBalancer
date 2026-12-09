import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';

/// Канал раннера `work_rest/android`: единственная точка, где Dart-код
/// говорит с Android-оболочкой.
///
/// Методы раннера нужны трём портам — удержанию экрана, foreground-сервису и
/// нативным уведомлениям о предложении. Общий адаптер держит имя канала и
/// обработку его ошибок в одном месте; отсутствие канала и отказ платформы
/// логируются и не срывают отдых.
final class AndroidRunner {
  const AndroidRunner();

  static const MethodChannel _channel = MethodChannel('work_rest/android');

  /// Включить или снять `FLAG_KEEP_SCREEN_ON` на окне Activity.
  Future<void> setKeepScreenOn(bool enabled) async {
    try {
      await _channel.invokeMethod<void>('setKeepScreenOn', enabled);
    } on MissingPluginException catch (error) {
      debugPrint('android runner: keep-screen-on unavailable: $error');
    } on PlatformException catch (error) {
      debugPrint('android runner: keep-screen-on failed: $error');
    }
  }

  /// Запустить или остановить foreground-сервис строгого режима.
  Future<bool> setStrictBackgroundService(bool enabled) async {
    try {
      return await _channel.invokeMethod<bool>(
            'setStrictBackgroundService',
            enabled,
          ) ??
          false;
    } on MissingPluginException catch (error) {
      debugPrint('android runner: background channel unavailable: $error');
      return false;
    } on PlatformException catch (error) {
      debugPrint('android runner: background service failed: $error');
      return false;
    }
  }

  /// Показать напоминание о предложении с полноэкранным намерением.
  Future<bool> showOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
  }) async {
    try {
      return await _channel.invokeMethod<bool>(
            'showOfferNotification',
            <String, Object?>{
              'id': id,
              'channelId': channelId,
              'title': title,
              'body': body,
              'playSound': playSound,
            },
          ) ??
          false;
    } on MissingPluginException catch (error) {
      debugPrint('android runner: offer channel unavailable: $error');
      return false;
    } on PlatformException catch (error) {
      debugPrint('android runner: native offer failed: $error');
      return false;
    }
  }

  /// Запланировать тестовое полноэкранное напоминание через раннер: тем же
  /// нативным PendingIntent, что у настоящего предложения.
  Future<bool> scheduleTestOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
    required Duration delay,
  }) async {
    try {
      return await _channel.invokeMethod<bool>(
            'scheduleTestOfferNotification',
            <String, Object?>{
              'id': id,
              'channelId': channelId,
              'title': title,
              'body': body,
              'playSound': playSound,
              'delayMs': delay.inMilliseconds,
            },
          ) ??
          false;
    } on MissingPluginException catch (error) {
      debugPrint('android runner: test offer channel unavailable: $error');
      return false;
    } on PlatformException catch (error) {
      debugPrint('android runner: test offer failed: $error');
      return false;
    }
  }

  /// Разрешение на полноэкранные уведомления; null — прочитать не удалось.
  Future<bool?> canUseFullScreenIntent() async {
    try {
      return await _channel.invokeMethod<bool>('canUseFullScreenIntent');
    } on MissingPluginException catch (error) {
      debugPrint('android runner: channel unavailable: $error');
      return null;
    } on PlatformException catch (error) {
      debugPrint('android runner: channel failed: $error');
      return null;
    }
  }

  /// Отключена ли оптимизация батареи; null — прочитать не удалось.
  Future<bool?> isIgnoringBatteryOptimizations() async {
    try {
      return await _channel.invokeMethod<bool>(
        'isIgnoringBatteryOptimizations',
      );
    } on MissingPluginException catch (error) {
      debugPrint('android runner: channel unavailable: $error');
      return null;
    } on PlatformException catch (error) {
      debugPrint('android runner: channel failed: $error');
      return null;
    }
  }
}
