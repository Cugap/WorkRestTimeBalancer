import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/src/labels.dart';
import 'package:work_rest_time_balancer/src/notifications/reminder_status.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notification_platform.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notifications.dart';

import 'fake_rest_notification_platform.dart';

DateTime _at(int hour, int minute) => DateTime(2026, 3, 4, hour, minute);

RestReminder _short(DateTime at, {bool playSound = true}) => RestReminder(
  at: at,
  kind: RestKind.short,
  duration: const Duration(minutes: 3),
  playSound: playSound,
);

void main() {
  late FakeRestNotificationPlatform platform;
  late RestNotifications notifications;

  setUp(() {
    platform = FakeRestNotificationPlatform();
    notifications = RestNotifications(platform: platform);
  });

  group('напоминания через платформу', () {
    test('нажатие на уведомление доходит до оболочки', () async {
      var opened = 0;
      notifications.onOpenRequested = () => opened++;
      await notifications.initialize();

      platform.tap();

      expect(opened, 1);
    });

    test('холодный запуск нажатием виден оболочке', () async {
      platform.launched = true;

      expect(await notifications.launchedFromNotification(), isTrue);
    });

    test('запуск из напоминания не снимает показанное уведомление', () async {
      platform.launched = true;
      platform.launchedId = 5650;

      await notifications.initialize();

      expect(platform.lastKeepId, 5650);
    });

    test('обычный запуск снимает унаследованную раскладку', () async {
      await notifications.initialize();

      expect(platform.lastKeepId, isNull);
    });

    test('ответ снимает и напоминание, которым запустили приложение', () async {
      platform.launched = true;
      platform.launchedId = 5650;
      await notifications.initialize();

      // После догона предложение может получить другой номер: ответ должен
      // снять и его, и запустившее уведомление.
      await notifications.dismiss(_short(_at(9, 31)));

      expect(platform.cancelled, containsAll(<int>[5710, 5650]));
    });

    test('совпадающий номер снимается один раз', () async {
      platform.launched = true;
      platform.launchedId = 5650;
      await notifications.initialize();

      await notifications.dismiss(_short(_at(9, 25)));

      expect(platform.cancelled, [5650]);
    });

    test('текст напоминания собран из вида и длительности отдыха', () async {
      await notifications.schedule(_short(_at(9, 25)));

      final sent = platform.scheduled.single;
      // Текст напоминания — данные, а не поведение: проверяем, что он собран
      // из вида и длительности отдыха, а не конкретную формулировку.
      expect(sent.title, isNotEmpty);
      expect(sent.body, contains(restKindLabel(RestKind.short)));
      expect(
        sent.body,
        contains(formatHoursMinutes(const Duration(minutes: 3))),
      );
      expect(sent.payload, restReminderPayload);
      expect(sent.at, _at(9, 25));
    });

    test('включённый звук оставляет Windows звук по умолчанию', () async {
      await notifications.schedule(_short(_at(9, 25)));

      final details = platform.scheduled.single.details;
      // Без элемента <audio> toast звучит системным звуком по умолчанию.
      expect(details.windows?.audio, isNull);
      expect(details.android?.playSound, isTrue);
      expect(details.android?.silent, isFalse);
    });

    test('выключенный звук делает toast Windows тихим', () async {
      await notifications.schedule(_short(_at(9, 25), playSound: false));

      final details = platform.scheduled.single.details;
      // <audio silent="true"> — иначе Windows играет звук всегда.
      expect(details.windows?.audio, isNotNull);
      expect(details.windows?.audio?.isSilent, isTrue);
      expect(details.android?.silent, isTrue);
    });

    test('Linux-детали оставляют системный звук при включённом звуке', () async {
      await notifications.schedule(_short(_at(9, 25)));

      final details = platform.scheduled.single.details;
      expect(details.linux, isNotNull);
      expect(details.linux!.suppressSound, isFalse);
      // Без sound-name сервер проигрывает стандартный звук уведомлений.
      expect(details.linux!.sound, isNull);
    });

    test('выключенный звук подавляется в Linux-деталях', () async {
      await notifications.schedule(_short(_at(9, 25), playSound: false));

      final details = platform.scheduled.single.details;
      expect(details.linux, isNotNull);
      expect(details.linux!.suppressSound, isTrue);
    });

    test('повторное планирование той же точки сохраняет номер', () async {
      await notifications.schedule(_short(_at(9, 25)));
      await notifications.schedule(_short(_at(9, 25)));

      expect(platform.scheduled, hasLength(2));
      expect(platform.scheduled[0].id, platform.scheduled[1].id);
    });

    test(
      'отмена снимает и показанные, и запланированные напоминания',
      () async {
        await notifications.schedule(_short(_at(9, 25)));

        await notifications.cancelAll();

        expect(platform.cancelAllCalls, 1);
        expect(platform.lastCancelAllKeepId, isNull);
        expect(platform.scheduled, isEmpty);
      },
    );

    test('предложение показывается нативно вместо запланированного', () async {
      await notifications.schedule(_short(_at(9, 25)));
      final sent = platform.scheduled.single;

      await notifications.showOffer(_short(_at(9, 25)));

      expect(platform.cancelled, [sent.id]);
      final shown = platform.shownOffers.single;
      expect(shown.id, sent.id);
      expect(shown.channelId, shortRestChannel.id);
      expect(shown.title, isNotEmpty);
      expect(shown.body, contains(restKindLabel(RestKind.short)));
      expect(shown.playSound, isTrue);
    });

    test('раскладка оставляет напоминание о предложенном отдыхе', () async {
      await notifications.schedule(_short(_at(9, 25)));
      await notifications.schedule(_short(_at(9, 53)));
      final offered = platform.scheduled.first;

      // Раскладка пустеет в момент предложения, но будильник этого
      // напоминания — триггер уведомления, поэтому он должен остаться.
      await notifications.cancelAll(keep: _short(_at(9, 25)));

      expect(platform.lastCancelAllKeepId, offered.id);
      expect(platform.scheduled.map((notification) => notification.id), [
        offered.id,
      ]);
    });

    test('сбой платформы при планировании не срывает ритм', () async {
      platform.scheduleFailure = PlatformException(code: 'unavailable');

      await notifications.schedule(_short(_at(9, 25)));

      expect(platform.scheduled, isEmpty);
    });

    test(
      'снятие отменяет напоминание по номеру и не трогает соседние',
      () async {
        await notifications.schedule(_short(_at(9, 25)));
        await notifications.schedule(_short(_at(9, 53)));
        final dismissedId = platform.scheduled.first.id;

        await notifications.dismiss(_short(_at(9, 25)));

        expect(platform.cancelled, [dismissedId]);
        expect(platform.scheduled.single.at, _at(9, 53));
      },
    );

    test('смена разрешения видна по фактически записанной раскладке', () async {
      platform.status = const ReminderStatus(
        exactAlarms: false,
        notificationsAllowed: true,
      );
      // Раскладки ещё нет: переписывать нечего.
      expect(await notifications.planPrecisionChanged(), isFalse);

      await notifications.schedule(_short(_at(9, 25)));
      expect(await notifications.planPrecisionChanged(), isFalse);

      platform.status = const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
      );
      expect(await notifications.planPrecisionChanged(), isTrue);
    });

    test('разрешения просит и отдаёт та же платформа', () async {
      platform.status = const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: false,
      );

      final status = await notifications.requestPermissions();

      expect(platform.permissionRequests, 1);
      expect(status, platform.status);
    });

    test('сбой чтения разрешений не пугает настройки', () async {
      platform.statusFailure = PlatformException(code: 'unavailable');

      expect(
        await notifications.read(),
        const ReminderStatus(exactAlarms: true, notificationsAllowed: true),
      );
    });

    test('разрешение на точные будильники просится через платформу', () async {
      await notifications.requestExactAlarms();

      expect(platform.exactAlarmRequests, 1);
    });

    test('состояние full-screen intent приходит из платформы', () async {
      platform.status = const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
        fullScreenIntent: FullScreenIntentPermission.denied,
      );

      expect(
        (await notifications.read()).fullScreenIntent,
        FullScreenIntentPermission.denied,
      );
    });

    test('разрешение full-screen intent просится через платформу', () async {
      platform.status = const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
        fullScreenIntent: FullScreenIntentPermission.denied,
      );

      final status = await notifications.requestFullScreenIntent();

      expect(platform.fullScreenIntentRequests, 1);
      expect(status.fullScreenIntent, FullScreenIntentPermission.granted);
    });
  });
}
