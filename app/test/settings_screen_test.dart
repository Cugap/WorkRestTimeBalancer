import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/main.dart';
import 'package:work_rest_time_balancer/src/desktop/desktop_shell.dart';
import 'package:work_rest_time_balancer/src/diagnostics/diagnostics_log.dart';
import 'package:work_rest_time_balancer/src/diagnostics/diagnostics_screen.dart';
import 'package:work_rest_time_balancer/src/notifications/reminder_status.dart';
import 'package:work_rest_time_balancer/src/settings_screen.dart';

import 'fake_clock.dart';
import 'fake_diagnostics_store.dart';
import 'fake_file_gateway.dart';

void main() {
  late FakeClock clock;
  late WorkDayEngine engine;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    engine = WorkDayEngine();
  });

  Finder key(String value) => find.byKey(ValueKey(value));
  Finder field(String name) => key('settings-$name');
  Finder error(String name) => key('settings-error-$name');

  String fieldText(WidgetTester tester, String name) =>
      tester.widget<TextField>(field(name)).controller!.text;

  RhythmSettings settings() => engine.snapshot(clock.now()).settings;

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

  Future<void> openSettings(WidgetTester tester) =>
      tap(tester, key('open-settings-screen'));

  Future<void> enter(WidgetTester tester, String name, String text) async {
    await tester.enterText(field(name), text);
    await tester.pump();
  }

  testWidgets('недопустимые настройки в ядре объяснены и исправимы', (
    tester,
  ) async {
    // Так выглядит приложение, в которое попал файл с настройками вне
    // диапазонов: сохранение формы отклоняется, пока значение не исправлено.
    engine = WorkDayEngine(
      settings: RhythmSettings.defaults.copyWith(
        shortRestInterval: const Duration(minutes: 10),
      ),
    );
    await pumpApp(tester);
    await openSettings(tester);

    expect(key('settings-current-invalid'), findsOneWidget);
    expect(find.textContaining('от 20 до 30 минут'), findsOneWidget);

    await enter(tester, 'short-rest-interval', '25');
    await tap(tester, key('settings-save'));

    expect(settings().shortRestInterval, const Duration(minutes: 25));
    expect(find.byType(SettingsScreen), findsNothing);
  });

  testWidgets('экран настроек открывается из главного и показывает ядро', (
    tester,
  ) async {
    await pumpApp(tester);
    await openSettings(tester);

    expect(find.byType(SettingsScreen), findsOneWidget);
    expect(fieldText(tester, 'work-start'), '09:00');
    expect(fieldText(tester, 'work-end'), '18:00');
    expect(fieldText(tester, 'short-rest-interval'), '25');
    // Длительность короткого отдыха вводится в секундах: 3 минуты = 180.
    expect(fieldText(tester, 'short-rest-duration'), '180');
    expect(fieldText(tester, 'long-rest-interval'), '90');
    expect(fieldText(tester, 'long-rest-duration'), '10');
    expect(fieldText(tester, 'meal-start'), '13:00');
    expect(fieldText(tester, 'meal-duration'), '60');
  });

  testWidgets('у полей настроек видны единицы измерения', (tester) async {
    await pumpApp(tester);
    await openSettings(tester);

    // Минуты и секунды подписаны прямо в поле: иначе 20 и 300 не отличить от
    // минут.
    expect(find.text('Короткий отдых, интервал, мин'), findsOneWidget);
    expect(find.text('Короткий отдых, длительность, с'), findsOneWidget);
    expect(find.text('Длинный отдых, интервал, мин'), findsOneWidget);
    expect(find.text('Длинный отдых, длительность, мин'), findsOneWidget);
    expect(find.text('Обед, длительность, мин'), findsOneWidget);
    // Значение по умолчанию — 3 минуты — показано в секундах.
    expect(fieldText(tester, 'short-rest-duration'), '180');
    expect(fieldText(tester, 'short-rest-interval'), '25');
  });

  testWidgets('сохранение отправляет новые значения в ядро', (tester) async {
    await pumpApp(tester);
    await openSettings(tester);

    await enter(tester, 'work-end', '20:00');
    await enter(tester, 'short-rest-interval', '30');
    await enter(tester, 'short-rest-duration', '240');
    await enter(tester, 'long-rest-interval', '120');
    await enter(tester, 'long-rest-duration', '15');
    await enter(tester, 'meal-start', '14:00');
    await enter(tester, 'meal-duration', '45');
    await tap(tester, key('settings-save'));

    expect(
      settings(),
      const RhythmSettings(
        workStart: ClockTime(9, 0),
        workEnd: ClockTime(20, 0),
        shortRestInterval: Duration(minutes: 30),
        shortRestDuration: Duration(minutes: 4),
        longRestInterval: Duration(minutes: 120),
        longRestDuration: Duration(minutes: 15),
        mealStart: ClockTime(14, 0),
        mealDuration: Duration(minutes: 45),
      ),
    );
    expect(find.byType(SettingsScreen), findsNothing);
  });

  testWidgets('недопустимое значение показывает ошибку и не меняет ядро', (
    tester,
  ) async {
    await pumpApp(tester);
    await openSettings(tester);

    await enter(tester, 'short-rest-interval', '10');
    await tap(tester, key('settings-save'));

    expect(error('short-rest-interval'), findsOneWidget);
    expect(field('short-rest-interval'), findsOneWidget);
    expect(settings(), RhythmSettings.defaults);
  });

  testWidgets('неразбираемое значение показывает ошибку формата', (
    tester,
  ) async {
    await pumpApp(tester);
    await openSettings(tester);

    await enter(tester, 'short-rest-interval', 'abc');
    await tap(tester, key('settings-save'));

    expect(error('short-rest-interval'), findsOneWidget);
    expect(settings(), RhythmSettings.defaults);
  });

  testWidgets('кнопка по умолчанию возвращает настройки ядра к исходным', (
    tester,
  ) async {
    engine = WorkDayEngine(
      settings: const RhythmSettings(
        shortRestInterval: Duration(minutes: 30),
        shortRestDuration: Duration(minutes: 5),
      ),
    );
    await pumpApp(tester);
    await openSettings(tester);

    expect(fieldText(tester, 'short-rest-interval'), '30');

    await tap(tester, key('settings-defaults'));

    expect(settings(), RhythmSettings.defaults);
    expect(find.byType(SettingsScreen), findsNothing);
  });

  testWidgets('изменение настроек во время отдыха не обрывает отдых', (
    tester,
  ) async {
    await pumpApp(tester);
    await tap(tester, key('command-start'));
    clock.advance(const Duration(minutes: 25));
    await tester.pump(const Duration(seconds: 1));
    await tap(tester, key('command-startRest'));

    expect(engine.snapshot(clock.now()).phase, WorkDayPhase.resting);

    await openSettings(tester);
    await enter(tester, 'short-rest-duration', '300');
    await enter(tester, 'short-rest-interval', '30');
    await tap(tester, key('settings-save'));

    final snapshot = engine.snapshot(clock.now());
    expect(snapshot.phase, WorkDayPhase.resting);
    expect(snapshot.restDuration, const Duration(minutes: 3));
    expect(snapshot.remainingRest, const Duration(minutes: 3));
    expect(snapshot.settings.shortRestDuration, const Duration(minutes: 5));
  });

  testWidgets('переключатели напоминаний действуют сразу', (tester) async {
    final reminders = RecordingReminders();
    engine = WorkDayEngine(reminders: reminders);
    engine.startWorkDay(clock.now());
    await tester.pump();
    expect(reminders.planned, isNotEmpty);

    await pumpApp(tester);
    await openSettings(tester);

    await tap(tester, key('settings-notifications'));
    expect(settings().notificationsEnabled, isFalse);
    await tester.pump();
    expect(reminders.planned, isEmpty);

    await tap(tester, key('settings-notifications'));
    expect(settings().notificationsEnabled, isTrue);
    await tester.pump();
    expect(reminders.planned, isNotEmpty);

    await tap(tester, key('settings-sound'));
    expect(settings().soundEnabled, isFalse);
    await tester.pump();
    expect(reminders.planned.every((r) => !r.playSound), isTrue);
  });

  testWidgets('без точных будильников настройки честно говорят об этом', (
    tester,
  ) async {
    final status = FakeReminderStatus(
      const ReminderStatus(exactAlarms: false, notificationsAllowed: true),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: status),
    );
    await openSettings(tester);

    expect(key('settings-exact-alarms'), findsOneWidget);
    expect(find.textContaining('неточные'), findsOneWidget);

    await tap(tester, key('settings-request-exact-alarms'));

    expect(status.exactAlarmRequests, 1);
    expect(key('settings-request-exact-alarms'), findsNothing);
    expect(find.textContaining('точные'), findsOneWidget);
  });

  testWidgets('включённая оптимизация батареи видна в настройках', (
    tester,
  ) async {
    final status = FakeReminderStatus(
      const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
        batteryOptimizationsIgnored: false,
      ),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: status),
    );
    await openSettings(tester);

    expect(key('settings-battery-optimization'), findsOneWidget);
    expect(find.textContaining('может заморозить'), findsOneWidget);
  });

  testWidgets('запрет уведомлений в системе виден в настройках', (
    tester,
  ) async {
    final status = FakeReminderStatus(
      const ReminderStatus(exactAlarms: true, notificationsAllowed: false),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: status),
    );
    await openSettings(tester);

    // Точные напоминания выданы, а показ уведомлений запрещён в системе:
    // экран говорит именно об этом и не предлагает разрешение на точность.
    expect(key('settings-notifications-blocked'), findsOneWidget);
    expect(key('settings-request-exact-alarms'), findsNothing);
  });

  testWidgets('строгий режим стоит после звука и применяется сразу', (
    tester,
  ) async {
    final desktop = FakeDesktopPreferences();
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
    );
    await openSettings(tester);

    final keys = tester
        .widgetList<SwitchListTile>(find.byType(SwitchListTile))
        .map((tile) => tile.key)
        .toList();
    expect(
      keys.indexOf(const ValueKey('settings-strict-mode')),
      keys.indexOf(const ValueKey('settings-sound')) + 1,
    );
    expect(find.textContaining('15 секунд'), findsOneWidget);

    final eventsBefore = engine.snapshot(clock.now()).events.length;
    await tap(tester, key('settings-strict-mode'));

    final saved = settings();
    expect(saved.strictMode, isTrue);
    expect(saved.notificationsEnabled, isTrue);
    expect(saved.minimizeToTray, isTrue);
    expect(desktop.closeToTray, isTrue);
    expect(
      engine.snapshot(clock.now()).events.length,
      eventsBefore + 1,
      reason: 'включение строгого режима — одно обновление настроек',
    );
  });

  testWidgets(
    'включение строгого режима включает напоминания одним обновлением',
    (tester) async {
      engine = WorkDayEngine(
        settings: RhythmSettings.defaults.copyWith(notificationsEnabled: false),
      );
      await pumpApp(tester);
      await openSettings(tester);

      final eventsBefore = engine.snapshot(clock.now()).events.length;
      await tap(tester, key('settings-strict-mode'));

      expect(settings().strictMode, isTrue);
      expect(settings().notificationsEnabled, isTrue);
      expect(engine.snapshot(clock.now()).events.length, eventsBefore + 1);
    },
  );

  testWidgets(
    'выключение напоминаний выключает строгий режим одним обновлением',
    (tester) async {
      await pumpApp(tester);
      await openSettings(tester);
      // Сначала включаем строгий режим: напоминания при этом уже включены.
      await tap(tester, key('settings-strict-mode'));
      expect(settings().strictMode, isTrue);

      final eventsBefore = engine.snapshot(clock.now()).events.length;
      await tap(tester, key('settings-notifications'));

      expect(settings().notificationsEnabled, isFalse);
      expect(settings().strictMode, isFalse);
      expect(engine.snapshot(clock.now()).events.length, eventsBefore + 1);
    },
  );

  testWidgets('выключение строгого режима не трогает напоминания', (
    tester,
  ) async {
    await pumpApp(tester);
    await openSettings(tester);

    await tap(tester, key('settings-strict-mode'));
    await tap(tester, key('settings-strict-mode'));

    expect(settings().strictMode, isFalse);
    expect(settings().notificationsEnabled, isTrue);
  });

  testWidgets('выключение звука не влияет на строгий режим', (tester) async {
    await pumpApp(tester);
    await openSettings(tester);

    await tap(tester, key('settings-strict-mode'));
    await tap(tester, key('settings-sound'));

    expect(settings().soundEnabled, isFalse);
    expect(settings().strictMode, isTrue);
    expect(settings().notificationsEnabled, isTrue);
  });

  testWidgets('на Linux настройки честно говорят о напоминаниях только при '
      'запущенном приложении', (tester) async {
    final status = FakeReminderStatus(
      const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
        onlyWhileRunning: true,
      ),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: status),
    );
    await openSettings(tester);

    expect(key('settings-exact-alarms'), findsOneWidget);
    expect(find.textContaining('пока приложение запущено'), findsOneWidget);
    expect(find.textContaining('после выхода приложения'), findsOneWidget);
    expect(find.textContaining('Напоминания точные'), findsNothing);
    // Запросы разрешений Android на Linux не показываются: статус сообщает,
    // что напоминания работают только при запущенном приложении.
    expect(key('settings-request-exact-alarms'), findsNothing);
    expect(key('settings-request-full-screen-intent'), findsNothing);
    expect(key('settings-notifications-blocked'), findsNothing);
    expect(key('settings-battery-optimization'), findsNothing);
    expect(key('settings-oem-background-hint'), findsNothing);
  });

  testWidgets('onlyWhileRunning скрывает все блоки разрешений Android', (
    tester,
  ) async {
    final status = FakeReminderStatus(
      const ReminderStatus(
        exactAlarms: false,
        notificationsAllowed: false,
        fullScreenIntent: FullScreenIntentPermission.denied,
        batteryOptimizationsIgnored: false,
        onlyWhileRunning: true,
        oemBackgroundHint: true,
      ),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: status),
    );
    await openSettings(tester);

    expect(find.textContaining('пока приложение запущено'), findsOneWidget);
    expect(key('settings-notifications-blocked'), findsNothing);
    expect(key('settings-full-screen-intent'), findsNothing);
    expect(key('settings-request-full-screen-intent'), findsNothing);
    expect(key('settings-request-exact-alarms'), findsNothing);
    expect(key('settings-battery-optimization'), findsNothing);
    expect(key('settings-oem-background-hint'), findsNothing);
  });

  for (final target in [TargetPlatform.android, TargetPlatform.windows]) {
    testWidgets('на ${target.name} текст о точных напоминаниях прежний', (
      tester,
    ) async {
      final status = FakeReminderStatus(
        ReminderStatus(
          exactAlarms: true,
          notificationsAllowed: true,
          oemBackgroundHint: target == TargetPlatform.android,
        ),
      );
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, reminderStatus: status),
      );
      await openSettings(tester);

      expect(
        find.text(
          'Напоминания точные: система будит приложение в назначенную минуту',
        ),
        findsOneWidget,
      );
      expect(find.textContaining('пока приложение запущено'), findsNothing);
      expect(find.textContaining('после выхода приложения'), findsNothing);
      expect(
        key('settings-oem-background-hint'),
        target == TargetPlatform.android ? findsOneWidget : findsNothing,
      );
    });
  }

  testWidgets('без разрешения full-screen intent настройки предупреждают и '
      'предлагают запрос', (tester) async {
    final status = FakeReminderStatus(
      const ReminderStatus(
        exactAlarms: true,
        notificationsAllowed: true,
        fullScreenIntent: FullScreenIntentPermission.denied,
      ),
    );
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, reminderStatus: status),
    );
    await openSettings(tester);

    expect(key('settings-full-screen-intent'), findsOneWidget);
    expect(find.textContaining('не сможет разбудить'), findsOneWidget);
    expect(find.textContaining('заблокированный экран'), findsOneWidget);

    await tap(tester, key('settings-request-full-screen-intent'));

    expect(status.fullScreenIntentRequests, 1);
    expect(key('settings-request-full-screen-intent'), findsNothing);
    expect(find.textContaining('не сможет разбудить'), findsNothing);
    expect(find.textContaining('сможет разбудить'), findsOneWidget);
  });

  testWidgets('из настроек открывается встроенная диагностика', (tester) async {
    final log = DiagnosticsLog(store: FakeDiagnosticsStore());
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, diagnosticsLog: log),
    );
    await openSettings(tester);

    await tap(tester, key('settings-diagnostics'));

    expect(find.byType(DiagnosticsScreen), findsOneWidget);
  });

  testWidgets('пока строгий режим действует, трей включён и недоступен', (
    tester,
  ) async {
    final desktop = FakeDesktopPreferences();
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
    );
    await openSettings(tester);

    await tap(tester, key('settings-strict-mode'));

    final tray = tester.widget<SwitchListTile>(
      key('settings-minimize-to-tray'),
    );
    expect(tray.value, isTrue);
    expect(
      tray.onChanged,
      isNull,
      reason:
          'строгому режиму нужен запущенный процесс, окно не должно '
          'закрываться совсем',
    );
    expect(find.textContaining('нужен запущенный процесс'), findsOneWidget);
    expect(
      find.textContaining('после перезагрузки'),
      findsOneWidget,
      reason:
          'автозапуск остаётся отдельным выбором, но подпись честно '
          'предупреждает о перезагрузке',
    );

    await tap(tester, key('settings-strict-mode'));

    final released = tester.widget<SwitchListTile>(
      key('settings-minimize-to-tray'),
    );
    expect(released.onChanged, isNotNull);
    expect(
      released.value,
      isTrue,
      reason: 'выключение строгого режима не сбрасывает выбор трея',
    );
  });

  testWidgets(
    'если система не дала свернуть в трей, строгий режим не включается',
    (tester) async {
      final desktop = FakeDesktopPreferences(accepts: false);
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      await tap(tester, key('settings-strict-mode'));

      expect(settings().strictMode, isFalse);
      expect(settings().notificationsEnabled, isTrue);
      expect(
        tester.widget<SwitchListTile>(key('settings-strict-mode')).value,
        isFalse,
      );
      expect(key('settings-desktop-error'), findsOneWidget);
      expect(find.textContaining('не включён'), findsOneWidget);
    },
  );

  testWidgets('«По умолчанию» выключает строгий режим и возвращает умолчания', (
    tester,
  ) async {
    engine = WorkDayEngine(
      settings: RhythmSettings.defaults.copyWith(
        strictMode: true,
        minimizeToTray: true,
        launchAtStartup: true,
      ),
    );
    final desktop = FakeDesktopPreferences();
    await tester.pumpWidget(
      WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
    );
    await openSettings(tester);

    await tap(tester, key('settings-defaults'));

    expect(settings(), RhythmSettings.defaults);
    expect(desktop.closeToTray, isFalse);
    expect(desktop.launchAtStartup, isFalse);
    expect(find.byType(SettingsScreen), findsNothing);
  });

  testWidgets('импорт с действующим строгим режимом включает трей и обновляет '
      'переключатели', (tester) async {
    final imported = PersistedDocument(
      settings: RhythmSettings.defaults.copyWith(
        soundEnabled: false,
        strictMode: true,
        minimizeToTray: false,
        launchAtStartup: true,
      ),
      journal: const <WorkDayEvent>[],
    );
    final gateway = FakeFileGateway(picked: imported.toJsonString());
    final desktop = FakeDesktopPreferences();
    await tester.pumpWidget(
      WorkRestApp(
        engine: engine,
        clock: clock,
        fileGateway: gateway,
        desktopPreferences: desktop,
      ),
    );
    await openSettings(tester);

    await tap(tester, key('settings-import'));
    await tap(tester, key('import-confirm'));

    final saved = settings();
    expect(saved.strictMode, isTrue);
    expect(saved.notificationsEnabled, isTrue);
    expect(saved.soundEnabled, isFalse);
    expect(saved.launchAtStartup, isTrue);
    expect(
      saved.minimizeToTray,
      isTrue,
      reason: 'действующему строгому режиму нужен запущенный процесс',
    );
    expect(desktop.closeToTray, isTrue);

    // Локальные зеркала экрана обновлены импортированными значениями, а не
    // остались от прежних настроек.
    expect(
      tester.widget<SwitchListTile>(key('settings-notifications')).value,
      isTrue,
    );
    expect(tester.widget<SwitchListTile>(key('settings-sound')).value, isFalse);
    expect(
      tester.widget<SwitchListTile>(key('settings-strict-mode')).value,
      isTrue,
    );
    expect(
      tester.widget<SwitchListTile>(key('settings-launch-at-startup')).value,
      isTrue,
    );
    final tray = tester.widget<SwitchListTile>(
      key('settings-minimize-to-tray'),
    );
    expect(tray.value, isTrue);
    expect(tray.onChanged, isNull);
  });

  testWidgets(
    'включение напоминаний при сохранённом строгом режиме включает трей тем же '
    'обновлением',
    (tester) async {
      // Импорт принёс рассогласованную пару: строгий режим сохранён, но не
      // действует без напоминаний. Включение напоминаний создаёт действующий
      // режим, а он требует свёрнутого в трей окна.
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          notificationsEnabled: false,
          strictMode: true,
        ),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = FakeDesktopPreferences();
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));
      expect(settings().strictModeActive, isFalse);

      final eventsBefore = engine.snapshot(clock.now()).events.length;
      await tap(tester, key('settings-notifications'));

      final saved = settings();
      expect(saved.notificationsEnabled, isTrue);
      expect(saved.strictMode, isTrue);
      expect(saved.strictModeActive, isTrue);
      expect(
        saved.minimizeToTray,
        isTrue,
        reason: 'действующему строгому режиму нужен запущенный процесс',
      );
      expect(desktop.closeToTray, isTrue);
      expect(
        engine.snapshot(clock.now()).events.length,
        eventsBefore + 1,
        reason: 'напоминания и трей включаются одним обновлением настроек',
      );
      expect(key('settings-desktop-error'), findsNothing);
      expect(
        tester.widget<SwitchListTile>(key('settings-notifications')).value,
        isTrue,
      );
      final tray = tester.widget<SwitchListTile>(
        key('settings-minimize-to-tray'),
      );
      expect(tray.value, isTrue);
      expect(tray.onChanged, isNull);
    },
  );

  testWidgets(
    'если система не дала трей, включение напоминаний не включает строгий '
    'режим',
    (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          notificationsEnabled: false,
          strictMode: true,
        ),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = FakeDesktopPreferences(accepts: false);
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));
      await tap(tester, key('settings-notifications'));

      final saved = settings();
      expect(saved.notificationsEnabled, isFalse);
      expect(saved.strictMode, isTrue);
      expect(saved.strictModeActive, isFalse);
      expect(
        tester.widget<SwitchListTile>(key('settings-notifications')).value,
        isFalse,
        reason: 'локальное зеркало переключателя не должно врать',
      );
      expect(key('settings-desktop-error'), findsOneWidget);
    },
  );

  testWidgets(
    'импорт действующего строгого режима без трея выключает строгий режим',
    (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(strictMode: true),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = FakeDesktopPreferences(accepts: false);
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(
        saved.strictMode,
        isFalse,
        reason:
            'импортированные настройки не должны молча оставлять строгий '
            'режим без трея',
      );
      expect(saved.strictModeActive, isFalse);
      expect(
        saved.notificationsEnabled,
        isTrue,
        reason: 'напоминания остаются такими, какими пришли в файле',
      );
      expect(key('settings-desktop-error'), findsOneWidget);
      expect(
        tester.widget<SwitchListTile>(key('settings-strict-mode')).value,
        isFalse,
      );
    },
  );

  group('настройки платформы', () {
    const linuxStrictNoTraySubtitle =
        'Строгий режим недоступен: нужен хост StatusNotifierItem '
        '(расширение AppIndicator, например в GNOME)';
    const linuxStrictSubtitle =
        'Через 15 секунд предложенный отдых начнётся сам: окно выйдет на весь '
        'экран и удержит внимание в пределах возможностей рабочего окружения; '
        'на Wayland композитор может не дать удержать окно поверх других';
    const linuxAutostartWithStrict =
        'Приложение стартует автоматически при входе в систему. Без автозапуска '
        'после перезагрузки строгий режим не работает, пока приложение не '
        'запустят вручную';
    const linuxAutostartWithoutStrict =
        'Приложение стартует автоматически при входе в систему. Без автозапуска '
        'после перезагрузки оно не запустится, пока его не откроют вручную';

    FakeDesktopPreferences linuxDesktop({bool trayAvailable = false}) =>
        FakeDesktopPreferences(
          supportsStrictMode: true,
          trayAvailable: trayAvailable,
          trayNeedsStatusNotifierHost: true,
        );

    testWidgets('на Linux без хоста трея строгий режим неактивен и объяснён', (
      tester,
    ) async {
      final desktop = linuxDesktop(trayAvailable: false);
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      final strict = tester.widget<SwitchListTile>(key('settings-strict-mode'));
      expect(strict.onChanged, isNull);
      expect(strict.value, isFalse);
      expect(find.text(linuxStrictNoTraySubtitle), findsOneWidget);
      expect(find.textContaining('15 секунд'), findsNothing);
      expect(find.textContaining('Wayland'), findsNothing);
    });

    testWidgets(
      'на Linux с хостом трея строгий режим активен и предупреждает о '
      'Wayland',
      (tester) async {
        final desktop = linuxDesktop(trayAvailable: true);
        await tester.pumpWidget(
          WorkRestApp(
            engine: engine,
            clock: clock,
            desktopPreferences: desktop,
          ),
        );
        await openSettings(tester);

        final strict = tester.widget<SwitchListTile>(
          key('settings-strict-mode'),
        );
        expect(strict.onChanged, isNotNull);
        expect(strict.value, isFalse);
        expect(find.text(linuxStrictSubtitle), findsOneWidget);
        expect(find.textContaining('Wayland'), findsOneWidget);
      },
    );

    testWidgets('на Linux включение строгого режима включает напоминания и '
        'сворачивание в трей', (tester) async {
      engine = WorkDayEngine(
        settings: RhythmSettings.defaults.copyWith(notificationsEnabled: false),
      );
      final desktop = linuxDesktop(trayAvailable: true);
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      final eventsBefore = engine.snapshot(clock.now()).events.length;
      await tap(tester, key('settings-strict-mode'));

      final saved = settings();
      expect(saved.strictMode, isTrue);
      expect(saved.notificationsEnabled, isTrue);
      expect(saved.minimizeToTray, isTrue);
      expect(saved.strictModeActive, isTrue);
      expect(desktop.closeToTray, isTrue);
      expect(engine.snapshot(clock.now()).events.length, eventsBefore + 1);
      final tray = tester.widget<SwitchListTile>(
        key('settings-minimize-to-tray'),
      );
      expect(tray.value, isTrue);
      expect(tray.onChanged, isNull);
      expect(key('settings-desktop-error'), findsNothing);
    });

    testWidgets('на Linux отказ трея при включении строгого режима называет '
        'StatusNotifierItem', (tester) async {
      final desktop = linuxDesktop(trayAvailable: true)..accepts = false;
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      await tap(tester, key('settings-strict-mode'));

      expect(settings().strictMode, isFalse);
      expect(settings().notificationsEnabled, isTrue);
      expect(
        tester.widget<SwitchListTile>(key('settings-strict-mode')).value,
        isFalse,
      );
      final error = tester.widget<Text>(key('settings-desktop-error'));
      expect(error.data, contains('StatusNotifierItem'));
      expect(error.data, contains('недоступен'));
      expect(error.data, contains('строгий режим не включён'));
      expect(find.textContaining('не разрешила свернуть'), findsNothing);
      expect(key('settings-desktop-notice'), findsNothing);
    });

    testWidgets('на Linux без хоста трея переключатель трея неактивен и '
        'объяснён, автозапуск доступен', (tester) async {
      final desktop = linuxDesktop(trayAvailable: false);
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      final trayTile = key('settings-minimize-to-tray');
      final tray = tester.widget<SwitchListTile>(trayTile);
      expect(tray.onChanged, isNull);
      expect(tray.value, isFalse);
      expect(
        find.descendant(
          of: trayTile,
          matching: find.textContaining('StatusNotifierItem'),
        ),
        findsOneWidget,
      );
      expect(find.textContaining('AppIndicator'), findsWidgets);
      expect(find.textContaining('GNOME'), findsWidgets);
      expect(
        find.textContaining('панели задач'),
        findsNothing,
        reason: 'на Linux подпись не обещает механику Windows',
      );
      expect(find.textContaining('Показать скрытые значки'), findsNothing);
      expect(
        tester.widget<SwitchListTile>(key('settings-strict-mode')).onChanged,
        isNull,
      );

      final autostart = tester.widget<SwitchListTile>(
        key('settings-launch-at-startup'),
      );
      expect(
        autostart.onChanged,
        isNotNull,
        reason: 'автозапуск работает и без хоста трея',
      );
      expect(find.text(linuxAutostartWithoutStrict), findsOneWidget);
      expect(find.textContaining('строгий режим'), findsNothing);
      expect(find.textContaining('Windows'), findsNothing);

      await tap(tester, key('settings-launch-at-startup'));
      expect(desktop.launchAtStartup, isTrue);
      expect(settings().launchAtStartup, isTrue);
    });

    testWidgets('на Linux с хостом трея переключатель трея доступен, подписи '
        'без Windows', (tester) async {
      final desktop = linuxDesktop(trayAvailable: true);
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      final trayTile = key('settings-minimize-to-tray');
      final tray = tester.widget<SwitchListTile>(trayTile);
      expect(tray.onChanged, isNotNull);
      expect(
        find.descendant(
          of: trayTile,
          matching: find.textContaining('области уведомлений'),
        ),
        findsOneWidget,
      );
      expect(find.textContaining('панели задач'), findsNothing);
      expect(find.textContaining('Показать скрытые значки'), findsNothing);
      expect(find.text(linuxAutostartWithStrict), findsOneWidget);
      expect(find.textContaining('Windows'), findsNothing);
      expect(
        tester.widget<SwitchListTile>(key('settings-strict-mode')).onChanged,
        isNotNull,
      );
      expect(find.text(linuxStrictSubtitle), findsOneWidget);

      await tap(tester, trayTile);
      expect(desktop.closeToTray, isTrue);
      expect(settings().minimizeToTray, isTrue);
    });

    testWidgets('на Linux включение напоминаний при сохранённом строгом режиме '
        'включает трей', (tester) async {
      engine = WorkDayEngine(
        settings: RhythmSettings.defaults.copyWith(
          notificationsEnabled: false,
          strictMode: true,
        ),
      );
      final desktop = linuxDesktop(trayAvailable: true);
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      await tap(tester, key('settings-notifications'));

      final saved = settings();
      expect(saved.notificationsEnabled, isTrue);
      expect(saved.strictMode, isTrue);
      expect(saved.strictModeActive, isTrue);
      expect(saved.minimizeToTray, isTrue);
      expect(desktop.closeToTray, isTrue);
      expect(key('settings-desktop-error'), findsNothing);
    });

    testWidgets('на Linux отказ трея при включении напоминаний называет '
        'StatusNotifierItem', (tester) async {
      engine = WorkDayEngine(
        settings: RhythmSettings.defaults.copyWith(
          notificationsEnabled: false,
          strictMode: true,
        ),
      );
      final desktop = linuxDesktop(trayAvailable: true)..accepts = false;
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      await tap(tester, key('settings-notifications'));

      final saved = settings();
      expect(saved.notificationsEnabled, isFalse);
      expect(saved.strictMode, isTrue);
      expect(saved.strictModeActive, isFalse);
      expect(
        tester.widget<SwitchListTile>(key('settings-notifications')).value,
        isFalse,
      );
      final error = tester.widget<Text>(key('settings-desktop-error'));
      expect(error.data, contains('StatusNotifierItem'));
      expect(error.data, contains('напоминания не включены'));
      expect(error.data, contains('строгий режим не действует'));
    });

    testWidgets('на Linux импорт strictMode с хостом трея оставляет режим и '
        'включает сворачивание в трей', (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          strictMode: true,
          minimizeToTray: false,
        ),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = linuxDesktop(trayAvailable: true);
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(saved.strictMode, isTrue);
      expect(saved.strictModeActive, isTrue);
      expect(
        saved.minimizeToTray,
        isTrue,
        reason: 'действующему строгому режиму нужен запущенный процесс',
      );
      expect(desktop.closeToTray, isTrue);
      expect(key('settings-desktop-error'), findsNothing);
      expect(key('settings-desktop-notice'), findsNothing);
      final strict = tester.widget<SwitchListTile>(key('settings-strict-mode'));
      expect(strict.value, isTrue);
      expect(strict.onChanged, isNotNull);
      final tray = tester.widget<SwitchListTile>(
        key('settings-minimize-to-tray'),
      );
      expect(tray.value, isTrue);
      expect(tray.onChanged, isNull);
    });

    testWidgets('на Linux импорт strictMode при выключенных напоминаниях '
        'сохраняет недействующий режим', (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          strictMode: true,
          notificationsEnabled: false,
        ),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = linuxDesktop(trayAvailable: true);
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(saved.strictMode, isTrue);
      expect(saved.strictModeActive, isFalse);
      expect(saved.notificationsEnabled, isFalse);
      expect(
        desktop.closeToTray,
        isNull,
        reason: 'недействующий строгий режим не требует сворачивания в трей',
      );
      expect(key('settings-desktop-error'), findsNothing);
      expect(key('settings-desktop-notice'), findsNothing);
      expect(
        tester.widget<SwitchListTile>(key('settings-strict-mode')).value,
        isTrue,
      );
    });

    testWidgets('на Linux импорт strictMode без хоста трея выключает его и '
        'объясняет', (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(strictMode: true),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = linuxDesktop(trayAvailable: false);
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(saved.strictMode, isFalse);
      expect(saved.strictModeActive, isFalse);
      expect(desktop.closeToTray, isNull);
      expect(key('settings-desktop-error'), findsNothing);
      expect(key('settings-desktop-notice'), findsOneWidget);
      final strictNotice = tester.widget<Text>(key('settings-desktop-notice'));
      expect(strictNotice.data, contains('Строгий режим на Linux недоступен'));
      expect(strictNotice.data, contains('StatusNotifierItem'));
      expect(strictNotice.data, contains('после импорта'));
      final strict = tester.widget<SwitchListTile>(key('settings-strict-mode'));
      expect(strict.value, isFalse);
      expect(strict.onChanged, isNull);
    });

    testWidgets('на Linux импорт strictMode при отказе трея выключает его и '
        'показывает Linux-ошибку', (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(strictMode: true),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = linuxDesktop(trayAvailable: true)..accepts = false;
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(saved.strictMode, isFalse);
      expect(saved.strictModeActive, isFalse);
      final error = tester.widget<Text>(key('settings-desktop-error'));
      expect(error.data, contains('StatusNotifierItem'));
      expect(error.data, contains('строгий режим выключен после импорта'));
      expect(key('settings-desktop-notice'), findsNothing);
    });

    testWidgets('на Linux импорт minimizeToTray без хоста трея выключает его '
        'и объясняет', (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          minimizeToTray: true,
          launchAtStartup: true,
        ),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = linuxDesktop(trayAvailable: false);
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(saved.minimizeToTray, isFalse);
      expect(saved.launchAtStartup, isTrue);
      expect(key('settings-desktop-error'), findsNothing);
      expect(key('settings-desktop-notice'), findsOneWidget);
      final trayNotice = tester.widget<Text>(key('settings-desktop-notice'));
      expect(trayNotice.data, contains('StatusNotifierItem'));
      expect(trayNotice.data, contains('сворачивание в трей'));
      expect(trayNotice.data, contains('после импорта'));
      final tray = tester.widget<SwitchListTile>(
        key('settings-minimize-to-tray'),
      );
      expect(tray.value, isFalse);
      expect(tray.onChanged, isNull);
    });

    testWidgets('на Linux импорт strictMode и minimizeToTray без трея '
        'выключает оба и объясняет', (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(
          strictMode: true,
          minimizeToTray: true,
        ),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = linuxDesktop(trayAvailable: false);
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(saved.strictMode, isFalse);
      expect(saved.minimizeToTray, isFalse);
      expect(saved.notificationsEnabled, isTrue);
      expect(key('settings-desktop-error'), findsNothing);
      expect(key('settings-desktop-notice'), findsOneWidget);
      final bothNotice = tester.widget<Text>(key('settings-desktop-notice'));
      expect(bothNotice.data, contains('Строгий режим на Linux недоступен'));
      expect(bothNotice.data, contains('StatusNotifierItem'));
      expect(bothNotice.data, contains('сворачивание в трей'));
    });

    testWidgets('импорт strictMode на десктопе без поддержки выключает его без '
        'Linux-объяснения', (tester) async {
      final imported = PersistedDocument(
        settings: RhythmSettings.defaults.copyWith(strictMode: true),
        journal: const <WorkDayEvent>[],
      );
      final gateway = FakeFileGateway(picked: imported.toJsonString());
      final desktop = FakeDesktopPreferences(
        supportsStrictMode: false,
        trayAvailable: true,
      );
      await tester.pumpWidget(
        WorkRestApp(
          engine: engine,
          clock: clock,
          fileGateway: gateway,
          desktopPreferences: desktop,
        ),
      );
      await openSettings(tester);

      await tap(tester, key('settings-import'));
      await tap(tester, key('import-confirm'));

      final saved = settings();
      expect(saved.strictMode, isFalse);
      expect(saved.strictModeActive, isFalse);
      expect(key('settings-desktop-error'), findsNothing);
      expect(key('settings-desktop-notice'), findsOneWidget);
      final notice = tester.widget<Text>(key('settings-desktop-notice'));
      expect(
        notice.data,
        contains('Строгий режим на этой платформе пока недоступен'),
      );
      expect(notice.data, isNot(contains('На Linux')));
      expect(notice.data, isNot(contains('StatusNotifierItem')));
      final strict = tester.widget<SwitchListTile>(key('settings-strict-mode'));
      expect(strict.value, isFalse);
      expect(strict.onChanged, isNull);
    });

    testWidgets('десктоп без строгого режима не называется Linux без признака '
        'хоста трея', (tester) async {
      final desktop = FakeDesktopPreferences(
        supportsStrictMode: false,
        trayAvailable: false,
      );
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      expect(
        find.text('Строгий режим на этой платформе пока недоступен'),
        findsOneWidget,
      );
      expect(find.textContaining('На Linux'), findsNothing);
      expect(find.textContaining('StatusNotifierItem'), findsNothing);
      expect(
        find.text(
          'Приложение стартует автоматически при входе в систему. '
          'Без автозапуска после перезагрузки оно не запустится, '
          'пока его не откроют вручную',
        ),
        findsOneWidget,
      );
    });

    testWidgets('на Windows подписи и активность переключателей прежние', (
      tester,
    ) async {
      final desktop = FakeDesktopPreferences();
      await tester.pumpWidget(
        WorkRestApp(engine: engine, clock: clock, desktopPreferences: desktop),
      );
      await openSettings(tester);

      final strict = tester.widget<SwitchListTile>(key('settings-strict-mode'));
      expect(strict.onChanged, isNotNull);
      expect(
        find.text(
          'Через 15 секунд предложенный отдых начнётся сам: '
          'приложение выйдет на передний план и удержит внимание '
          'на отдыхе в пределах возможностей системы',
        ),
        findsOneWidget,
      );
      final tray = tester.widget<SwitchListTile>(
        key('settings-minimize-to-tray'),
      );
      expect(tray.onChanged, isNotNull);
      expect(
        find.text(
          'Выключено: крестик закрывает приложение. '
          'Включено: свёрнутое или закрытое окно '
          'прячется в трей, ритм и напоминания '
          'продолжаются, а значок живёт в области '
          'уведомлений — если его не видно, откройте '
          '«Показать скрытые значки» на панели задач',
        ),
        findsOneWidget,
      );
      expect(
        find.text(
          'Приложение стартует автоматически при входе в Windows. '
          'Без автозапуска после перезагрузки строгий режим не '
          'работает, пока приложение не запустят вручную',
        ),
        findsOneWidget,
      );
      expect(find.textContaining('На Linux'), findsNothing);
      expect(find.textContaining('StatusNotifierItem'), findsNothing);

      await tap(tester, key('settings-strict-mode'));

      final saved = settings();
      expect(saved.strictMode, isTrue);
      expect(saved.notificationsEnabled, isTrue);
      expect(saved.minimizeToTray, isTrue);
      expect(desktop.closeToTray, isTrue);
      final lockedTray = tester.widget<SwitchListTile>(
        key('settings-minimize-to-tray'),
      );
      expect(lockedTray.value, isTrue);
      expect(lockedTray.onChanged, isNull);
      expect(find.textContaining('нужен запущенный процесс'), findsOneWidget);
    });
  });

  testWidgets('импорт пары «строгий включён, напоминания выключены» не ломает '
      'экран', (tester) async {
    final imported = PersistedDocument(
      settings: RhythmSettings.defaults.copyWith(
        notificationsEnabled: false,
        strictMode: true,
      ),
      journal: const <WorkDayEvent>[],
    );
    final gateway = FakeFileGateway(picked: imported.toJsonString());
    final desktop = FakeDesktopPreferences();
    await tester.pumpWidget(
      WorkRestApp(
        engine: engine,
        clock: clock,
        fileGateway: gateway,
        desktopPreferences: desktop,
      ),
    );
    await openSettings(tester);

    await tap(tester, key('settings-import'));
    await tap(tester, key('import-confirm'));

    final saved = settings();
    expect(saved.strictMode, isTrue);
    expect(saved.notificationsEnabled, isFalse);
    expect(saved.strictModeActive, isFalse);
    expect(
      desktop.closeToTray,
      isNull,
      reason: 'недействующий строгий режим не требует сворачивания в трей',
    );
    expect(key('settings-desktop-error'), findsNothing);
    expect(find.byType(SettingsScreen), findsOneWidget);
    expect(
      tester.widget<SwitchListTile>(key('settings-notifications')).value,
      isFalse,
    );
    expect(
      tester.widget<SwitchListTile>(key('settings-strict-mode')).value,
      isTrue,
    );
    final tray = tester.widget<SwitchListTile>(
      key('settings-minimize-to-tray'),
    );
    expect(tray.value, isFalse);
    expect(
      tray.onChanged,
      isNotNull,
      reason: 'пока режим не действует, трей остаётся обычным выбором',
    );
  });
}

