import 'package:work_rest_core/work_rest_core.dart';

import '../clock.dart';
import '../notifications/reminder_status.dart';
import '../notifications/rest_notifications.dart';
import 'diagnostics_log.dart';

/// Снимок для экрана диагностики.
final class DiagnosticsSnapshot {
  const DiagnosticsSnapshot({
    required this.day,
    required this.permissions,
    required this.scheduledReminders,
    required this.plannedExactAlarms,
    required this.notificationsReady,
    required this.tickerRunning,
    required this.lastTickAt,
    required this.entries,
  });

  final WorkDaySnapshot day;
  final ReminderStatus? permissions;
  final Map<int, DateTime> scheduledReminders;
  final bool? plannedExactAlarms;
  final bool notificationsReady;
  final bool tickerRunning;
  final DateTime? lastTickAt;
  final List<DiagnosticsEntry> entries;
}

/// Собирает состояние приложения для встроенной диагностики: без adb и
/// системной консоли человек видит, что запланировано, что разрешено и не
/// замораживала ли система фоновый тикер.
final class DiagnosticsController {
  DiagnosticsController({
    required this.engine,
    required this.clock,
    required this.log,
    this.notifications,
    this.reminderStatus,
    required this.tickerRunning,
    required this.lastTickAt,
  });

  final WorkDayEngine engine;
  final Clock clock;
  final DiagnosticsLog log;
  final RestNotifications? notifications;
  final ReminderStatusSource? reminderStatus;
  final bool Function() tickerRunning;
  final DateTime? Function() lastTickAt;

  Future<DiagnosticsSnapshot> snapshot() async {
    ReminderStatus? permissions;
    final source = reminderStatus;
    if (source != null) {
      try {
        permissions = await source.read();
      } on Object catch (error) {
        log.record('не удалось прочитать доступы: $error');
      }
    }
    return DiagnosticsSnapshot(
      day: engine.snapshot(clock.now()),
      permissions: permissions,
      scheduledReminders: notifications?.scheduledReminders ?? const {},
      plannedExactAlarms: notifications?.plannedExactAlarms,
      notificationsReady: notifications?.isReady ?? false,
      tickerRunning: tickerRunning(),
      lastTickAt: lastTickAt(),
      entries: log.entries,
    );
  }

  /// Запланировать тестовое уведомление. Возвращает false, если напоминаний в
  /// приложении нет. Долгая задержка проверяет случай, когда приложение уже
  /// давно в фоне, — именно там полноэкранное намерение может не сработать.
  Future<bool> scheduleTestNotification({
    Duration delay = const Duration(seconds: 10),
  }) async {
    final notifications = this.notifications;
    if (notifications == null) {
      return false;
    }
    await notifications.scheduleTestNotification(delay: delay);
    return true;
  }

  Future<void> clearLog() => log.clear();
}
