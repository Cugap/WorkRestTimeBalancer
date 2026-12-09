import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/main.dart';
import 'package:work_rest_time_balancer/src/labels.dart';
import 'package:work_rest_time_balancer/src/rest_screen.dart';

import 'fake_clock.dart';

void main() {
  late FakeClock clock;
  late WorkDayEngine engine;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    engine = WorkDayEngine();
  });

  Finder key(String value) => find.byKey(ValueKey(value));
  Finder phase(WorkDayPhase value) =>
      find.byKey(ValueKey('phase-${value.name}'));

  Future<void> pumpApp(WidgetTester tester) async {
    await tester.pumpWidget(WorkRestApp(engine: engine, clock: clock));
  }

  Future<void> tap(WidgetTester tester, Finder finder) async {
    await tester.ensureVisible(finder);
    await tester.tap(finder);
    await tester.pump();
    // Завершаем анимацию перехода и даём тику экрана обновить снимок.
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(seconds: 1));
  }

  /// Начать день и дождаться предложения отдыха через 25 минут работы.
  Future<void> offerRest(WidgetTester tester) async {
    await tap(tester, key('command-start'));
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
  }

  Future<void> openRestScreen(WidgetTester tester) async {
    // Строгий режим (тикет 06) открывает экран отдыха сам, как только отдых
    // предложен. Маршрут строится следующим кадром; если он уже есть, кнопку
    // на главном экране под ним нажимать нельзя.
    await tester.pump();
    if (find.byType(RestScreen).evaluate().isNotEmpty) {
      await tester.pump(const Duration(milliseconds: 400));
      await tester.pump(const Duration(seconds: 1));
      return;
    }
    await tap(tester, key('open-rest-screen'));
  }

  /// Довести движок до идущего отдыха: предложение через 25 минут и ручной
  /// старт.
  void startResting() {
    engine.startWorkDay(clock.now());
    clock.advance(const Duration(minutes: 25));
    engine.snapshot(clock.now());
    expect(engine.startRest(clock.now()), isA<WorkDayCommandAccepted>());
  }

  /// Показать экран отдыха поверх простого экрана: системному возврату есть
  /// куда закрывать маршрут.
  Future<void> pumpRestScreen(WidgetTester tester, {required bool hold}) async {
    await tester.pumpWidget(
      MaterialApp(
        home: Builder(
          builder: (context) => Scaffold(
            body: Center(
              child: ElevatedButton(
                key: const ValueKey('open-rest-screen-under-test'),
                onPressed: () => Navigator.of(context).push(
                  MaterialPageRoute<void>(
                    builder: (_) =>
                        RestScreen(engine: engine, clock: clock, hold: hold),
                  ),
                ),
                child: const Text('Открыть экран отдыха'),
              ),
            ),
          ),
        ),
      ),
    );
    await tester.tap(key('open-rest-screen-under-test'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
  }

  /// Дать маршруту завершить анимацию закрытия: тикер анимации начинает
  /// движение только на следующем кадре, поэтому нужны два кадра со временем.
  Future<void> completeRouteAnimation(WidgetTester tester) async {
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(milliseconds: 400));
  }

  /// Системный/жестовый возврат: оболочка спрашивает навигатор через
  /// `maybePop`, учитывающий запрет экрана.
  Future<void> systemBack(WidgetTester tester) async {
    await tester.state<NavigatorState>(find.byType(Navigator)).maybePop();
    await completeRouteAnimation(tester);
  }

  testWidgets('предложение отдыха открывается на полном экране', (
    tester,
  ) async {
    await pumpApp(tester);
    await offerRest(tester);

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(key('open-rest-screen'), findsOneWidget);

    await openRestScreen(tester);

    expect(find.byType(RestScreen), findsOneWidget);
    expect(key('rest-command-startRest'), findsOneWidget);
    expect(key('rest-command-skipRest'), findsOneWidget);
    // Спецификация требует отложение прямо на экране отдыха.
    expect(key('rest-command-postponeRest'), findsOneWidget);
  });

  testWidgets('экран отдыха показывает таймер и ровно одно упражнение', (
    tester,
  ) async {
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);

    await tap(tester, key('rest-command-startRest'));

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    expect(snapshot.exercises, hasLength(1));

    final exercise = snapshot.exercises.single;
    expect(find.byType(RestScreen), findsOneWidget);
    expect(key('rest-screen-countdown'), findsOneWidget);
    expect(find.byKey(ValueKey('exercise-${exercise.id}')), findsOneWidget);
    expect(find.byKey(const ValueKey('exercise-name-1')), findsNothing);
    expect(key('rest-command-finishRest'), findsOneWidget);
  });

  testWidgets('длинный отдых показывает вид, длительность и два упражнения', (
    tester,
  ) async {
    engine = WorkDayEngine(
      settings: RhythmSettings(
        shortRestInterval: const Duration(hours: 12),
        longRestInterval: const Duration(minutes: 25),
      ),
    );
    await pumpApp(tester);
    await offerRest(tester);

    expect(key('rest-kind'), findsOneWidget);
    expect(
      tester.widget<Text>(key('rest-kind')).data,
      restKindLabel(RestKind.long),
    );

    await openRestScreen(tester);

    expect(key('rest-screen-kind'), findsOneWidget);
    expect(key('rest-screen-duration'), findsOneWidget);
    expect(key('rest-screen-countdown'), findsNothing);

    await tap(tester, key('rest-command-startRest'));

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    expect(snapshot.restKind, RestKind.long);
    expect(snapshot.exercises, hasLength(2));
    expect(
      snapshot.exercises.first.category,
      isNot(snapshot.exercises.last.category),
    );
    for (final exercise in snapshot.exercises) {
      expect(find.byKey(ValueKey('exercise-${exercise.id}')), findsOneWidget);
    }
    expect(key('exercise-name-1'), findsOneWidget);

    await tester.scrollUntilVisible(key('rest-command-finishRest'), 300);
    expect(key('rest-command-finishRest'), findsOneWidget);
  });

  testWidgets('обед предлагается отдельным видом и показывает три упражнения', (
    tester,
  ) async {
    engine = WorkDayEngine(
      settings: RhythmSettings(
        shortRestInterval: const Duration(hours: 12),
        longRestInterval: const Duration(hours: 12),
      ),
    );
    await pumpApp(tester);
    await tap(tester, key('command-start'));

    clock.advance(const Duration(hours: 4));
    await tester.pump(const Duration(seconds: 1));

    expect(key('rest-kind'), findsOneWidget);
    final offered = engine.snapshot(clock.now());
    expect(offered.phase, WorkDayPhase.restOffered);
    expect(offered.restKind, RestKind.meal);
    expect(offered.restDuration, const Duration(minutes: 60));

    await openRestScreen(tester);

    expect(key('rest-screen-kind'), findsOneWidget);
    expect(key('rest-screen-duration'), findsOneWidget);
    expect(key('rest-screen-countdown'), findsNothing);

    await tap(tester, key('rest-command-startRest'));

    final resting = engine.snapshot(clock.now());
    expect(resting.phase, WorkDayPhase.resting);
    expect(resting.restKind, RestKind.meal);
    expect(
      resting.exercises.map((exercise) => exercise.category).toSet(),
      ExerciseCategory.values.toSet(),
    );

    expect(key('rest-screen-countdown'), findsOneWidget);
    for (final exercise in resting.exercises) {
      expect(find.byKey(ValueKey('exercise-${exercise.id}')), findsOneWidget);
    }
    expect(find.byKey(const ValueKey('exercise-name-2')), findsOneWidget);
    expect(key('rest-command-finishRest'), findsOneWidget);
  });

  testWidgets(
    '«Закончить сейчас» досрочно завершает отдых и возвращает к работе',
    (tester) async {
      await pumpApp(tester);
      await offerRest(tester);
      await openRestScreen(tester);
      await tap(tester, key('rest-command-startRest'));

      clock.advance(const Duration(minutes: 1));
      await tester.pump(const Duration(seconds: 1));
      await tap(tester, key('rest-command-finishRest'));

      final snapshot = engine.snapshot(clock.now());
      expect(snapshot.phase, WorkDayPhase.running);
      expect(snapshot.workIntervalStartedAt, clock.now());
      expect(snapshot.nextRestAt, clock.now().add(const Duration(minutes: 25)));
      expect(
        snapshot.lastRestFinished?.restFinishReason,
        RestFinishReason.early,
      );
      expect(find.byType(RestScreen), findsNothing);
      expect(phase(WorkDayPhase.running), findsOneWidget);
    },
  );

  testWidgets('закрытие экрана не прерывает отдых, повторное открытие '
      'возвращает к нему', (tester) async {
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);
    await tap(tester, key('rest-command-startRest'));

    final exercise = engine.snapshot(clock.now()).exercises.single;

    await tap(tester, key('rest-screen-close'));

    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
    expect(phase(WorkDayPhase.resting), findsOneWidget);
    expect(key('open-rest-screen'), findsOneWidget);

    clock.advance(const Duration(minutes: 1));
    await tester.pump(const Duration(seconds: 1));

    expect(key('rest-screen-countdown'), findsNothing);

    await openRestScreen(tester);

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    expect(snapshot.remainingRest, const Duration(minutes: 2));
    expect(key('rest-screen-countdown'), findsOneWidget);
    expect(find.byKey(ValueKey('exercise-${exercise.id}')), findsOneWidget);
  });

  testWidgets('в предложении строгого режима экран отдыха показывает отсчёт '
      'до автостарта', (tester) async {
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);

    expect(key('rest-screen-strict-mode'), findsOneWidget);
    expect(find.text('Строгий режим'), findsOneWidget);
    expect(key('rest-screen-strict-countdown'), findsOneWidget);
    expect(find.text('Отдых начнётся через 15 секунд'), findsOneWidget);

    clock.advance(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));

    expect(find.text('Отдых начнётся через 14 секунд'), findsOneWidget);
  });

  testWidgets('через 15 секунд строгий отдых начинается сам, экран переходит '
      'к идущему отдыху', (tester) async {
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    expect(snapshot.events.last.restStartCause, RestStartCause.strict);
    expect(find.byType(RestScreen), findsOneWidget);
    expect(key('rest-screen-strict-mode'), findsNothing);
    expect(key('rest-screen-strict-countdown'), findsNothing);
    expect(key('rest-screen-countdown'), findsOneWidget);
    expect(key('rest-command-finishRest'), findsOneWidget);
  });

  testWidgets('без действующего строгого режима экран отдыха отсчёт не '
      'показывает', (tester) async {
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);

    expect(key('rest-screen-strict-mode'), findsNothing);
    expect(key('rest-screen-strict-countdown'), findsNothing);
  });

  testWidgets('при выключенных напоминаниях строгий режим не действует и '
      'отсчёта нет', (tester) async {
    engine = WorkDayEngine(
      settings: const RhythmSettings(
        strictMode: true,
        notificationsEnabled: false,
      ),
    );
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);

    expect(key('rest-screen-strict-mode'), findsNothing);
    expect(key('rest-screen-strict-countdown'), findsNothing);
  });

  testWidgets('удержанный отдых нельзя закрыть крестиком или системным '
      'возвратом', (tester) async {
    startResting();
    await pumpRestScreen(tester, hold: true);

    expect(find.byType(RestScreen), findsOneWidget);
    expect(key('rest-screen-close'), findsNothing);
    // AppBar не должен подставить и стрелку «назад» вместо крестика.
    expect(find.byType(BackButton), findsNothing);

    await systemBack(tester);

    expect(find.byType(RestScreen), findsOneWidget);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
  });

  testWidgets('«Закончить сейчас» работает в удержанном отдыхе и возвращает к '
      'работе', (tester) async {
    startResting();
    await pumpRestScreen(tester, hold: true);

    await tester.tap(key('rest-command-finishRest'));
    await completeRouteAnimation(tester);

    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
    expect(key('open-rest-screen-under-test'), findsOneWidget);
  });

  testWidgets('автоматический конец удержанного отдыха сам закрывает экран', (
    tester,
  ) async {
    startResting();
    await pumpRestScreen(tester, hold: true);

    clock.advance(const Duration(minutes: 3));
    await tester.pump(const Duration(seconds: 1));
    await completeRouteAnimation(tester);

    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
  });

  testWidgets('без удержания крестик и системный возврат закрывают экран', (
    tester,
  ) async {
    startResting();
    await pumpRestScreen(tester, hold: false);

    expect(key('rest-screen-close'), findsOneWidget);
    await tester.tap(key('rest-screen-close'));
    await completeRouteAnimation(tester);

    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);

    await tester.tap(key('open-rest-screen-under-test'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));
    expect(find.byType(RestScreen), findsOneWidget);

    await systemBack(tester);

    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);
  });
}