/// Десктопные интеграции, которые тест может включать, ограничивать и
/// «отклонять». По умолчанию — прежняя Windows-оболочка: всё поддержано.
final class FakeDesktopPreferences implements DesktopPreferences {
  FakeDesktopPreferences({
    this.supported = true,
    this.accepts = true,
    bool? supportsStrictMode,
    bool? trayAvailable,
    this.trayNeedsStatusNotifierHost = false,
  }) : _supportsStrictMode = supportsStrictMode ?? supported,
       _trayAvailable = trayAvailable ?? supported;

  final bool supported;
  bool accepts;
  final bool _supportsStrictMode;
  final bool _trayAvailable;
  bool? closeToTray;
  bool? launchAtStartup;

  @override
  bool get isSupported => supported;

  @override
  bool get supportsStrictMode => _supportsStrictMode;

  @override
  bool get strictModeAvailable =>
      _supportsStrictMode && (!trayNeedsStatusNotifierHost || _trayAvailable);

  @override
  bool get trayAvailable => _trayAvailable;

  @override
  final bool trayNeedsStatusNotifierHost;

  @override
  Future<bool> setCloseToTray(bool enabled) async {
    if (!accepts || !_trayAvailable) {
      return false;
    }
    closeToTray = enabled;
    return true;
  }

