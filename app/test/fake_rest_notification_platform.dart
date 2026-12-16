import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:work_rest_time_balancer/src/notifications/reminder_status.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notification_platform.dart';

/// Уведомление, дошедшее до платформы: то, что плагин запланировал бы в
/// системе. Тесты проверяют именно его, потому что на машине без Android и
/// Windows системного планировщика нет.
final class SentNotification {
  const SentNotification({
    required this.id,
    required this.title,
    required this.body,
    required this.at,
    required this.details,
    required this.payload,
  });

  final int id;
  final String title;
  final String body;
  final DateTime at;
  final NotificationDetails details;
  final String payload;
}

/// Напоминание, показанное раннером нативно, в обход запланированного
/// уведомления.
final class ShownOffer {
  const ShownOffer({
    required this.id,
    required this.channelId,
    required this.title,
    required this.body,
    required this.playSound,
  });

  final int id;
  final String channelId;
  final String title;
  final String body;
  final bool playSound;
}

/// Платформа напоминаний, которая запоминает вызовы вместо системных
/// уведомлений. Нажатие и холодный запуск моделируются вручную.
final class FakeRestNotificationPlatform implements RestNotificationPlatform {
  VoidCallback? onOpen;
  bool launched = false;
  ReminderStatus status = const ReminderStatus(
    exactAlarms: true,
    notificationsAllowed: true,
  );
  int permissionRequests = 0;
  int exactAlarmRequests = 0;
  int fullScreenIntentRequests = 0;
  int cancelAllCalls = 0;
  int? lastKeepId;
  int? lastCancelAllKeepId;
  int? launchedId = 5650;
  final List<int> cancelled = <int>[];
  final List<SentNotification> scheduled = <SentNotification>[];
  Object? scheduleFailure;
  Object? statusFailure;

  @override
  bool get isReady => true;

  @override
  Map<int, DateTime> get scheduledReminders => {
    for (final notification in scheduled) notification.id: notification.at,
  };

  @override
  bool supportsNativeOffer = true;

  final List<ShownOffer> shownOffers = <ShownOffer>[];

  /// Тестовые напоминания, запланированные нативным путём: предложение и
  /// задержка.
  final List<({ShownOffer offer, Duration delay})> scheduledTestOffers =
      <({ShownOffer offer, Duration delay})>[];

  @override
  Future<bool> showOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
  }) async {
    shownOffers.add(
      ShownOffer(
        id: id,
        channelId: channelId,
        title: title,
        body: body,
        playSound: playSound,
      ),
    );
    return true;
  }

  @override
  Future<bool> scheduleTestOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
    required Duration delay,
  }) async {
    scheduledTestOffers.add((
      offer: ShownOffer(
        id: id,
        channelId: channelId,
        title: title,
        body: body,
        playSound: playSound,
      ),
      delay: delay,
    ));
    return true;
  }

  /// Нажатие на уведомление так, как его вызывает система.
  void tap() => onOpen?.call();

  @override
  Future<void> initialize({required VoidCallback onOpen}) async {
    this.onOpen = onOpen;
  }

  @override
  Future<void> clearPreviousRun({required int? keepId}) async {
    lastKeepId = keepId;
  }

  @override
  Future<bool> launchedFromNotification() async => launched;

  @override
  Future<int?> launchedReminderId() async => launched ? launchedId : null;

  @override
  Future<ReminderStatus> readStatus() async {
    final failure = statusFailure;
    if (failure != null) {
      throw failure;
    }
    return status;
  }

  @override
  Future<ReminderStatus> requestPermissions() async {
    permissionRequests++;
    return readStatus();
  }

  @override
  Future<ReminderStatus> requestExactAlarms() async {
    exactAlarmRequests++;
    return readStatus();
  }

  @override
  Future<ReminderStatus> requestFullScreenIntent() async {
    fullScreenIntentRequests++;
    // Фейк моделирует согласие человека в системном диалоге.
    status = ReminderStatus(
      exactAlarms: status.exactAlarms,
      notificationsAllowed: status.notificationsAllowed,
      fullScreenIntent: FullScreenIntentPermission.granted,
      batteryOptimizationsIgnored: status.batteryOptimizationsIgnored,
      onlyWhileRunning: status.onlyWhileRunning,
      oemBackgroundHint: status.oemBackgroundHint,
    );
    return readStatus();
  }

  @override
  Future<void> cancelAll({int? keepId}) async {
    cancelAllCalls++;
    lastCancelAllKeepId = keepId;
    scheduled.removeWhere((notification) => notification.id != keepId);
  }

  @override
  Future<void> cancel({required int id}) async {
    cancelled.add(id);
    scheduled.removeWhere((notification) => notification.id == id);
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
    final failure = scheduleFailure;
    if (failure != null) {
      throw failure;
    }
    scheduled.add(
      SentNotification(
        id: id,
        title: title,
        body: body,
        at: at,
        details: details,
        payload: payload,
      ),
    );
    return status.exactAlarms;
  }
}
