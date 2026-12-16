import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_time_balancer/src/notifications/linux_rest_notification_platform.dart';
import 'package:work_rest_time_balancer/src/notifications/reminder_status.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notification_platform.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notifications.dart';

import 'fake_clock.dart';

/// Дать выполниться асинхронной работе, запущенной таймером или подпиской.
Future<void> settle() => Future<void>.delayed(Duration.zero);

/// Платформа с управляемыми часами и таймерами.
Future<({
  FakeLinuxNotificationPlugin plugin,
  FakeClock clock,
  ManualTimerFactory timers,
  LinuxRestNotificationPlatform platform,
})>
_createPlatform() async {
  final plugin = FakeLinuxNotificationPlugin();
  final clock = FakeClock(DateTime(2026, 3, 4, 9));
  final timers = ManualTimerFactory();
  final platform = LinuxRestNotificationPlatform(
    plugin: plugin,
    now: clock.now,
    timerFactory: timers.call,
  );
  await platform.initialize(onOpen: () {});
  return (
    plugin: plugin,
    clock: clock,
    timers: timers,
    platform: platform,
  );
}

void main() {
  group('Linux-платформа напоминаний', () {
    test('initialize передаёт Linux-настройки и открывает экран по нажатию', () async {
      final plugin = FakeLinuxNotificationPlugin();
      final platform = LinuxRestNotificationPlatform(plugin: plugin);
      var opened = 0;

      await platform.initialize(onOpen: () => opened++);

      expect(platform.isReady, isTrue);
      final settings = plugin.initializedSettings;
      expect(settings, isNotNull);
      expect(settings!.linux, isNotNull);
      expect(settings.linux!.defaultActionName, 'Открыть');
      expect(settings.android, isNull);
      expect(settings.windows, isNull);

      plugin.tap();
      expect(opened, 1);
    });

    test('напоминание показывается в срок с теми же данными', () async {
      final (:plugin, :clock, :timers, :platform) = await _createPlatform();
      final at = DateTime(2026, 3, 4, 9, 25);
      const title = 'Пора отдохнуть';
      const body = 'Короткий отдых · 3 мин';
      final details = NotificationDetails(
        linux: LinuxNotificationDetails(suppressSound: true),
      );
      const payload = 'rest:offer';

      final result = await platform.schedule(
        id: 41,
        title: title,
        body: body,
        at: at,
        details: details,
        payload: payload,
      );

      expect(result, isTrue);
      expect(platform.scheduledReminders, {41: at});
      final timer = timers.timers.single;
      expect(timer.duration, const Duration(minutes: 25));
      expect(timer.isActive, isTrue);
      expect(plugin.shown, isEmpty);

      clock.advance(const Duration(minutes: 25));
      timer.fire();
      await settle();

      expect(platform.scheduledReminders, isEmpty);
      final shown = plugin.shown.single;
      expect(shown.id, 41);
      expect(shown.title, title);
      expect(shown.body, body);
      expect(shown.details, same(details));
      expect(shown.payload, payload);
    });

    test('прошедшее время не планируется', () async {
      final (:plugin, :timers, :platform, :clock) = await _createPlatform();
      clock.advance(const Duration(minutes: 50));
      final result = await platform.schedule(
        id: 7,
        title: 'Пора отдохнуть',
        body: 'Короткий отдых · 3 мин',
        at: DateTime(2026, 3, 4, 9, 50),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );

      expect(result, isNull);
      expect(platform.scheduledReminders, isEmpty);
      expect(timers.timers, isEmpty);
      expect(plugin.shown, isEmpty);
    });

    test('прошедшее время снимает прежний таймер того же номера', () async {
      final (:plugin, :timers, :platform, :clock) = await _createPlatform();
      await platform.schedule(
        id: 7,
        title: 'Пора отдохнуть',
        body: 'первое',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );
      clock.advance(const Duration(minutes: 30));

      final result = await platform.schedule(
        id: 7,
        title: 'Пора отдохнуть',
        body: 'второе',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );

      expect(result, isNull);
      expect(platform.scheduledReminders, isEmpty);
      expect(timers.timers.single.isActive, isFalse);
      timers.timers.single.fire();
      await settle();
      expect(plugin.shown, isEmpty);
    });

    test('неготовая платформа снимает прежний таймер того же номера', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();
      await platform.schedule(
        id: 9,
        title: 'Пора отдохнуть',
        body: 'первое',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );
      plugin.initializeFailure = Exception('D-Bus unavailable');
      await platform.initialize(onOpen: () {});
      expect(platform.isReady, isFalse);

      final result = await platform.schedule(
        id: 9,
        title: 'Пора отдохнуть',
        body: 'второе',
        at: DateTime(2026, 3, 4, 9, 30),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );

      expect(result, isNull);
      expect(platform.scheduledReminders, isEmpty);
      expect(timers.timers.single.isActive, isFalse);
    });

    test('повторное планирование заменяет таймер', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();

      await platform.schedule(
        id: 7,
        title: 'Пора отдохнуть',
        body: 'первое',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );
      await platform.schedule(
        id: 7,
        title: 'Пора отдохнуть',
        body: 'второе',
        at: DateTime(2026, 3, 4, 9, 30),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );

      expect(platform.scheduledReminders, {
        7: DateTime(2026, 3, 4, 9, 30),
      });
      expect(timers.timers, hasLength(2));
      expect(timers.timers[0].isActive, isFalse);
      expect(timers.timers[1].isActive, isTrue);
      expect(timers.timers[1].duration, const Duration(minutes: 30));

      timers.timers[0].fire();
      await settle();
      expect(plugin.shown, isEmpty);

      timers.timers[1].fire();
      await settle();
      expect(plugin.shown.single.body, 'второе');
      expect(plugin.shown, hasLength(1));
      expect(platform.scheduledReminders, isEmpty);
    });

    test('cancel снимает таймер и показанное уведомление', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();
      await platform.schedule(
        id: 5,
        title: 'Пора отдохнуть',
        body: 'Короткий отдых · 3 мин',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );

      await platform.cancel(id: 5);

      expect(platform.scheduledReminders, isEmpty);
      expect(plugin.cancelCalls, [5]);
      final timer = timers.timers.single;
      expect(timer.isActive, isFalse);
      timer.fire();
      await settle();
      expect(plugin.shown, isEmpty);
    });

    test('cancelAll сохраняет таймер keepId', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();
      for (final id in [1, 2]) {
        await platform.schedule(
          id: id,
          title: 'Пора отдохнуть',
          body: 'Короткий отдых · 3 мин',
          at: DateTime(2026, 3, 4, 9, id == 1 ? 25 : 30),
          details: const NotificationDetails(
            linux: LinuxNotificationDetails(),
          ),
          payload: 'rest:offer',
        );
      }

      await platform.cancelAll(keepId: 2);

      expect(platform.scheduledReminders.keys, [2]);
      expect(timers.timers[0].isActive, isFalse);
      expect(timers.timers[1].isActive, isTrue);
      expect(plugin.cancelCalls, isEmpty);
      expect(plugin.cancelAllCalls, 0);

      timers.timers[0].fire();
      await settle();
      expect(plugin.shown, isEmpty);

      timers.timers[1].fire();
      await settle();
      expect(plugin.shown.single.id, 2);
    });

    test('cancelAll не трогает уже показанные уведомления', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();
      for (final id in [3, 4]) {
        await platform.schedule(
          id: id,
          title: 'Пора отдохнуть',
          body: id == 3 ? 'первое' : 'второе',
          at: DateTime(2026, 3, 4, 9, id == 3 ? 25 : 40),
          details: const NotificationDetails(
            linux: LinuxNotificationDetails(),
          ),
          payload: 'rest:offer',
        );
      }
      timers.timers[0].fire();
      await settle();
      expect(plugin.shown, hasLength(1));

      await platform.cancelAll();

      expect(timers.timers[1].isActive, isFalse);
      expect(plugin.cancelCalls, isEmpty);
      expect(plugin.cancelAllCalls, 0);
      expect(plugin.shown, hasLength(1));
      expect(platform.scheduledReminders, isEmpty);
      timers.timers[1].fire();
      await settle();
      expect(plugin.shown, hasLength(1));
    });

    test('clearPreviousRun снимает хвосты прошлого запуска', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();
      await platform.schedule(
        id: 1,
        title: 'Пора отдохнуть',
        body: 'Короткий отдых · 3 мин',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );

      await platform.clearPreviousRun(keepId: null);

      expect(platform.scheduledReminders, isEmpty);
      expect(timers.timers.single.isActive, isFalse);
      expect(plugin.cancelAllCalls, 1);
    });

    test('ошибки плагина при показе не роняют остальные таймеры', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();
      plugin.showFailure = Exception('D-Bus unavailable');
      for (final id in [1, 2]) {
        await platform.schedule(
          id: id,
          title: 'Пора отдохнуть',
          body: 'Короткий отдых · 3 мин',
          at: DateTime(2026, 3, 4, 9, id == 1 ? 25 : 26),
          details: const NotificationDetails(
            linux: LinuxNotificationDetails(),
          ),
          payload: 'rest:offer',
        );
      }

      timers.timers[0].fire();
      await settle();
      expect(plugin.shown, isEmpty);
      expect(platform.scheduledReminders.keys, [2]);

      plugin.showFailure = null;
      timers.timers[1].fire();
      await settle();
      expect(plugin.shown.single.id, 2);
      expect(platform.scheduledReminders, isEmpty);
    });

    test('ошибки плагина при отмене и очистке проглатываются', () async {
      final (:plugin, :timers, :platform, clock: _) = await _createPlatform();
      await platform.schedule(
        id: 8,
        title: 'Пора отдохнуть',
        body: 'Короткий отдых · 3 мин',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );

      plugin
        ..cancelFailure = Exception('D-Bus unavailable')
        ..cancelAllFailure = Exception('no notification server');
      await platform.cancel(id: 8);
      await platform.clearPreviousRun(keepId: null);

      expect(plugin.cancelCalls, [8]);
      expect(plugin.cancelAllCalls, 1);
      expect(platform.scheduledReminders, isEmpty);
      expect(timers.timers.single.isActive, isFalse);
    });

    test('ошибка инициализации плагина не роняет приложение', () async {
      final clock = FakeClock(DateTime(2026, 3, 4, 9));
      final timers = ManualTimerFactory();
      final plugin = FakeLinuxNotificationPlugin()
        ..initializeFailure = Exception('D-Bus unavailable');
      final platform = LinuxRestNotificationPlatform(
        plugin: plugin,
        now: clock.now,
        timerFactory: timers.call,
      );

      await platform.initialize(onOpen: () {});

      expect(platform.isReady, isFalse);
      final result = await platform.schedule(
        id: 1,
        title: 'Пора отдохнуть',
        body: 'Короткий отдых · 3 мин',
        at: DateTime(2026, 3, 4, 9, 25),
        details: const NotificationDetails(linux: LinuxNotificationDetails()),
        payload: 'rest:offer',
      );
      expect(result, isNull);
      expect(platform.scheduledReminders, isEmpty);
      expect(timers.timers, isEmpty);
    });

    test('запуск из уведомления на Linux не поддерживается', () async {
      final plugin = FakeLinuxNotificationPlugin();
      final platform = LinuxRestNotificationPlatform(plugin: plugin);

      expect(await platform.launchedFromNotification(), isFalse);
      expect(await platform.launchedReminderId(), isNull);
      expect(plugin.initializeCalls, 0);
    });

    test('Linux сообщает честный статус напоминаний', () async {
      final plugin = FakeLinuxNotificationPlugin();
      final platform = LinuxRestNotificationPlatform(plugin: plugin);
      const status = ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
        onlyWhileRunning: true,
      );

      expect(platform.supportsNativeOffer, isFalse);
      expect(await platform.readStatus(), status);
      expect(await platform.requestPermissions(), status);
      expect(await platform.requestExactAlarms(), status);
      expect(await platform.requestFullScreenIntent(), status);
      expect(
        await platform.showOfferNotification(
          id: 1,
          channelId: 'rest_short',
          title: 't',
          body: 'b',
          playSound: true,
        ),
        isFalse,
      );
      expect(
        await platform.scheduleTestOfferNotification(
          id: 1,
          channelId: 'rest_short',
          title: 't',
          body: 'b',
          playSound: true,
          delay: const Duration(seconds: 1),
        ),
        isFalse,
      );
      expect(plugin.cancelAllCalls, 0);
      expect(plugin.shown, isEmpty);
    });
  });

  group('Linux в композиции напоминаний', () {
    test('по умолчанию на Linux выбирается Linux-платформа', () async {
      debugDefaultTargetPlatformOverride = TargetPlatform.linux;
      try {
        expect(
          defaultRestNotificationPlatform(),
          isA<LinuxRestNotificationPlatform>(),
        );
        final notifications = RestNotifications();
        expect((await notifications.read()).onlyWhileRunning, isTrue);
      } finally {
        debugDefaultTargetPlatformOverride = null;
      }
    });

    test('на Android и Windows остаётся прежняя платформа', () {
      for (final target in [
        TargetPlatform.android,
        TargetPlatform.windows,
      ]) {
        debugDefaultTargetPlatformOverride = target;
        try {
          expect(
            defaultRestNotificationPlatform(),
            isA<PluginRestNotificationPlatform>(),
          );
        } finally {
          debugDefaultTargetPlatformOverride = null;
        }
      }
    });

    test('нажатие на Linux-уведомление доходит до оболочки', () async {
      final plugin = FakeLinuxNotificationPlugin();
      final platform = LinuxRestNotificationPlatform(plugin: plugin);
      final notifications = RestNotifications(platform: platform);
      var opened = 0;
      notifications.onOpenRequested = () => opened++;

      await notifications.initialize();
      plugin.tap();

      expect(opened, 1);
      expect(plugin.cancelAllCalls, 1);
    });

    test('тестовое напоминание на Linux идёт таймером и срабатывает', () async {
      final plugin = FakeLinuxNotificationPlugin();
      final clock = FakeClock(DateTime.now());
      final timers = ManualTimerFactory();
      final platform = LinuxRestNotificationPlatform(
        plugin: plugin,
        now: clock.now,
        timerFactory: timers.call,
      );
      final notifications = RestNotifications(platform: platform);

      await notifications.initialize();
      await notifications.scheduleTestNotification(
        delay: const Duration(seconds: 10),
      );

      expect(plugin.shown, isEmpty);
      expect(
        notifications.scheduledReminders.keys,
        contains(RestNotifications.testNotificationId),
      );
      final timer = timers.timers.single;
      // Срок считается от DateTime.now() внутри адаптера, а часы платформы
      // остановлены в момент создания: задержка должна быть около заданной.
      expect(timer.duration, greaterThanOrEqualTo(const Duration(seconds: 9)));
      expect(timer.duration, lessThanOrEqualTo(const Duration(seconds: 11)));

      timer.fire();
      await settle();

      final shown = plugin.shown.single;
      expect(shown.id, RestNotifications.testNotificationId);
      expect(shown.title, isNotEmpty);
      expect(shown.body, isNotEmpty);
      expect(shown.payload, restReminderPayload);
      expect(shown.details?.linux, isNotNull);
      expect(shown.details?.linux?.suppressSound, isFalse);
      expect(notifications.scheduledReminders, isEmpty);
    });
  });
}

