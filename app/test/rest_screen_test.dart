import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/main.dart';
import 'package:work_rest_time_balancer/src/labels.dart';
import 'package:work_rest_time_balancer/src/rest_screen.dart';

import 'fake_clock.dart';

/// Набор с известными длительностями: короткий отдых на минуту — ровно две
/// карточки по 30 секунд.
const List<Exercise> _catalog = [
  Exercise(
    id: 'eyes-a',
    name: 'Глаза А',
    description: 'Описание А',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-a',
    name: 'Руки А',
    description: 'Описание Б',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-a',
    name: 'Тело А',
    description: 'Описание В',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
];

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

  testWidgets('экран отдыха показывает таймер и одну карточку текущего '
      'упражнения', (tester) async {
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);

    await tap(tester, key('rest-command-startRest'));

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    // План короткого отдыха длиннее одной карточки: ротация идёт весь отдых.
    expect(snapshot.exercises.length, greaterThan(1));
    final current = snapshot.currentExercise!;

    expect(find.byType(RestScreen), findsOneWidget);
    expect(key('rest-screen-countdown'), findsOneWidget);
    expect(key('exercise-current'), findsOneWidget);
    expect(find.byType(Card), findsOneWidget);
    expect(
      tester.widget<Text>(key('exercise-current-name')).data,
      current.name,
    );
    expect(
      tester.widget<Text>(key('exercise-current-description')).data,
      current.description,
    );
    expect(
      tester.widget<Text>(key('exercise-current-duration')).data,
      '${exerciseCategoryLabel(current.category)} · '
      '${formatExerciseDuration(current.duration)}',
    );
    expect(key('exercise-current-countdown'), findsOneWidget);
    expect(key('rest-command-finishRest'), findsOneWidget);
    // Старые карточки списка больше не показываются.
    expect(find.byKey(ValueKey('exercise-${current.id}')), findsNothing);
    expect(find.byKey(const ValueKey('exercise-name-1')), findsNothing);
  });

  testWidgets('отсчёт текущего упражнения убывает, карточка сменяется сама', (
    tester,
  ) async {
    engine = WorkDayEngine(
      settings: const RhythmSettings(
        shortRestInterval: Duration(minutes: 1),
        shortRestDuration: Duration(seconds: 60),
        longRestInterval: Duration(hours: 12),
      ),
      catalog: _catalog,
    );
    await pumpApp(tester);
    await tap(tester, key('command-start'));
    clock.advance(const Duration(minutes: 1));
    await tester.pump(const Duration(seconds: 1));
    await openRestScreen(tester);
    await tap(tester, key('rest-command-startRest'));

    expect(tester.widget<Text>(key('exercise-current-name')).data, 'Глаза А');
    expect(
      tester.widget<Text>(key('exercise-current-countdown')).data,
      '00:30',
    );
    expect(key('exercise-next'), findsOneWidget);
    expect(
      tester.widget<Text>(key('exercise-next')).data,
      'Далее: Руки А · 30 с',
    );

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));

    expect(
      tester.widget<Text>(key('exercise-current-countdown')).data,
      '00:15',
    );
    expect(tester.widget<Text>(key('exercise-current-name')).data, 'Глаза А');

    clock.advance(const Duration(seconds: 15));
    await tester.pump(const Duration(seconds: 1));

    expect(tester.widget<Text>(key('exercise-current-name')).data, 'Руки А');
    expect(
      tester.widget<Text>(key('exercise-current-countdown')).data,
      '00:30',
    );
    // Второе упражнение последнее в плане: «Далее» больше нет.
    expect(key('exercise-next'), findsNothing);

    clock.advance(const Duration(seconds: 30));
    await tester.pump(const Duration(seconds: 1));
    await completeRouteAnimation(tester);

    expect(find.byType(RestScreen), findsNothing);
    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.running);
  });

  testWidgets('длинный отдых показывает вид, длительность и карточку плана', (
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
    // План покрывает все 10 минут и не умещается в одну старую пару.
    expect(snapshot.exercises.length, greaterThan(2));
    expect(snapshot.currentExercise, isNotNull);
    expect(snapshot.nextExercise, isNotNull);

    expect(key('rest-screen-countdown'), findsOneWidget);
    expect(key('exercise-current'), findsOneWidget);
    expect(find.byType(Card), findsOneWidget);
    expect(key('exercise-next'), findsOneWidget);
    expect(
      tester.widget<Text>(key('exercise-next')).data,
      'Далее: ${snapshot.nextExercise!.name} · '
      '${formatExerciseDuration(snapshot.nextExercise!.duration)}',
    );

    await tester.scrollUntilVisible(key('rest-command-finishRest'), 300);
    expect(key('rest-command-finishRest'), findsOneWidget);
  });

  testWidgets('обед показывает одну карточку из плана первых 5 минут', (
    tester,
  ) async {
    engine = WorkDayEngine(
      settings: const RhythmSettings(
        shortRestInterval: Duration(hours: 12),
        longRestInterval: Duration(hours: 12),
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
    expect(resting.exercises.length, greaterThan(3));
    expect(resting.currentExercise, isNotNull);

    expect(key('rest-screen-countdown'), findsOneWidget);
    expect(key('exercise-current'), findsOneWidget);
    expect(find.byType(Card), findsOneWidget);
    expect(key('exercise-next'), findsOneWidget);
    expect(key('rest-command-finishRest'), findsOneWidget);
  });

  testWidgets('через 5 минут обеда ротация заканчивается спокойным экраном', (
    tester,
  ) async {
    engine = WorkDayEngine(
      settings: const RhythmSettings(
        shortRestInterval: Duration(hours: 12),
        longRestInterval: Duration(hours: 12),
      ),
    );
    await pumpApp(tester);
    await tap(tester, key('command-start'));

    clock.advance(const Duration(hours: 4));
    await tester.pump(const Duration(seconds: 1));
    await openRestScreen(tester);
    await tap(tester, key('rest-command-startRest'));

    clock.advance(const Duration(minutes: 5));
    await tester.pump(const Duration(seconds: 1));

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    expect(snapshot.currentExercise, isNull);
    expect(snapshot.remainingRest, const Duration(minutes: 55));

    expect(find.byType(RestScreen), findsOneWidget);
    expect(key('exercise-current'), findsNothing);
    expect(key('exercise-next'), findsNothing);
    expect(key('rest-rotation-finished'), findsOneWidget);
    expect(
      find.text('Разминка закончена — время отдохнуть и поесть'),
      findsOneWidget,
    );
    expect(key('rest-screen-countdown'), findsOneWidget);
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
      'показывает то же упражнение', (tester) async {
    await pumpApp(tester);
    await offerRest(tester);
    await openRestScreen(tester);
    await tap(tester, key('rest-command-startRest'));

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
    expect(
      tester.widget<Text>(key('exercise-current-name')).data,
      snapshot.currentExercise!.name,
    );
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
    expect(key('exercise-current'), findsOneWidget);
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
