import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/src/strict/background_service.dart';

import 'fake_strict_background_port.dart';

DateTime _at(int hour, [int minute = 0]) => DateTime(2026, 3, 4, hour, minute);

void main() {
  late WorkDayEngine engine;

  setUp(() {
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
  });

  test('сервис нужен только активному дню при действующем строгом режиме', () {
    final start = _at(9);
    expect(
      StrictBackgroundController.shouldRun(engine.snapshot(start)),
      isFalse,
      reason: 'день ещё не начат',
    );

    engine.startWorkDay(start);
    expect(StrictBackgroundController.shouldRun(engine.snapshot(start)), isTrue);

    engine.pause(start);
    expect(
      StrictBackgroundController.shouldRun(engine.snapshot(start)),
      isFalse,
      reason: 'на паузе строгий режим не тикает',
    );

    engine.resume(start);
    expect(StrictBackgroundController.shouldRun(engine.snapshot(start)), isTrue);

    final offered = engine.snapshot(_at(9, 25));
    expect(offered.phase, WorkDayPhase.restOffered);
    expect(StrictBackgroundController.shouldRun(offered), isTrue);

    engine.startRest(_at(9, 25));
    expect(
      StrictBackgroundController.shouldRun(engine.snapshot(_at(9, 26))),
      isTrue,
      reason: 'во время отдыха сервис тоже нужен',
    );

    engine.finishWorkDay(_at(9, 30));
    expect(
      StrictBackgroundController.shouldRun(engine.snapshot(_at(9, 30))),
      isFalse,
      reason: 'день завершён',
    );
  });

  test('выключенный строгий режим не запускает сервис', () {
    final normal = WorkDayEngine()..startWorkDay(_at(9));
    expect(
      StrictBackgroundController.shouldRun(normal.snapshot(_at(9))),
      isFalse,
    );
  });

  test('контроллер включает и выключает сервис по снимку', () async {
    final port = FakeStrictBackgroundPort();
    final controller = StrictBackgroundController(port: port);

    await controller.sync(engine.snapshot(_at(9)));
    expect(port.calls, [false], reason: 'первый снимок выключает сервис');

    engine.startWorkDay(_at(9));
    await controller.sync(engine.snapshot(_at(9)));
    expect(port.calls, [false, true]);

    await controller.sync(engine.snapshot(_at(9, 1)));
    expect(port.calls, [false, true], reason: 'повторный снимок не трогает порт');

    engine.pause(_at(9, 2));
    await controller.sync(engine.snapshot(_at(9, 2)));
    expect(port.calls, [false, true, false]);

    await controller.release();
    expect(port.calls, [false, true, false], reason: 'сервис уже выключен');
  });

  test('force повторяет запуск, который система запретила из фона', () async {
    final port = FakeStrictBackgroundPort()..result = false;
    final controller = StrictBackgroundController(port: port);
    engine.startWorkDay(_at(9));

    await controller.sync(engine.snapshot(_at(9)));
    await controller.sync(engine.snapshot(_at(9)));
    expect(port.calls, [true], reason: 'без force повтор не делается');

    await controller.sync(engine.snapshot(_at(9)), force: true);
    expect(port.calls, [true, true]);
  });

  test('ошибка порта не срывает отдых', () async {
    final port = FakeStrictBackgroundPort()..failure = StateError('нет канала');
    final controller = StrictBackgroundController(port: port);
    engine.startWorkDay(_at(9));

    await controller.sync(engine.snapshot(_at(9)));
    await controller.release();

    expect(port.calls, [true, false]);
  });
}
