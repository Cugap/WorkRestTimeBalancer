import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/main.dart';
import 'package:work_rest_time_balancer/src/desktop/autostart.dart';
import 'package:work_rest_time_balancer/src/desktop/desktop_shell.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notification_platform.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notifications.dart';
import 'package:work_rest_time_balancer/src/persistence.dart';
import 'package:work_rest_time_balancer/src/rest_screen.dart';

import 'fake_clock.dart';
import 'fake_document_store.dart';
import 'fake_keep_screen_on_port.dart';
import 'fake_rest_notification_platform.dart';
import 'fake_strict_background_port.dart';
import 'fake_strict_hold_port.dart';

/// Меню трея, которое только считает обновления: живой значок тесту не нужен.
final class _FakeTrayMenu implements TrayMenuRefresher {
  int refreshes = 0;

  @override
  Future<void> refresh() async => refreshes++;
}

/// Автозапуск, который ничего не пишет в систему.
final class _NoopAutostart implements AutostartPort {
  @override
  Future<bool> isEnabled() async => false;

  @override
  Future<bool> setEnabled(bool enabled) async => true;
}

void main() {
  late FakeClock clock;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
  });

  Finder key(String value) => find.byKey(ValueKey(value));

  /// Спрятать приложение так, как это делает система: экранные тикеры
  /// останавливаются, строгий тикер оболочки — нет.
  void hideApp(WidgetTester tester) {
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
  }

  void showApp(WidgetTester tester) {
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
  }

  testWidgets('строгий режим включает foreground-сервис и выключает его на '
      'паузе', (tester) async {
    final port = FakeStrictBackgroundPort();
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, strictBackground: port),
    );
    await tester.pump();
    await tester.tap(key('command-start'));
    await tester.pump();
    await tester.pump();

    expect(port.calls.last, isTrue, reason: 'день пошёл — сервис запущен');

    await tester.tap(key('command-pause'));
    await tester.pump();
    await tester.pump();

    expect(port.calls.last, isFalse, reason: 'на паузе сервис не нужен');
  });

  testWidgets('в скрытом окне строгий тикер замечает предложение, сохраняет '
      'документ, обновляет меню трея и открывает экран отдыха', (tester) async {
    final store = FakeDocumentStore();
    final session = await WorkDaySession.restore(store);
    final engine = session.engine;
    final now = clock.now();
    engine.updateSettings(
      now,
      engine.snapshot(now).settings.copyWith(strictMode: true),
    );
    engine.startWorkDay(now);
    final tray = _FakeTrayMenu();

    await tester.pumpWidget(
      WorkRestApp(session: session, clock: clock, trayMenu: tray),
    );
    await tester.pump();
    hideApp(tester);
    await tester.pump();
    final writesBefore = store.writes;
    final refreshesBefore = tray.refreshes;

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();

    expect(
      engine.document().journal.map((event) => event.type),
      contains(WorkDayEventType.restOffered),
    );
    expect(
      store.writes,
      greaterThan(writesBefore),
      reason: 'новое событие журнала сохранено',
    );
    expect(
      tray.refreshes,
      greaterThan(refreshesBefore),
      reason: 'меню трея пересобрано по новому состоянию',
    );

    // Кадры в тесте на паузе не строятся, поэтому маршрут проверяем после
    // возврата — в реальном скрытом окне Flutter продолжает рисовать.
    showApp(tester);
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    expect(find.byType(RestScreen), findsOneWidget);
  });

  testWidgets('включение строгого режима в настройках запускает тикер, и он '
      'работает в скрытом окне', (tester) async {
    final engine = WorkDayEngine();
    await tester.pumpWidget(WorkRestApp(engine: engine, clock: clock));
    await tester.tap(key('command-start'));
    await tester.pump();

    await tester.tap(key('open-settings-screen'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.ensureVisible(key('settings-strict-mode'));
    await tester.tap(key('settings-strict-mode'));
    await tester.pump();

    expect(
      engine.snapshot(clock.now()).settings.strictModeActive,
      isTrue,
      reason: 'переключатель применился сразу',
    );

    hideApp(tester);
    await tester.pump();
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();

    expect(
      engine.document().journal.map((event) => event.type),
      contains(WorkDayEventType.restOffered),
      reason: 'в скрытом окне день догнал время только благодаря тикеру',
    );

    showApp(tester);
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    expect(find.byType(RestScreen), findsOneWidget);
  });

  testWidgets('строгий тикер показывает новое предложение нативно ровно один '
      'раз', (tester) async {
    final platform = FakeRestNotificationPlatform();
    final notifications = RestNotifications(platform: platform);
    await notifications.initialize();
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
      reminders: notifications,
    );
    engine.startWorkDay(clock.now());

    await tester.pumpWidget(
      WorkRestApp(
        session: WorkDaySession.inMemory(engine),
        clock: clock,
        notifications: notifications,
      ),
    );
    await tester.pump();
    hideApp(tester);
    await tester.pump();

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();

    expect(platform.shownOffers, hasLength(1));
    expect(platform.shownOffers.single.channelId, shortRestChannel.id);

    await tester.pump(const Duration(seconds: 1));
    expect(
      platform.shownOffers,
      hasLength(1),
      reason: 'одно предложение — один нативный показ',
    );
  });

  testWidgets('экран, открытый уведомлением, не дублируется тикером; закрытый '
      'человеком экран не открывается до нового предложения', (tester) async {
    final platform = FakeRestNotificationPlatform();
    final notifications = RestNotifications(platform: platform);
    await notifications.initialize();
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
      reminders: notifications,
    );
    engine.startWorkDay(clock.now());
    clock.advance(const Duration(minutes: 25));
    engine.snapshot(clock.now());

    await tester.pumpWidget(
      WorkRestApp(
        session: WorkDaySession.inMemory(engine),
        clock: clock,
        notifications: notifications,
      ),
    );
    await tester.pump();
    await tester.pump();

    // Нажатие на уведомление открывает предложение раньше второго тика
    // оболочки.
    platform.tap();
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(seconds: 1));
    expect(find.byType(RestScreen), findsOneWidget);

    // Человек закрывает экран, пока предложение ещё висит.
    await tester.tap(key('rest-screen-close'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(seconds: 1));
    expect(find.byType(RestScreen), findsNothing);

    await tester.pump(const Duration(seconds: 2));
    expect(
      find.byType(RestScreen),
      findsNothing,
      reason: 'то же предложение не переоткрывается',
    );

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
    expect(
      find.byType(RestScreen),
      findsNothing,
      reason: 'без удержания окно отдыха не переоткрывается',
    );
  });

  testWidgets('в скрытом окне тикер ведёт и удержание экрана: предложение, '
      'отдых, конец отдыха', (tester) async {
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
    );
    final screenOn = FakeKeepScreenOnPort();
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, keepScreenOn: screenOn),
    );
    await tester.tap(key('command-start'));
    await tester.pump();
    hideApp(tester);
    await tester.pump();

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    expect(screenOn.enabled, isTrue, reason: 'экран нужен в предложении');

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));
    expect(engine.document().journal.last.type, WorkDayEventType.restStarted);
    expect(screenOn.enabled, isTrue, reason: 'экран нужен во время отдыха');

    clock.advance(const Duration(minutes: 3));
    await tester.pump(const Duration(seconds: 1));
    expect(engine.document().journal.last.type, WorkDayEventType.restFinished);
    expect(screenOn.enabled, isFalse, reason: 'отдых кончился');
  });

  testWidgets('возврат приложения к жизни пересчитывает тикер после смены фазы '
      'дня', (tester) async {
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
    );
    engine.startWorkDay(clock.now());
    // День на паузе: на старте приложения тикер не нужен.
    engine.pause(clock.now());
    await tester.pumpWidget(WorkRestApp(engine: engine, clock: clock));
    await tester.pump();

    hideApp(tester);
    await tester.pump();

    // Пока приложение было в фоне, день возобновили. Экранные тикеры стоят;
    // вернуть строгий тикер обязан обработчик возврата.
    engine.resume(clock.now());
    showApp(tester);
    await tester.pump();
    hideApp(tester);
    await tester.pump();

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    expect(
      engine.document().journal.map((event) => event.type),
      contains(WorkDayEventType.restOffered),
      reason: 'тикер возобновился на возврате и догнал время',
    );
  });

  testWidgets('на Windows закрытый экран предложения открывается заново на '
      'отдыхе и сразу удерживается', (tester) async {
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
    );
    final port = FakeStrictHoldPort();
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, strictHold: port),
    );
    await tester.tap(key('command-start'));
    await tester.pump();

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();
    expect(find.byType(RestScreen), findsOneWidget);

    // В предложении удержания ещё нет, экран можно закрыть.
    await tester.tap(key('rest-screen-close'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(seconds: 1));
    expect(find.byType(RestScreen), findsNothing);

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
    expect(
      find.byType(RestScreen),
      findsOneWidget,
      reason: 'удержанное окно не должно остаться на экране работы',
    );
    expect(port.calls, [true]);
    expect(key('rest-screen-close'), findsNothing);
  });

  testWidgets('на Linux строгий тикер удерживает окно, переоткрывает закрытый '
      'экран отдыха и снимает удержание по «Закончить сейчас»', (tester) async {
    debugDefaultTargetPlatformOverride = TargetPlatform.linux;
    const windowChannel = MethodChannel('work_rest/desktop');
    final channelCalls = <MethodCall>[];
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(windowChannel, (call) async {
          channelCalls.add(call);
          return null;
        });
    addTearDown(() {
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(windowChannel, null);
    });
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
    );
    final shell = DesktopShell(
      engine: engine,
      clock: clock,
      platform: TargetPlatform.linux,
      autostart: _NoopAutostart(),
      trayHostProbe: () async => true,
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, desktop: shell),
    );
    await tester.tap(key('command-start'));
    await tester.pump();

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();
    expect(find.byType(RestScreen), findsOneWidget);

    // В предложении удержания ещё нет, экран можно закрыть.
    await tester.tap(key('rest-screen-close'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(seconds: 1));
    expect(find.byType(RestScreen), findsNothing);
    expect(
      channelCalls.where((call) => call.method == 'setStrictHold'),
      isEmpty,
    );

    // Через 15 секунд строгий отдых начинается сам: экран открывается заново
    // и удерживается, закрыть его крестиком нельзя.
    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();
    await tester.pump();

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
    expect(
      find.byType(RestScreen),
      findsOneWidget,
      reason: 'на Linux удержанное окно показывает экран отдыха, а не работу',
    );
    expect(
      channelCalls.where(
        (call) => call.method == 'setStrictHold' && call.arguments == true,
      ),
      hasLength(1),
    );
    expect(
      key('rest-screen-close'),
      findsNothing,
      reason: 'удержанный отдых на Linux нельзя закрыть крестиком',
    );

    // «Закончить сейчас» снимает удержание и возвращает к работе.
    await tester.tap(key('rest-command-finishRest'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(milliseconds: 400));

    expect(
      channelCalls
          .where((call) => call.method == 'setStrictHold')
          .map((call) => call.arguments),
      [true, false],
      reason: 'завершение отдыха снимает удержание окна',
    );
    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
    debugDefaultTargetPlatformOverride = null;
  });

  testWidgets('удержание окна включается на автостарте и снимается кнопкой '
      '«Закончить сейчас»', (tester) async {
    final engine = WorkDayEngine(
      settings: const RhythmSettings(strictMode: true),
    );
    final port = FakeStrictHoldPort();
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, strictHold: port),
    );
    await tester.tap(key('command-start'));
    await tester.pump();

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();
    expect(find.byType(RestScreen), findsOneWidget);
    expect(port.calls, isEmpty, reason: 'в предложении удержания ещё нет');

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump();

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
    expect(port.calls, [true]);
    expect(
      key('rest-screen-close'),
      findsNothing,
      reason: 'удержанный отдых нельзя закрыть крестиком',
    );

    await tester.tap(key('rest-command-finishRest'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(milliseconds: 400));

    expect(port.calls, [true, false]);
    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
  });
}