  @override
  Future<bool> setLaunchAtStartup(bool enabled) async {
    if (!accepts) {
      return false;
    }
    launchAtStartup = enabled;
    return true;
  }
}

/// Порт напоминаний, который запоминает последнюю раскладку.
final class RecordingReminders implements RestReminderPort {
  final List<RestReminder> planned = <RestReminder>[];

  @override
  Future<void> cancelAll({RestReminder? keep}) async => planned.clear();

  @override
  Future<void> dismiss(RestReminder reminder) async => planned.remove(reminder);

  @override
  Future<void> schedule(RestReminder reminder) async => planned.add(reminder);
}

/// Разрешения напоминаний, которыми управляет тест: сначала точных будильников
/// нет, после запроса они выдаются.
final class FakeReminderStatus implements ReminderStatusSource {
  FakeReminderStatus(this._status);

  ReminderStatus _status;
  int exactAlarmRequests = 0;
  int fullScreenIntentRequests = 0;

  @override
  Future<ReminderStatus> read() async => _status;

  @override
  Future<ReminderStatus> requestExactAlarms() async {
    exactAlarmRequests++;
    _status = ReminderStatus(
      exactAlarms: true,
      notificationsAllowed: _status.notificationsAllowed,
      fullScreenIntent: _status.fullScreenIntent,
      batteryOptimizationsIgnored: _status.batteryOptimizationsIgnored,
      onlyWhileRunning: _status.onlyWhileRunning,
      oemBackgroundHint: _status.oemBackgroundHint,
    );
    return _status;
  }

  @override
  Future<ReminderStatus> requestFullScreenIntent() async {
    fullScreenIntentRequests++;
    // Фейк моделирует согласие человека в системном диалоге.
    _status = ReminderStatus(
      exactAlarms: _status.exactAlarms,
      notificationsAllowed: _status.notificationsAllowed,
      fullScreenIntent: FullScreenIntentPermission.granted,
      batteryOptimizationsIgnored: _status.batteryOptimizationsIgnored,
      onlyWhileRunning: _status.onlyWhileRunning,
      oemBackgroundHint: _status.oemBackgroundHint,
    );
    return _status;
  }
}
