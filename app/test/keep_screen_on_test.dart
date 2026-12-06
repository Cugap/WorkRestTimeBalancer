import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/src/strict/keep_screen_on.dart';

import 'fake_clock.dart';
import 'fake_keep_screen_on_port.dart';

void main() {
  late FakeClock clock;
  late FakeKeepScreenOnPort port;
  late KeepScreenOnController controller;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    port = FakeKeepScreenOnPort();
    controller = KeepScreenOnController(port: port);
  });

  WorkDayEngine strictEngine() =>
      WorkDayEngine(settings: const RhythmSettings(strictMode: true));

  /// Начать день и дождаться предложения отдыха через 25 минут работы.
  WorkDaySnapshot offer(WorkDayEngine engine) {
    engine.startWorkDay(clock.now());
    clock.advance(const Duration(minutes: 25));
    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.restOffered);
    return snapshot;
  }

  WorkDaySnapshot startRest(WorkDayEngine engine) {
    expect(engine.startRest(clock.now()), isA<WorkDayCommandAccepted>());
    return engine.snapshot(clock.now());
  }

  test('в строгом предложении включает удержание экрана', () async {
    final engine = strictEngine();

    await controller.sync(offer(engine));

    expect(port.calls, <bool>[true]);
  });

  test('во время строгого отдыха удержание остаётся включённым', () async {
    final engine = strictEngine();
    await controller.sync(offer(engine));

    await controller.sync(startRest(engine));

    expect(port.calls, <bool>[true]);
  });

  test('после естественного конца отдыха снимает удержание', () async {
    final engine = strictEngine();
    await controller.sync(offer(engine));
    await controller.sync(startRest(engine));

    clock.advance(const Duration(minutes: 3));
    final snapshot = engine.snapshot(clock.now());
    await controller.sync(snapshot);

    expect(snapshot.phase, WorkDayPhase.running);
    expect(port.calls, <bool>[true, false]);
  });

  test('после пропуска отдыха снимает удержание', () async {
    final engine = strictEngine();
    await controller.sync(offer(engine));

    expect(engine.skipRest(clock.now()), isA<WorkDayCommandAccepted>());
    await controller.sync(engine.snapshot(clock.now()));

    expect(port.calls, <bool>[true, false]);
  });

  test(
    'после завершения рабочего дня в предложении снимает удержание',
    () async {
      final engine = strictEngine();
      await controller.sync(offer(engine));

      engine.finishWorkDay(clock.now());
      await controller.sync(engine.snapshot(clock.now()));

      expect(port.calls, <bool>[true, false]);
    },
  );

  test('без действующего строгого режима не включает удержание', () async {
    final engine = WorkDayEngine();

    await controller.sync(offer(engine));

    expect(port.calls, <bool>[false]);
  });

  test('при выключенных напоминаниях строгий режим не действует', () async {
    final engine = WorkDayEngine(
      settings: const RhythmSettings(
        strictMode: true,
        notificationsEnabled: false,
      ),
    );

    await controller.sync(offer(engine));

    expect(port.calls, <bool>[false]);
  });

  test('повторная синхронизация не дёргает порт', () async {
    final engine = strictEngine();
    final offered = offer(engine);

    await controller.sync(offered);
    await controller.sync(offered);
    await controller.sync(engine.snapshot(clock.now()));

    expect(port.calls, <bool>[true]);
  });

  test('ошибка порта не бросает и не срывает отдых', () async {
    port.failure = PlatformException(code: 'unavailable');
    final engine = strictEngine();

    await controller.sync(offer(engine));
    expect(port.calls, <bool>[true]);

    port.failure = null;
    final resting = startRest(engine);
    await controller.sync(resting);

    expect(resting.phase, WorkDayPhase.resting);
    expect(port.calls, <bool>[true]);
  });

  test('release снимает удержание один раз', () async {
    final engine = strictEngine();
    await controller.sync(offer(engine));

    await controller.release();
    await controller.release();

    expect(port.calls, <bool>[true, false]);
  });
}
