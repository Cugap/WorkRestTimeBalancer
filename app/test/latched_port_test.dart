import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_time_balancer/src/latched_port.dart';

void main() {
  test('порт зовётся только при смене решения', () async {
    final calls = <bool>[];
    final latch = LatchedPort(
      onSet: (enabled) async => calls.add(enabled),
      onError: (_, _) {},
    );

    await latch.set(false);
    await latch.set(false);
    await latch.set(true);
    await latch.set(true);

    expect(calls, <bool>[false, true]);
  });

  test('force повторяет то же решение', () async {
    final calls = <bool>[];
    final latch = LatchedPort(
      onSet: (enabled) async => calls.add(enabled),
      onError: (_, _) {},
    );

    await latch.set(true);
    await latch.set(true, force: true);

    expect(calls, <bool>[true, true]);
  });

  test('release выключает только включённый порт', () async {
    final calls = <bool>[];
    final latch = LatchedPort(
      onSet: (enabled) async => calls.add(enabled),
      onError: (_, _) {},
    );

    await latch.release();
    await latch.set(true);
    await latch.release();
    await latch.release();

    expect(calls, <bool>[true, false]);
  });

  test('начальное «выключено» не отправляется', () async {
    final calls = <bool>[];
    final latch = LatchedPort(
      onSet: (enabled) async => calls.add(enabled),
      onError: (_, _) {},
      initial: false,
    );

    await latch.set(false);
    await latch.release();

    expect(calls, isEmpty);
  });

  test('начальное «неизвестно» применяет первый снимок', () async {
    // Удержание экрана и foreground-сервис стартуют без решения: первый
    // снимок должен привести платформу к нужному состоянию.
    final calls = <bool>[];
    final latch = LatchedPort(
      onSet: (enabled) async => calls.add(enabled),
      onError: (_, _) {},
    );

    await latch.set(false);

    expect(calls, <bool>[false]);
  });

  test('ошибка порта не бросает и не откатывает защёлку', () async {
    final errors = <Object>[];
    final calls = <bool>[];
    final latch = LatchedPort(
      onSet: (enabled) async {
        calls.add(enabled);
        throw StateError('нет канала');
      },
      onError: (_, error) => errors.add(error),
    );

    await latch.set(true);
    await latch.set(true);

    expect(calls, <bool>[true]);
    expect(errors, hasLength(1));
    expect(latch.state, isTrue);
  });
}