/// Операции плагина уведомлений, запоминающего вызовы вместо D-Bus.
final class FakeLinuxNotificationPlugin implements LinuxNotificationPlugin {
  InitializationSettings? initializedSettings;
  DidReceiveNotificationResponseCallback? onResponse;
  bool? initializeResult = true;
  Object? initializeFailure;
  Object? showFailure;
  Object? cancelFailure;
  Object? cancelAllFailure;
  int initializeCalls = 0;
  int cancelAllCalls = 0;
  final List<int> cancelCalls = <int>[];
  final List<ShownLinuxNotification> shown = <ShownLinuxNotification>[];

  void tap() {
    onResponse?.call(
      const NotificationResponse(
        id: 1,
        payload: 'rest:offer',
        notificationResponseType:
            NotificationResponseType.selectedNotification,
      ),
    );
  }

  @override
  Future<bool?> initialize({
    required InitializationSettings settings,
    DidReceiveNotificationResponseCallback? onDidReceiveNotificationResponse,
  }) async {
    initializeCalls++;
    initializedSettings = settings;
    onResponse = onDidReceiveNotificationResponse;
    final failure = initializeFailure;
    if (failure != null) {
      throw failure;
    }
    return initializeResult;
  }

  @override
  Future<void> show({
    required int id,
    String? title,
    String? body,
    NotificationDetails? notificationDetails,
    String? payload,
  }) async {
    final failure = showFailure;
    if (failure != null) {
      throw failure;
    }
    shown.add(
      ShownLinuxNotification(
        id: id,
        title: title,
        body: body,
        details: notificationDetails,
        payload: payload,
      ),
    );
  }

