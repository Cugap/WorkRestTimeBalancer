import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/main.dart';

import 'fake_clock.dart';
import 'fake_keep_screen_on_port.dart';

void main() {
  late FakeClock clock;
  late FakeKeepScreenOnPort port;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    port = FakeKeepScreenOnPort();
  });

  WorkDayEngine strictEngine() =>
      WorkDayEngine(settings: const RhythmSettings(strictMode: true));

  Finder command(WorkDayCommand value) =>
      find.byKey(ValueKey('command-${value.name}'));

  Future<void> pumpApp(WidgetTester tester, WorkDayEngine engine) async {
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, keepScreenOn: port),
    );
    await tester.pump();
  }

  Future<void> tapCommand(WidgetTester tester, WorkDayCommand value) async {
    final finder = command(value);
    // В строгом предложении отсчёт сдвигает кнопки вниз за пределы экрана.
    await tester.ensureVisible(finder);
    await tester.tap(finder);
    await tester.pump();
  }

  /// Команда на экране отдыха: в строгом режиме (тикет 06) оболочка открывает
  /// его сама, и кнопки главного экрана под маршрутом уже недоступны.
  Future<void> tapRestCommand(
    WidgetTester tester,
    WorkDayCommand value,
  ) async {
    final finder = find.byKey(ValueKey('rest-command-${value.name}'));
    await tester.ensureVisible(finder);
    await tester.tap(finder);
    await tester.pump();
  }

  /// Дождаться маршрута, который строгий тикер открыл на предложении.
  Future<void> settleRestScreen(WidgetTester tester) async {
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
  }

  /// Начать день и дождаться предложения отдыха через 25 минут работы.
  Future<void> offerRest(WidgetTester tester) async {
    await tapCommand(tester, WorkDayCommand.start);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await settleRestScreen(tester);
  }

  testWidgets('удержание включается в строгом предложении и отдыхе и '
      'снимается после конца отдыха', (tester) async {
    final engine = strictEngine();
    await pumpApp(tester, engine);
    // Первый кадр синхронизирует флаг с исходным днём.
    expect(port.calls, <bool>[false]);

    await offerRest(tester);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.restOffered);
    expect(port.enabled, isTrue);
    final callsAtOffer = port.calls.length;

    // Секундные тики предложения не повторяют включение.
    clock.advance(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));
    clock.advance(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));
    expect(port.calls, hasLength(callsAtOffer));

    clock.advance(const Duration(seconds: 13));
    await tester.pump(const Duration(seconds: 1));
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
    expect(port.enableCalls, 1);

    clock.advance(const Duration(minutes: 3));
    await tester.pump(const Duration(seconds: 1));

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
    expect(port.calls.last, isFalse);
  });

  testWidgets('пропуск отдыха снимает удержание', (tester) async {
    final engine = strictEngine();
    await pumpApp(tester, engine);
    await offerRest(tester);
    expect(port.enabled, isTrue);

    await tapRestCommand(tester, WorkDayCommand.skipRest);

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
    expect(port.calls.last, isFalse);
  });

  testWidgets('завершение рабочего дня в предложении снимает удержание', (
    tester,
  ) async {
    final engine = strictEngine();
    await pumpApp(tester, engine);
    await offerRest(tester);
    expect(port.enabled, isTrue);

    // Экран предложения открыт тикером; завершение дня доступно с главного
    // экрана, поэтому закрываем предложение (удержание ещё не началось).
    await tester.tap(find.byKey(const ValueKey('rest-screen-close')));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(seconds: 1));
    await tapCommand(tester, WorkDayCommand.finish);

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.finished);
    expect(port.calls.last, isFalse);
  });

  for (final (name, settings) in <(String, RhythmSettings)>[
    ('строгий режим выключен', RhythmSettings.defaults),
    (
      'напоминания выключены',
      const RhythmSettings(strictMode: true, notificationsEnabled: false),
    ),
  ]) {
    testWidgets('без действующего строгого режима удержание не включается: '
        '$name', (tester) async {
      final engine = WorkDayEngine(settings: settings);
      await pumpApp(tester, engine);

      await offerRest(tester);

      expect(engine.snapshot(clock.now()).phase, WorkDayPhase.restOffered);
      expect(port.calls.where((value) => value), isEmpty);
      expect(port.calls.last, isFalse);
    });
  }

  testWidgets('первый кадр во время строгого предложения включает удержание', (
    tester,
  ) async {
    final engine = strictEngine();
    engine.startWorkDay(clock.now());
    clock.advance(const Duration(minutes: 25));
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.restOffered);

    await pumpApp(tester, engine);

    // Приложение запустилось из full-screen intent уже во время предложения.
    expect(port.calls, <bool>[true]);
  });

  testWidgets('возврат в приложение пересчитывает удержание', (tester) async {
    final engine = strictEngine();
    await pumpApp(tester, engine);
    await tapCommand(tester, WorkDayCommand.start);

    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 2));
    // Тикет 06: в фоне тикает оболочка, поэтому предложение уже создано и
    // удержание включено без участия экранных тикеров.
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.restOffered);
    expect(port.enabled, isTrue);
    final callsBeforeResume = port.calls.length;

    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pump();

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.restOffered);
    expect(port.enabled, isTrue);
    expect(
      port.calls,
      hasLength(callsBeforeResume),
      reason: 'возврат не переставляет уже включённое удержание',
    );
  });

  testWidgets('ошибка платформы не срывает отдых и не бросает', (tester) async {
    port.failure = PlatformException(code: 'unavailable');
    final engine = strictEngine();
    await pumpApp(tester, engine);

    await offerRest(tester);
    expect(port.enabled, isTrue);
    expect(tester.takeException(), isNull);

    await tapRestCommand(tester, WorkDayCommand.startRest);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);

    await tapRestCommand(tester, WorkDayCommand.finishRest);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
    expect(tester.takeException(), isNull);
  });

  testWidgets('при уничтожении оболочки удержание снимается', (tester) async {
    final engine = strictEngine();
    await pumpApp(tester, engine);
    await offerRest(tester);
    expect(port.enabled, isTrue);

    await tester.pumpWidget(const SizedBox());
    await tester.pump();

    expect(port.calls.last, isFalse);
    expect(tester.takeException(), isNull);
  });
}
