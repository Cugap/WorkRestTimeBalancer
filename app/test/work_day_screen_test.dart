import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/main.dart';
import 'package:work_rest_time_balancer/src/notifications/reminder_status.dart';
import 'package:work_rest_time_balancer/src/notifications/rest_notifications.dart';
import 'package:work_rest_time_balancer/src/rest_screen.dart';

import 'fake_clock.dart';
import 'fake_rest_notification_platform.dart';
import 'suspending_clock.dart';

void main() {
  late FakeClock clock;
  late WorkDayEngine engine;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    engine = WorkDayEngine();
  });

  Finder phase(WorkDayPhase value) =>
      find.byKey(ValueKey('phase-${value.name}'));
  Finder command(WorkDayCommand value) =>
      find.byKey(ValueKey('command-${value.name}'));

  Future<void> pumpApp(WidgetTester tester) async {
    await tester.pumpWidget(WorkRestApp(engine: engine, clock: clock));
  }

  Future<void> tapCommand(WidgetTester tester, WorkDayCommand value) async {
    await tester.tap(command(value));
    await tester.pump();
  }

  testWidgets('настройки открываются подписанной кнопкой', (tester) async {
    await pumpApp(tester);

    // Кнопка подписана, а не только иконкой с подсказкой: безымянный значок в
    // углу окна легко принять за украшение.
    expect(find.text('Настройки'), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('open-settings-screen')));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));

    expect(
      find.byKey(const ValueKey('settings-short-rest-interval')),
      findsOneWidget,
    );
  });

  testWidgets('кнопки экрана соответствуют фазе ядра', (tester) async {
    await pumpApp(tester);

    expect(phase(WorkDayPhase.notStarted), findsOneWidget);
    expect(command(WorkDayCommand.start), findsOneWidget);
    expect(command(WorkDayCommand.pause), findsNothing);

    clock.advance(const Duration(minutes: 10));
    await tapCommand(tester, WorkDayCommand.start);

    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(command(WorkDayCommand.pause), findsOneWidget);
    expect(command(WorkDayCommand.finish), findsOneWidget);
    expect(command(WorkDayCommand.start), findsNothing);

    await tapCommand(tester, WorkDayCommand.pause);

    expect(phase(WorkDayPhase.paused), findsOneWidget);
    expect(command(WorkDayCommand.resume), findsOneWidget);
    expect(command(WorkDayCommand.finish), findsOneWidget);
    // Подпись называет предмет: «Завершить» рядом с «Паузой» читается как
    // «закрыть приложение».
    expect(find.text('Завершить рабочий день'), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.resume);
    expect(phase(WorkDayPhase.running), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.finish);
    expect(phase(WorkDayPhase.finished), findsOneWidget);
    expect(command(WorkDayCommand.start), findsOneWidget);
  });

  testWidgets('ни в одной достижимой фазе экран не показывает «Отработано»', (
    tester,
  ) async {
    // Приложение не наблюдает фактическую работу человека, поэтому показателя
    // «Отработано» не должно быть ни в одной фазе (ADR-0011).
    await pumpApp(tester);
    expect(phase(WorkDayPhase.notStarted), findsOneWidget);
    expect(find.textContaining('Отработано'), findsNothing);

    await tapCommand(tester, WorkDayCommand.start);
    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(find.textContaining('Отработано'), findsNothing);

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(find.textContaining('Отработано'), findsNothing);

    await tapCommand(tester, WorkDayCommand.startRest);
    expect(phase(WorkDayPhase.resting), findsOneWidget);
    expect(find.textContaining('Отработано'), findsNothing);

    clock.advance(const Duration(minutes: 3));
    await tester.pump(const Duration(seconds: 1));
    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(find.textContaining('Отработано'), findsNothing);

    await tapCommand(tester, WorkDayCommand.pause);
    expect(phase(WorkDayPhase.paused), findsOneWidget);
    expect(find.textContaining('Отработано'), findsNothing);

    await tapCommand(tester, WorkDayCommand.resume);
    await tapCommand(tester, WorkDayCommand.finish);
    expect(phase(WorkDayPhase.finished), findsOneWidget);
    expect(find.textContaining('Отработано'), findsNothing);
  });

  testWidgets('в notStarted и finished остаток рабочего окна не показывается', (
    tester,
  ) async {
    // Остаток окна относится к текущему дню, только пока день активен. В
    // finished он тоже не ноль при ручном завершении, поэтому проверяем и
    // значение из ядра: строка скрыта не из-за нуля.
    await pumpApp(tester);
    expect(phase(WorkDayPhase.notStarted), findsOneWidget);
    expect(find.textContaining('До конца рабочего окна'), findsNothing);

    await tapCommand(tester, WorkDayCommand.start);
    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(
      engine.snapshot(clock.now()).remainingInWorkWindow,
      greaterThan(Duration.zero),
    );

    await tapCommand(tester, WorkDayCommand.finish);
    expect(phase(WorkDayPhase.finished), findsOneWidget);
    expect(
      engine.snapshot(clock.now()).remainingInWorkWindow,
      greaterThan(Duration.zero),
    );
    expect(find.textContaining('До конца рабочего окна'), findsNothing);
  });

  testWidgets('в notStarted и finished строки следующего отдыха нет', (
    tester,
  ) async {
    await pumpApp(tester);
    expect(phase(WorkDayPhase.notStarted), findsOneWidget);
    expect(engine.snapshot(clock.now()).nextRestAt, isNull);
    expect(find.byKey(const ValueKey('next-rest-time')), findsNothing);

    await tapCommand(tester, WorkDayCommand.start);
    await tapCommand(tester, WorkDayCommand.finish);

    expect(phase(WorkDayPhase.finished), findsOneWidget);
    expect(engine.snapshot(clock.now()).nextRestAt, isNull);
    expect(find.byKey(const ValueKey('next-rest-time')), findsNothing);
    expect(find.textContaining('Следующий отдых в'), findsNothing);
  });

  testWidgets('в активных фазах остаток рабочего окна показывается', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);
    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(find.textContaining('До конца рабочего окна'), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.pause);
    expect(phase(WorkDayPhase.paused), findsOneWidget);
    expect(find.textContaining('До конца рабочего окна'), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.resume);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(find.textContaining('До конца рабочего окна'), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.startRest);
    expect(phase(WorkDayPhase.resting), findsOneWidget);
    expect(find.textContaining('До конца рабочего окна'), findsOneWidget);
  });

  testWidgets('в предложении отдыха строки следующего отдыха нет', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    // Пока отдых предложен, следующего момента ещё нет: ядро сообщает null.
    expect(engine.snapshot(clock.now()).nextRestAt, isNull);
    expect(find.byKey(const ValueKey('next-rest-time')), findsNothing);
    expect(find.textContaining('Следующий отдых в'), findsNothing);
  });

  testWidgets('в running строка показывает абсолютное время, на паузе скрыта', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);
    expect(phase(WorkDayPhase.running), findsOneWidget);

    // День начат в 09:00, короткий отдых — через 25 минут.
    expect(
      engine.snapshot(clock.now()).nextRestAt,
      DateTime(2026, 3, 4, 9, 25),
    );
    expect(find.byKey(const ValueKey('next-rest-time')), findsOneWidget);
    expect(find.text('Следующий отдых в 09:25'), findsOneWidget);
    expect(find.textContaining('До следующего отдыха'), findsNothing);

    await tapCommand(tester, WorkDayCommand.pause);
    expect(phase(WorkDayPhase.paused), findsOneWidget);
    // На паузе момент ещё не сдвинут: показывать его как есть нельзя.
    expect(
      engine.snapshot(clock.now()).nextRestAt,
      DateTime(2026, 3, 4, 9, 25),
    );
    expect(find.byKey(const ValueKey('next-rest-time')), findsNothing);
    expect(find.textContaining('Следующий отдых в'), findsNothing);

    clock.advance(const Duration(minutes: 10));
    await tapCommand(tester, WorkDayCommand.resume);
    expect(phase(WorkDayPhase.running), findsOneWidget);
    // Короткий отдых сдвинут на длительность паузы: 09:25 + 10 минут.
    expect(
      engine.snapshot(clock.now()).nextRestAt,
      DateTime(2026, 3, 4, 9, 35),
    );
    expect(find.text('Следующий отдых в 09:35'), findsOneWidget);
  });

  testWidgets('после паузы обед остаётся настенным временем', (tester) async {
    // Обед — точка настенного времени, а не интервал ритма: пауза его не
    // сдвигает, поэтому строка показывает те же 13:00.
    clock = FakeClock(DateTime(2026, 3, 4, 12, 40));
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);

    expect(find.text('Следующий отдых в 13:00'), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.pause);
    clock.advance(const Duration(minutes: 10));
    await tapCommand(tester, WorkDayCommand.resume);

    expect(engine.snapshot(clock.now()).nextRestAt, DateTime(2026, 3, 4, 13));
    expect(find.text('Следующий отдых в 13:00'), findsOneWidget);
  });

  testWidgets('пауза в предложении отдыха не показывает строку следующего '
      'отдыха', (tester) async {
    // Ожидающее предложение переживает паузу: следующего отдыха ещё нет, и
    // строка не должна возвращаться на экран.
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    expect(phase(WorkDayPhase.restOffered), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.pause);

    expect(phase(WorkDayPhase.paused), findsOneWidget);
    expect(engine.snapshot(clock.now()).nextRestAt, isNull);
    expect(find.byKey(const ValueKey('next-rest-time')), findsNothing);
    expect(find.textContaining('Следующий отдых в'), findsNothing);
  });

  testWidgets('тик экрана завершает день на конце рабочего окна', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);

    clock.advance(const Duration(hours: 9));
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.finished), findsOneWidget);
    expect(command(WorkDayCommand.start), findsNothing);
  });

  testWidgets('экран показывает время до отдыха и предложение начать его', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);

    expect(find.byKey(const ValueKey('next-rest-time')), findsOneWidget);
    expect(find.text('Следующий отдых в 09:25'), findsOneWidget);
    expect(phase(WorkDayPhase.running), findsOneWidget);

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(command(WorkDayCommand.startRest), findsOneWidget);
    expect(command(WorkDayCommand.skipRest), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.startRest);

    expect(phase(WorkDayPhase.resting), findsOneWidget);
    expect(find.byKey(const ValueKey('rest-countdown')), findsOneWidget);
    expect(find.byKey(const ValueKey('next-rest-time')), findsNothing);
    expect(command(WorkDayCommand.startRest), findsNothing);
  });

  testWidgets('тик экрана заканчивает отдых и начинает новый интервал', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tapCommand(tester, WorkDayCommand.startRest);

    clock.advance(const Duration(minutes: 3));
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(find.byKey(const ValueKey('rest-countdown')), findsNothing);
    expect(find.byKey(const ValueKey('next-rest-time')), findsOneWidget);
    // Отдых кончился в 09:28, новый интервал работы — до 09:53.
    expect(find.text('Следующий отдых в 09:53'), findsOneWidget);
    expect(command(WorkDayCommand.pause), findsOneWidget);
  });

  testWidgets('пропуск отдыха сразу возвращает время следующего отдыха', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    await tapCommand(tester, WorkDayCommand.skipRest);

    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(find.byKey(const ValueKey('next-rest-time')), findsOneWidget);
    // Пропуск в 09:25 начинает интервал заново: следующий отдых в 09:50.
    expect(find.text('Следующий отдых в 09:50'), findsOneWidget);
    expect(command(WorkDayCommand.skipRest), findsNothing);
  });

  testWidgets('ручной старт обеда доступен из главного экрана', (tester) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);

    expect(command(WorkDayCommand.startMeal), findsOneWidget);

    await tester.ensureVisible(command(WorkDayCommand.startMeal));
    await tester.tap(command(WorkDayCommand.startMeal));
    await tester.pump();

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    expect(snapshot.restKind, RestKind.meal);
    // Обед ротирует первый план на 5 минут: карточка текущего упражнения не
    // пуста, а список — весь план ротации.
    expect(snapshot.currentExercise, isNotNull);
    expect(snapshot.exercises, isNotEmpty);
    expect(phase(WorkDayPhase.resting), findsOneWidget);
    expect(find.byKey(const ValueKey('rest-kind')), findsOneWidget);
    expect(command(WorkDayCommand.startMeal), findsNothing);
    expect(find.byKey(const ValueKey('open-rest-screen')), findsOneWidget);
  });

  testWidgets('после состоявшегося обеда ручной старт больше не предлагается', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);
    await tester.ensureVisible(command(WorkDayCommand.startMeal));
    await tester.tap(command(WorkDayCommand.startMeal));
    await tester.pump();

    clock.advance(const Duration(minutes: 60));
    await tester.pump(const Duration(seconds: 1));

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.running);
    expect(snapshot.restKind, isNull);
    expect(command(WorkDayCommand.startMeal), findsNothing);
  });

  testWidgets('отложить отдых можно дважды, после этого кнопки нет', (
    tester,
  ) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(command(WorkDayCommand.postponeRest), findsOneWidget);
    expect(find.byKey(const ValueKey('postponements-left')), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.postponeRest);

    expect(phase(WorkDayPhase.running), findsOneWidget);
    expect(command(WorkDayCommand.postponeRest), findsNothing);
    // Отложение в 09:25 возвращает предложение через 5 минут.
    expect(find.text('Следующий отдых в 09:30'), findsOneWidget);

    clock.advance(const Duration(minutes: 5));
    await tester.pump(const Duration(seconds: 1));
    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    await tapCommand(tester, WorkDayCommand.postponeRest);

    clock.advance(const Duration(minutes: 5));
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(command(WorkDayCommand.postponeRest), findsNothing);
    expect(command(WorkDayCommand.startRest), findsOneWidget);
    expect(command(WorkDayCommand.skipRest), findsOneWidget);
  });

  testWidgets('экран догоняет время, прошедшее при заблокированном экране', (
    tester,
  ) async {
    // В глубоком сне Android стоит `Stopwatch`, а настенные часы идут. Если
    // верить только монотонному времени, экран покажет, что до конца окна
    // осталось больше, чем есть на самом деле.
    final suspendedClock = SuspendingClock(DateTime(2026, 3, 4, 9));
    await tester.pumpWidget(WorkRestApp(engine: engine, clock: suspendedClock));
    await tester.tap(command(WorkDayCommand.start));
    await tester.pump();

    expect(find.text('До конца рабочего окна: 9 ч'), findsOneWidget);

    // Экран был заблокирован два часа: тиков не было, часы стоят.
    suspendedClock.sleep(const Duration(hours: 2));
    await tester.pump(const Duration(seconds: 1));

    expect(find.text('До конца рабочего окна: 7 ч'), findsOneWidget);
  });

  testWidgets('в фоне экран не забирает предложение и не снимает напоминание', (
    tester,
  ) async {
    // Процесс жив, но экран заблокирован: секундный тикер не должен сам
    // предлагать отдых и снимать ещё не показанное уведомление.
    final platform = FakeRestNotificationPlatform();
    final notifications = RestNotifications(platform: platform);
    engine = WorkDayEngine(reminders: notifications);
    await notifications.initialize();
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, notifications: notifications),
    );
    await tester.pump();
    await tester.tap(command(WorkDayCommand.start));
    await tester.pump();
    expect(platform.scheduled, isNotEmpty);
    final cancelsBefore = platform.cancelAllCalls;

    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 2));

    expect(platform.cancelAllCalls, cancelsBefore);
    expect(platform.scheduled, isNotEmpty);

    // Вернулись в приложение: день догнался, отдых предложен.
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pump();
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
  });

  testWidgets('в предложении строгого режима главный экран показывает отсчёт '
      'до автостарта', (tester) async {
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);

    final strictCountdown = find.byKey(const ValueKey('strict-countdown'));
    expect(strictCountdown, findsNothing);

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    // Маршрут, открытый тикером, строится следующим кадром.
    await tester.pump();

    // Строгий режим (тикет 06) сразу открывает экран отдыха. Закрываем его,
    // чтобы проверить отсчёт на главном экране: закрытый в предложении экран
    // тикер не переоткрывает.
    if (find.byType(RestScreen).evaluate().isNotEmpty) {
      await tester.tap(find.byKey(const ValueKey('rest-screen-close')));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 400));
      await tester.pump(const Duration(seconds: 1));
    }

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(strictCountdown, findsOneWidget);
    expect(find.text('Отдых начнётся через 15 секунд'), findsOneWidget);

    clock.advance(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));

    expect(find.text('Отдых начнётся через 14 секунд'), findsOneWidget);

    await tapCommand(tester, WorkDayCommand.startRest);

    expect(phase(WorkDayPhase.resting), findsOneWidget);
    expect(strictCountdown, findsNothing);
  });

  testWidgets('без строгого режима главный экран отсчёт автостарта не '
      'показывает', (tester) async {
    await pumpApp(tester);
    await tapCommand(tester, WorkDayCommand.start);

    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));

    expect(phase(WorkDayPhase.restOffered), findsOneWidget);
    expect(find.byKey(const ValueKey('strict-countdown')), findsNothing);
  });

  testWidgets('значок доступов показывает, чего не хватает строгому режиму', (
    tester,
  ) async {
    final source = FakeReminderStatusSource(
      const ReminderStatus(
        exactAlarms: false,
        notificationsAllowed: true,
        fullScreenIntent: FullScreenIntentPermission.granted,
        batteryOptimizationsIgnored: false,
      ),
    );
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: source),
    );
    await tester.pump();
    await tester.pump();
    await tapCommand(tester, WorkDayCommand.start);

    final warning = find.byKey(const ValueKey('strict-capability-warning'));
    expect(warning, findsOneWidget);

    await tester.tap(warning);
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));

    expect(find.text('Нет точных будильников'), findsOneWidget);
    expect(find.textContaining('отдых начнётся не вовремя'), findsOneWidget);
    expect(find.text('Включена оптимизация батареи'), findsOneWidget);

    await tester.tap(
      find.byKey(const ValueKey('capability-request-exactAlarms')),
    );
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));

    expect(source.exactAlarmRequests, 1);
  });

  testWidgets('без нехватки доступов значок не показывается', (tester) async {
    final source = FakeReminderStatusSource(
      const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
        fullScreenIntent: FullScreenIntentPermission.granted,
        batteryOptimizationsIgnored: true,
      ),
    );
    engine = WorkDayEngine(settings: const RhythmSettings(strictMode: true));
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: source),
    );
    await tester.pump();
    await tester.pump();
    await tapCommand(tester, WorkDayCommand.start);

    expect(
      find.byKey(const ValueKey('strict-capability-warning')),
      findsNothing,
    );
  });

  testWidgets('без строгого режима значок доступов не показывается', (
    tester,
  ) async {
    final source = FakeReminderStatusSource(
      const ReminderStatus(
        exactAlarms: false,
        notificationsAllowed: true,
        batteryOptimizationsIgnored: false,
      ),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: source),
    );
    await tester.pump();
    await tester.pump();
    await tapCommand(tester, WorkDayCommand.start);

    expect(
      find.byKey(const ValueKey('strict-capability-warning')),
      findsNothing,
    );
  });
}

