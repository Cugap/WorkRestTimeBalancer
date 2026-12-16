import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

import 'reminder_status.dart';
import 'rest_notification_platform.dart';

/// Операции плагина уведомлений, нужные Linux-платформе.
///
/// Отдельный шов: настоящий `FlutterLocalNotificationsPlugin` — синглтон с
/// приватным конструктором, поэтому в тестах его подменяет фейковая
/// реализация этого интерфейса.
abstract interface class LinuxNotificationPlugin {
  Future<bool?> initialize({
    required InitializationSettings settings,
    DidReceiveNotificationResponseCallback? onDidReceiveNotificationResponse,
  });

  Future<void> show({
    required int id,
    String? title,
    String? body,
    NotificationDetails? notificationDetails,
    String? payload,
  });

  Future<void> cancel({required int id});

  Future<void> cancelAll();
}

final class _FlutterLinuxNotificationPlugin
    implements LinuxNotificationPlugin {
  _FlutterLinuxNotificationPlugin({FlutterLocalNotificationsPlugin? plugin})
    : _plugin = plugin ?? FlutterLocalNotificationsPlugin();

  final FlutterLocalNotificationsPlugin _plugin;

  @override
  Future<bool?> initialize({
    required InitializationSettings settings,
    DidReceiveNotificationResponseCallback? onDidReceiveNotificationResponse,
  }) => _plugin.initialize(
    settings: settings,
    onDidReceiveNotificationResponse: onDidReceiveNotificationResponse,
  );

  @override
  Future<void> show({
    required int id,
    String? title,
    String? body,
    NotificationDetails? notificationDetails,
    String? payload,
  }) => _plugin.show(
    id: id,
    title: title,
    body: body,
    notificationDetails: notificationDetails,
    payload: payload,
  );

  @override
  Future<void> cancel({required int id}) => _plugin.cancel(id: id);

  @override
  Future<void> cancelAll() => _plugin.cancelAll();
}

/// Платформа напоминаний Linux: планировщика в Desktop Notifications
/// Specification нет, поэтому таймеры живут в процессе, пока приложение
/// запущено, а плагин показывает уведомление в срок.
final class LinuxRestNotificationPlatform implements RestNotificationPlatform {
  LinuxRestNotificationPlatform({
    LinuxNotificationPlugin? plugin,
    DateTime Function()? now,
    Timer Function(Duration duration, void Function() callback)? timerFactory,
  }) : _plugin = plugin ?? _FlutterLinuxNotificationPlugin(),
       _now = now ?? DateTime.now,
       _timerFactory =
           timerFactory ?? ((duration, callback) => Timer(duration, callback));

  final LinuxNotificationPlugin _plugin;
  final DateTime Function() _now;
  final Timer Function(Duration duration, void Function() callback)
  _timerFactory;

  bool _ready = false;

  /// Запланированные напоминания этого процесса: номер, срок и данные для
  /// показа. Таймер удаляется из карты до показа, поэтому диагностика видит
  /// только ещё не сработавшие напоминания.
  final Map<int, _ScheduledNotification> _scheduled =
      <int, _ScheduledNotification>{};

  @override
  bool get isReady => _ready;

  @override
  Map<int, DateTime> get scheduledReminders =>
      Map<int, DateTime>.unmodifiable({
        for (final entry in _scheduled.entries) entry.key: entry.value.at,
      });

  @override
  bool get supportsNativeOffer => false;