  @override
  Future<void> cancel({required int id}) async {
    cancelCalls.add(id);
    final failure = cancelFailure;
    if (failure != null) {
      throw failure;
    }
  }

  @override
  Future<void> cancelAll() async {
    cancelAllCalls++;
    final failure = cancelAllFailure;
    if (failure != null) {
      throw failure;
    }
  }
}

final class ShownLinuxNotification {
  const ShownLinuxNotification({
    required this.id,
    required this.title,
    required this.body,
    required this.details,
    required this.payload,
  });

  final int id;
  final String? title;
  final String? body;
  final NotificationDetails? details;
  final String? payload;
}

/// Управляемая замена [Timer] для проверки сроков без ожидания.
final class ManualTimerFactory {
  final List<ManualTimer> timers = <ManualTimer>[];

  Timer call(Duration duration, void Function() callback) {
    final timer = ManualTimer(duration: duration, callback: callback);
    timers.add(timer);
    return timer;
  }
}

final class ManualTimer implements Timer {
  ManualTimer({required this.duration, required this.callback});

  final Duration duration;
  final void Function() callback;
  bool _active = true;

  @override
  bool get isActive => _active;

  @override
  int get tick => 0;

  @override
  void cancel() => _active = false;

  /// Сымитировать наступление срока: неактивный таймер ничего не делает.
  void fire() {
    if (!_active) {
      return;
    }
    _active = false;
    callback();
  }
}
