import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/src/desktop/strict_hold.dart';
import 'package:work_rest_time_balancer/src/strict_mode_ticker.dart';

import 'fake_clock.dart';
import 'fake_strict_hold_port.dart';

void main() {
  late FakeClock clock;
  late WorkDayEngine engine;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
  });

  StrictModeTicker buildTicker({
    void Function()? onStateChanged,
    void Function()? onOpenRestScreen,
    bool Function()? isRestScreenOpen,
    StrictHoldPort? holdPort,
    bool holdsWindow = false,
    void Function(String message)? onDiagnostic,
  }) {
    return StrictModeTicker(
      engine: engine,
      clock: clock,
      onStateChanged: onStateChanged ?? () {},
      onOpenRestScreen: onOpenRestScreen ?? () {},
      isRestScreenOpen: isRestScreenOpen,
      holdPort: holdPort,
      holdsWindow: holdsWindow,
      onDiagnostic: onDiagnostic,
    );
  }

  testWidgets('тикер идёт, пока действует строгий режим и рабочий день активен, '
      'и останавливается вне этих состояний', (tester) async {
    final ticker = buildTicker();
    await tester.pumpWidget(const SizedBox());

    ticker.recompute();
    expect(ticker.isTicking, isFalse, reason: 'день ещё не начат');

    engine.startWorkDay(clock.now());
    ticker.recompute();
    expect(ticker.isTicking, isTrue);

    engine.pause(clock.now());
    ticker.recompute();
    expect(ticker.isTicking, isFalse, reason: 'на паузе автостарт не идёт');

    engine.resume(clock.now());
    ticker.recompute();
    expect(ticker.isTicking, isTrue);

    engine.finishWorkDay(clock.now());
    ticker.recompute();
    expect(ticker.isTicking, isFalse, reason: 'в завершённом дне тикать нечего');

    ticker.dispose();
    expect(ticker.isTicking, isFalse);
  });

  testWidgets('тик замечает предложение, сообщает о новых событиях и открывает '
      'экран отдыха ровно один раз на предложение', (tester) async {
    var stateChanges = 0;
    var opens = 0;
    final ticker = buildTicker(
      onStateChanged: () => stateChanges++,
      onOpenRestScreen: () => opens++,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    expect(opens, 1, reason: 'отдых предложен — экран открывается сам');
    expect(stateChanges, greaterThanOrEqualTo(1));
    expect(
      engine.document().journal.last.type,
      WorkDayEventType.restOffered,
    );

    await tester.pump(const Duration(seconds: 3));

    expect(opens, 1, reason: 'повторные тики не открывают второй экран');
    ticker.dispose();
  });

  testWidgets('экран, открытый уведомлением, не дублируется, а закрытый '
      'человеком не открывается до конца предложения', (tester) async {
    var opens = 0;
    var screenOpen = false;
    final ticker = buildTicker(
      onOpenRestScreen: () {
        opens++;
        screenOpen = true;
      },
      isRestScreenOpen: () => screenOpen,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    clock.advance(const Duration(minutes: 25));
    // Уведомление показало предложение, и человек открыл его нажатием.
    engine.snapshot(clock.now());
    screenOpen = true;
    await tester.pump(const Duration(seconds: 2));

    expect(opens, 0, reason: 'экран уже открыт уведомлением');

    // Человек закрыл экран, пока предложение ещё висит.
    screenOpen = false;
    await tester.pump(const Duration(seconds: 2));

    expect(opens, 0, reason: 'то же предложение повторно не открывается');

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));

    expect(
      engine.document().journal.last.type,
      WorkDayEventType.restStarted,
      reason: 'строгий отдых начался сам',
    );
    expect(
      opens,
      0,
      reason: 'на платформе без удержания закрытый экран не переоткрывается',
    );
    ticker.dispose();
  });

  testWidgets('новое предложение после отложения открывает экран снова', (
    tester,
  ) async {
    var opens = 0;
    var screenOpen = false;
    final ticker = buildTicker(
      onOpenRestScreen: () {
        opens++;
        screenOpen = true;
      },
      isRestScreenOpen: () => screenOpen,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    expect(opens, 1);

    // Экран закрылся ответом «Отложить»: предложение вернётся через 5 минут.
    screenOpen = false;
    expect(engine.postponeRest(clock.now()), isA<WorkDayCommandAccepted>());
    await tester.pump(const Duration(seconds: 1));
    clock.advance(const Duration(minutes: 5));
    await tester.pump(const Duration(seconds: 1));

    expect(opens, 2, reason: 'новое событие предложения — новый экран');
    ticker.dispose();
  });

  testWidgets('удержание включается на строгом отдыхе и снимается при его '
      'завершении', (tester) async {
    final port = FakeStrictHoldPort();
    var screenOpen = false;
    final ticker = buildTicker(
      holdPort: port,
      holdsWindow: true,
      onOpenRestScreen: () => screenOpen = true,
      isRestScreenOpen: () => screenOpen,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    expect(screenOpen, isTrue, reason: 'предложение открыло экран');
    expect(port.calls, isEmpty, reason: 'в предложении человек ещё отвечает сам');

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));

    expect(
      engine.document().journal.last.type,
      WorkDayEventType.restStarted,
    );
    expect(port.calls, [true]);

    engine.finishRest(clock.now());
    await tester.pump(const Duration(seconds: 1));

    expect(port.calls, [true, false]);
    ticker.dispose();
  });

  testWidgets('на платформе с удержанием закрытый экран предложения '
      'открывается заново с началом отдыха', (tester) async {
    final port = FakeStrictHoldPort();
    var opens = 0;
    var screenOpen = false;
    final ticker = buildTicker(
      holdPort: port,
      holdsWindow: true,
      onOpenRestScreen: () {
        opens++;
        screenOpen = true;
      },
      isRestScreenOpen: () => screenOpen,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    expect(opens, 1);

    // Человек закрыл экран предложения: удержание ещё не включено.
    screenOpen = false;
    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));

    expect(
      engine.document().journal.last.type,
      WorkDayEventType.restStarted,
    );
    expect(
      opens,
      2,
      reason: 'удержанное окно не должно показывать экран работы',
    );
    expect(port.calls, [true]);
    ticker.dispose();
  });

  testWidgets('выключение строгого режима во время отдыха снимает удержание и '
      'останавливает тикер', (tester) async {
    final port = FakeStrictHoldPort();
    var screenOpen = false;
    final ticker = buildTicker(
      holdPort: port,
      holdsWindow: true,
      onOpenRestScreen: () => screenOpen = true,
      isRestScreenOpen: () => screenOpen,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));
    expect(port.calls, [true]);

    final settings = engine.snapshot(clock.now()).settings;
    engine.updateSettings(clock.now(), settings.copyWith(strictMode: false));
    await tester.pump(const Duration(seconds: 1));

    expect(port.calls, [true, false]);
    expect(ticker.isTicking, isFalse);
    ticker.dispose();
  });

  testWidgets('завершение рабочего дня во время отдыха снимает удержание и '
      'останавливает тикер', (tester) async {
    final port = FakeStrictHoldPort();
    var screenOpen = false;
    final ticker = buildTicker(
      holdPort: port,
      holdsWindow: true,
      onOpenRestScreen: () => screenOpen = true,
      isRestScreenOpen: () => screenOpen,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));
    expect(port.calls, [true]);

    engine.finishWorkDay(clock.now());
    await tester.pump(const Duration(seconds: 1));

    expect(port.calls, [true, false]);
    expect(ticker.isTicking, isFalse);
    ticker.dispose();
  });

  testWidgets('без действующего строгого режима удержание не включается', (
    tester,
  ) async {
    engine = WorkDayEngine();
    final port = FakeStrictHoldPort();
    var screenOpen = false;
    final ticker = buildTicker(
      holdPort: port,
      holdsWindow: true,
      onOpenRestScreen: () => screenOpen = true,
      isRestScreenOpen: () => screenOpen,
    );
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    expect(ticker.isTicking, isFalse);

    clock.advance(const Duration(minutes: 25));
    ticker.recompute();
    clock.advance(const Duration(seconds: 15));
    ticker.recompute();

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.restOffered);
    expect(port.calls, isEmpty);
    ticker.dispose();
  });

  testWidgets('диагностика видит разрыв между тиками', (tester) async {
    final messages = <String>[];
    final ticker = buildTicker(onDiagnostic: messages.add);
    await tester.pumpWidget(const SizedBox());

    engine.startWorkDay(clock.now());
    ticker.recompute();
    await tester.pump(const Duration(seconds: 1));
    clock.advance(const Duration(minutes: 5));
    await tester.pump(const Duration(seconds: 1));

    expect(messages, contains('тикер не тикал 5 мин'));
    ticker.dispose();
  });

  testWidgets('выключение действующего строгого режима останавливает тикер', (
    tester,
  ) async {
    engine.startWorkDay(clock.now());
    final ticker = buildTicker();
    await tester.pumpWidget(const SizedBox());
    ticker.recompute();
    expect(ticker.isTicking, isTrue);

    final settings = engine.snapshot(clock.now()).settings;
    engine.updateSettings(clock.now(), settings.copyWith(strictMode: false));
    ticker.recompute();
    expect(ticker.isTicking, isFalse);

    engine.updateSettings(
      clock.now(),
      engine.snapshot(clock.now()).settings.copyWith(
        strictMode: true,
        notificationsEnabled: false,
      ),
    );
    ticker.recompute();
    expect(
      ticker.isTicking,
      isFalse,
      reason: 'без напоминаний строгий режим не действует',
    );
    ticker.dispose();
  });
}