  @override
  Future<bool> showOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
  }) async => false;

  @override
  Future<bool> scheduleTestOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
    required Duration delay,
  }) async => false;

  @override
  Future<void> initialize({required VoidCallback onOpen}) async {
    try {
      final initialized = await _plugin.initialize(
        settings: const InitializationSettings(
          linux: LinuxInitializationSettings(defaultActionName: 'Открыть'),
        ),
        onDidReceiveNotificationResponse: (_) => onOpen(),
      );
      _ready = initialized ?? false;
    } on Object catch (error) {
      debugPrint('rest reminders: initialize failed: $error');
      _ready = false;
    }
    if (!_ready) {
      debugPrint('rest reminders: platform did not initialize');
    }
  }

  @override
  Future<bool?> schedule({
    required int id,
    required String title,
    required String body,
    required DateTime at,
    required NotificationDetails details,
    required String payload,
  }) async {
    // Повторный schedule с тем же номером заменяет прежний таймер даже тогда,
    // когда новое время не планируется (часы ушли вперёд или платформа не
    // готова): иначе старый таймер сработал бы вопреки новой раскладке.
    _scheduled.remove(id)?.timer.cancel();
    if (!_ready) {
      return null;
    }
    final now = _now();
    if (!at.isAfter(now)) {
      return null;
    }
    late final _ScheduledNotification scheduled;
    final timer = _timerFactory(at.difference(now), () {
      unawaited(_show(id));
    });
    scheduled = _ScheduledNotification(
      at: at,
      title: title,
      body: body,
      details: details,
      payload: payload,
      timer: timer,
    );
    _scheduled[id] = scheduled;
    return true;
  }

  Future<void> _show(int id) async {
    final scheduled = _scheduled.remove(id);
    if (scheduled == null) {
      return;
    }
    await _ignorePlatformErrors(
      'show',
      () => _plugin.show(
        id: id,
        title: scheduled.title,
        body: scheduled.body,
        notificationDetails: scheduled.details,
        payload: scheduled.payload,
      ),
    );
  }

  @override
  Future<void> clearPreviousRun({required int? keepId}) async {
    // Таймеры живут только в этом процессе, а запуск приложения нажатием на
    // уведомление на Linux не поддерживается (launchedReminderId всегда null),
    // поэтому отдельного keepId сюда не приходит. Перечислить показанные
    // уведомления плагин на Linux не умеет, поэтому снимаем всё, что могло
    // остаться от прошлого запуска.
    _cancelTimers(exceptId: keepId);
    await _ignorePlatformErrors('clear', _plugin.cancelAll);
  }

  @override
  Future<int?> launchedReminderId() async => null;

  @override
  Future<bool> launchedFromNotification() async => false;

  @override
  Future<ReminderStatus> readStatus() async => const ReminderStatus(
    exactAlarms: true,
    notificationsAllowed: true,
    onlyWhileRunning: true,
  );

  @override
  Future<ReminderStatus> requestPermissions() => readStatus();

  @override
  Future<ReminderStatus> requestExactAlarms() => readStatus();

  @override
  Future<ReminderStatus> requestFullScreenIntent() => readStatus();

  @override
  Future<void> cancelAll({int? keepId}) async {
    // В системе нет отложенных уведомлений: плагин показывает их сразу в
    // срок, поэтому отменяются только таймеры. Показанные уведомления не
    // трогаем — их снимают cancel, dismiss и очистка при запуске.
    _cancelTimers(exceptId: keepId);
  }

  @override
  Future<void> cancel({required int id}) async {
    _scheduled.remove(id)?.timer.cancel();
    await _ignorePlatformErrors('cancel', () => _plugin.cancel(id: id));
  }

  void _cancelTimers({int? exceptId}) {
    final ids = _scheduled.keys.where((id) => id != exceptId).toList();
    for (final id in ids) {
      _scheduled.remove(id)?.timer.cancel();
    }
  }

  /// Ошибки плагина (D-Bus, отсутствие сервера уведомлений) не должны ронять
  /// приложение и оставшиеся таймеры.
  Future<void> _ignorePlatformErrors(
    String action,
    Future<void> Function() body,
  ) async {
    try {
      await body();
    } on Object catch (error) {
      debugPrint('rest reminders: $action failed: $error');
    }
  }
}

final class _ScheduledNotification {
  const _ScheduledNotification({
    required this.at,
    required this.title,
    required this.body,
    required this.details,
    required this.payload,
    required this.timer,
  });

  final DateTime at;
  final String title;
  final String body;
  final NotificationDetails details;
  final String payload;
  final Timer timer;
}
