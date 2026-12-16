import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/src/diagnostics/diagnostics_controller.dart';
import 'package:work_rest_time_balancer/src/diagnostics/diagnostics_log.dart';
import 'package:work_rest_time_balancer/src/diagnostics/diagnostics_screen.dart';
import 'package:work_rest_time_balancer/src/notifications/reminder_status.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notifications.dart';

import 'fake_clock.dart';
import 'fake_diagnostics_store.dart';
import 'fake_rest_notification_platform.dart';

void main() {
  testWidgets(
    'диагностика показывает состояние, раскладку и тест уведомления',
    (tester) async {
      // Экран длинный; высокий холст строит все секции без прокрутки.
      tester.view.physicalSize = const Size(1000, 3000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      final clock = FakeClock(DateTime(2026, 3, 4, 9));
      final platform = FakeRestNotificationPlatform();
      final notifications = RestNotifications(platform: platform);
      await notifications.initialize();
      final engine = WorkDayEngine(reminders: notifications);
      final log = DiagnosticsLog(
        store: FakeDiagnosticsStore(),
        now: () => clock.now(),
      )..record('старт диагностики');
      final controller = DiagnosticsController(
        engine: engine,
        clock: clock,
        log: log,
        notifications: notifications,
        reminderStatus: const FakeStatus(
          ReminderStatus(
            exactAlarms: true,
            notificationsAllowed: true,
            fullScreenIntent: FullScreenIntentPermission.granted,
            batteryOptimizationsIgnored: true,
          ),
        ),
        tickerRunning: () => true,
        lastTickAt: () => clock.now().subtract(const Duration(seconds: 3)),
      );

      await tester.pumpWidget(
        MaterialApp(home: DiagnosticsScreen(controller: controller)),
      );
      await tester.pump();
      await tester.pump();
      engine.startWorkDay(clock.now());
      await tester.tap(find.byKey(const ValueKey('diagnostics-refresh')));
      await tester.pump();
      await tester.pump();

      expect(find.textContaining('Рабочий день идёт'), findsOneWidget);
      expect(find.text('Тикер: работает'), findsOneWidget);
      expect(find.textContaining('Запланировано сейчас:'), findsOneWidget);
      expect(find.textContaining('старт диагностики'), findsOneWidget);

      await tester.tap(
        find.byKey(const ValueKey('diagnostics-test-notification')),
      );
      await tester.pump();
      await tester.pump();

      // Тест идёт тем же нативным путём, что настоящее предложение строгого
      // режима, а не через запланированное уведомление плагина.
      expect(
        platform.scheduled.any(
          (notification) =>
              notification.id == RestNotifications.testNotificationId,
        ),
        isFalse,
      );
      expect(platform.scheduledTestOffers, hasLength(1));
      final testOffer = platform.scheduledTestOffers.single;
      expect(testOffer.offer.id, RestNotifications.testNotificationId);
      expect(testOffer.delay, const Duration(seconds: 10));
      expect(
        find.byKey(const ValueKey('diagnostics-test-scheduled')),
        findsOneWidget,
      );
    },
  );

  testWidgets(
    'диагностика честно показывает напоминания только при запущенном приложении',
    (tester) async {
      final clock = FakeClock(DateTime(2026, 3, 4, 9));
      final engine = WorkDayEngine();
      final log = DiagnosticsLog(
        store: FakeDiagnosticsStore(),
        now: () => clock.now(),
      );
      final controller = DiagnosticsController(
        engine: engine,
        clock: clock,
        log: log,
        reminderStatus: const FakeStatus(
          ReminderStatus(
            exactAlarms: true,
            notificationsAllowed: true,
            onlyWhileRunning: true,
          ),
        ),
        tickerRunning: () => false,
        lastTickAt: () => null,
      );

      await tester.pumpWidget(
        MaterialApp(home: DiagnosticsScreen(controller: controller)),
      );
      await tester.pump();
      await tester.pump();

      expect(
        find.text('Напоминания работают только при запущенном приложении'),
        findsOneWidget,
      );
      expect(find.text('Точные будильники: есть'), findsNothing);
      expect(
        find.byKey(const ValueKey('diagnostics-exact-alarms')),
        findsNothing,
      );
    },
  );
}

/// Источник доступов для диагностики.
final class FakeStatus implements ReminderStatusSource {
  const FakeStatus(this.status);

  final ReminderStatus status;

  @override
  Future<ReminderStatus> read() async => status;

  @override
  Future<ReminderStatus> requestExactAlarms() async => status;

  @override
  Future<ReminderStatus> requestFullScreenIntent() async => status;
}
