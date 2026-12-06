import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/src/desktop/desktop_shell.dart';
import 'package:work_rest_time_balancer/src/desktop/strict_hold.dart';

import 'fake_clock.dart';

/// Порт удержания, который запоминает запросы и умеет «отказать».
final class RecordingHoldPort implements StrictHoldPort {
  final List<bool> calls = <bool>[];

  /// Ошибка, которую порт бросит на следующем вызове; null — вызов проходит.
  Object? failure;

  @override
  Future<void> setHold(bool hold) async {
    calls.add(hold);
    final error = failure;
    if (error != null) {
      throw error;
    }
  }
}

/// Автозапуск, который ничего не пишет в реестр.
final class _NoopAutostart implements AutostartPort {
  @override
  Future<bool> isEnabled() async => false;

  @override
  Future<bool> setEnabled(bool enabled) async => true;
}

void main() {
  // Порт DesktopShell идёт через MethodChannel, ему нужен messenger.
  TestWidgetsFlutterBinding.ensureInitialized();

  late FakeClock clock;
  late WorkDayEngine engine;
  late RecordingHoldPort port;
  late StrictHoldController controller;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
    port = RecordingHoldPort();
    controller = StrictHoldController(port);
  });

  WorkDaySnapshot snapshot() => engine.snapshot(clock.now());

  /// Начать день и дождаться предложения короткого отдыха.
  WorkDaySnapshot offerShortRest() {
    engine.startWorkDay(clock.now());
    clock.advance(const Duration(minutes: 25));
    final offered = snapshot();
    expect(offered.phase, WorkDayPhase.restOffered);
    return offered;
  }

  /// Предложение короткого отдыха и автостарт через 15 секунд.
  WorkDaySnapshot startStrictRest() {
    offerShortRest();
    clock.advance(const Duration(seconds: 15));
    final resting = snapshot();
    expect(resting.phase, WorkDayPhase.resting);
    expect(resting.events.last.restStartCause, RestStartCause.strict);
    return resting;
  }

  test('в предложении удержание не включается, на отдыхе — включается', () async {
    final offered = offerShortRest();
    await controller.sync(offered);
    expect(port.calls, isEmpty, reason: 'в предложении человек ещё отвечает сам');

    clock.advance(const Duration(seconds: 15));
    final resting = snapshot();
    expect(resting.phase, WorkDayPhase.resting);
    await controller.sync(resting);

    expect(port.calls, [true]);
  });

  test('длинный строгий отдых тоже удерживает окно', () async {
    // Короткие отдыхи отодвинуты, чтобы первым предложением был длинный.
    engine = WorkDayEngine(
      settings: const RhythmSettings(
        strictMode: true,
        shortRestInterval: Duration(hours: 12),
        longRestInterval: Duration(minutes: 90),
      ),
    );
    engine.startWorkDay(clock.now());
    clock.advance(const Duration(minutes: 90));
    final offered = snapshot();
    expect(offered.phase, WorkDayPhase.restOffered);
    expect(offered.restKind, RestKind.long);

    clock.advance(const Duration(seconds: 15));
    final resting = snapshot();
    expect(resting.phase, WorkDayPhase.resting);
    await controller.sync(resting);

    expect(port.calls, [true]);
  });

  test('повторная синхронизация не повторяет вызов порта', () async {
    final resting = startStrictRest();
    await controller.sync(resting);
    await controller.sync(resting);
    clock.advance(const Duration(seconds: 1));
    await controller.sync(snapshot());

    expect(port.calls, [true], reason: 'удержание уже включено');
  });

  test('досрочное завершение отдыха снимает удержание', () async {
    final resting = startStrictRest();
    await controller.sync(resting);

    expect(engine.finishRest(clock.now()), isA<WorkDayCommandAccepted>());
    final after = snapshot();
    expect(after.phase, WorkDayPhase.running);
    await controller.sync(after);

    expect(port.calls, [true, false]);
  });

  test('естественный конец отдыха снимает удержание', () async {
    final resting = startStrictRest();
    await controller.sync(resting);

    // Короткий отдых по умолчанию длится 3 минуты.
    clock.advance(const Duration(minutes: 3));
    final after = snapshot();
    expect(after.phase, WorkDayPhase.running);
    await controller.sync(after);

    expect(port.calls, [true, false]);
  });

  test('завершение рабочего дня во время отдыха снимает удержание', () async {
    final resting = startStrictRest();
    await controller.sync(resting);

    expect(engine.finishWorkDay(clock.now()), isA<WorkDayCommandAccepted>());
    final finished = snapshot();
    expect(finished.phase, WorkDayPhase.finished);
    await controller.sync(finished);

    expect(port.calls, [true, false]);
  });

  test('выключение строгого режима во время отдыха снимает удержание, '
      'не обрывая отдых', () async {
    final resting = startStrictRest();
    await controller.sync(resting);

    final settings = snapshot().settings;
    expect(
      engine.updateSettings(
        clock.now(),
        settings.copyWith(strictMode: false),
      ),
      isA<WorkDayCommandAccepted>(),
    );
    final after = snapshot();
    expect(after.phase, WorkDayPhase.resting);
    expect(after.settings.strictModeActive, isFalse);
    await controller.sync(after);

    expect(port.calls, [true, false]);
  });

  test('release снимает удержание и идемпотентен', () async {
    final resting = startStrictRest();
    await controller.sync(resting);

    await controller.release();
    await controller.release();

    expect(port.calls, [true, false]);
  });

  test('release без удержания ничего не отправляет', () async {
    await controller.release();

    expect(port.calls, isEmpty);
  });

  test('ошибка порта логируется и не срывает отдых', () async {
    final logs = <String>[];
    final original = debugPrint;
    debugPrint = (String? message, {int? wrapWidth}) {
      logs.add(message ?? '');
    };
    addTearDown(() => debugPrint = original);
    port.failure = PlatformException(code: 'unavailable');

    final resting = startStrictRest();
    await controller.sync(resting);

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
    expect(logs, hasLength(1));
    expect(logs.single, contains('strict hold'));
    // Ошибка не откатывает состояние удержания: следующий тик не спамит порт.
    await controller.sync(engine.snapshot(clock.now()));
    expect(port.calls, [true]);
  });

  test('DesktopShell реализует порт удержания и переживает отсутствие канала', () async {
    final shell = DesktopShell(
      engine: engine,
      clock: clock,
      autostart: _NoopAutostart(),
    );

    expect(shell, isA<StrictHoldPort>());
    // В тестовом окружении канала раннера нет: ошибка должна быть поглощена.
    await expectLater(shell.setHold(true), completes);
    await expectLater(shell.setHold(false), completes);
  });
}