/// Источник доступов для виджетов главного экрана.
final class FakeReminderStatusSource implements ReminderStatusSource {
  FakeReminderStatusSource(this.status);

  ReminderStatus status;
  int exactAlarmRequests = 0;
  int fullScreenIntentRequests = 0;

  @override
  Future<ReminderStatus> read() async => status;

  @override
  Future<ReminderStatus> requestExactAlarms() async {
    exactAlarmRequests++;
    status = ReminderStatus(
      exactAlarms: true,
      notificationsAllowed: status.notificationsAllowed,
      fullScreenIntent: status.fullScreenIntent,
      batteryOptimizationsIgnored: status.batteryOptimizationsIgnored,
      onlyWhileRunning: status.onlyWhileRunning,
      oemBackgroundHint: status.oemBackgroundHint,
    );
    return status;
  }

  @override
  Future<ReminderStatus> requestFullScreenIntent() async {
    fullScreenIntentRequests++;
    status = ReminderStatus(
      exactAlarms: status.exactAlarms,
      notificationsAllowed: status.notificationsAllowed,
      fullScreenIntent: FullScreenIntentPermission.granted,
      batteryOptimizationsIgnored: status.batteryOptimizationsIgnored,
      onlyWhileRunning: status.onlyWhileRunning,
      oemBackgroundHint: status.oemBackgroundHint,
    );
    return status;
  }
}
