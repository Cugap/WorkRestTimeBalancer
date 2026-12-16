import 'dart:async';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:work_rest_core/work_rest_core.dart';

import 'src/clock.dart';
import 'src/desktop/autostart.dart';
import 'src/desktop/desktop_shell.dart';
import 'src/desktop/strict_hold.dart';
import 'src/diagnostics/diagnostics_controller.dart';
import 'src/diagnostics/diagnostics_log.dart';
import 'src/file_picker_document_gateway.dart';
import 'src/notifications/reminder_status.dart';
import 'src/notifications/rest_notifications.dart';
import 'src/persistence.dart';
import 'src/preferences_document_store.dart';
import 'src/rest_screen.dart';
import 'src/strict/background_service.dart';
import 'src/strict/keep_screen_on.dart';
import 'src/strict_mode_ticker.dart';
import 'src/window_activation.dart';
import 'src/work_day_screen.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  // Журнал диагностики читается до восстановления рабочего дня: в нём должны
  // остаться события прошлого запуска, даже если процесс потом заморозят.
  final diagnostics = DiagnosticsLog(store: PreferencesDiagnosticsStore());
  await diagnostics.load();
  diagnostics.record('приложение запущено');
  // Напоминания инициализируются до восстановления рабочего дня: первая же
  // смена состояния передаёт ядру готовый порт.
  final notifications = RestNotifications(diagnostics: diagnostics);
  await notifications.initialize();
  final session = await WorkDaySession.restore(
    SharedPreferencesDocumentStore(),
    reminders: notifications,
  );
  final clock = MonotonicClock();
  // Трей на Windows и Linux: окно можно свернуть, а ритм и напоминания
  // продолжатся. Автозапуск выбирается по платформе: реестр Windows или XDG
  // autostart Linux. На Linux оболочка при старте выключает недоступные
  // настройки (строгий режим и сворачивание в трей без хоста) и сохраняет
  // сессию.
  final desktop = DesktopShell(
    engine: session.engine,
    clock: clock,
    autostart: defaultAutostart(),
    saveSession: session.save,
  );
  await desktop.start();
  // Выход из меню трея: снять напоминания, сохранить день и завершить процесс.
  // При включённом трее это единственный способ закрыть приложение.
  desktop.onExitRequested = () async {
    await notifications.cancelAll();
    await session.save();
    await desktop.dispose();
    exit(0);
  };
  runApp(
    WorkRestApp(
      session: session,
      clock: clock,
      notifications: notifications,
      desktop: desktop,
      // Удержание экрана включённым во время строгого предложения и отдыха.
      // На других платформах адаптер ничего не делает.
      keepScreenOn: const AndroidKeepScreenOn(),
      // Foreground-сервис, который не даёт системе заморозить процесс, пока
      // действует строгий режим.
      strictBackground: const AndroidStrictBackground(),
      diagnosticsLog: diagnostics,
    ),
  );
}

class WorkRestApp extends StatefulWidget {
  WorkRestApp({
    super.key,
    WorkDayEngine? engine,
    WorkDaySession? session,
    this.clock,
    this.fileGateway,
    this.notifications,
    this.reminderStatus,
    this.desktop,
    this.desktopPreferences,
    this.strictHold,
    this.keepScreenOn,
    this.strictBackground,
    this.diagnosticsLog,
    TrayMenuRefresher? trayMenu,
  }) : session = session ?? WorkDaySession.inMemory(engine),
       // Меню трея — это тот же объект, что и трей: если вывести его из
       // `desktop`, забыть про обновление меню при сборке приложения нельзя.
       trayMenu = trayMenu ?? desktop;

  final WorkDaySession session;
  final Clock? clock;

  /// Файловый порт экспорта и импорта; тесты подменяют его фейком.
  final DocumentFileGateway? fileGateway;

  /// Напоминания платформы; null — приложение работает без них (тесты,
  /// платформы без плагина).
  final RestNotifications? notifications;

  /// Состояние разрешений напоминаний для экрана настроек; по умолчанию — сам
  /// адаптер напоминаний.
  final ReminderStatusSource? reminderStatus;

  /// Трей и автозапуск на Windows и Linux; null — платформа без них (тесты,
  /// Android).
  final DesktopShell? desktop;

  /// Возможности оболочки для экрана настроек; по умолчанию — сам трей. Тесты
  /// подменяют их фейком, не поднимая ни трей, ни автозапуск.
  final DesktopPreferences? desktopPreferences;

  /// Удержание окна Windows на строгом отдыхе; по умолчанию — сам трей. Тесты
  /// подменяют его фейком, не трогая окно и канал раннера.
  final StrictHoldPort? strictHold;

  /// Меню трея, которое пересобирается после каждой смены состояния дня:
  /// иначе пункт «Завершить рабочий день» остаётся с прежней подписью.
  final TrayMenuRefresher? trayMenu;

  /// Удержание экрана включённым на Android; null — платформа без удержания
  /// (тесты, Windows). `main()` передаёт настоящий адаптер канала.
  final KeepScreenOnPort? keepScreenOn;

  /// Foreground-сервис строгого режима на Android; null — платформа без него
  /// (тесты, Windows). `main()` передаёт настоящий адаптер канала.
  final StrictBackgroundPort? strictBackground;

  /// Журнал диагностики; null — встроенная диагностика недоступна (тесты без
  /// журнала). `main()` передаёт журнал из локальных настроек.
  final DiagnosticsLog? diagnosticsLog;

  @override
  State<WorkRestApp> createState() => _WorkRestAppState();
}

class _WorkRestAppState extends State<WorkRestApp> {
  final Clock _fallbackClock = MonotonicClock();
  final GlobalKey<NavigatorState> _navigator = GlobalKey<NavigatorState>();
  late final AppLifecycleListener _lifecycle;
  late final DocumentTransfer _transfer;
  late final StrictModeTicker _strictTicker;
  late final KeepScreenOnController _keepScreenOn;
  late final StrictBackgroundController _backgroundService;

  /// Встроенная диагностика; null — журнал не передан (тесты).
  DiagnosticsController? _diagnostics;

  /// Сколько экранов отдыха открыто: маршрут оболочки, уведомления или кнопки
  /// главного экрана. Открытый экран тикер не дублирует.
  int _openRestScreens = 0;

  bool get _isRestScreenOpen => _openRestScreens > 0;

  Clock get _clock => widget.clock ?? _fallbackClock;

  /// Платформа умеет удерживать окно на строгом отдыхе. Фейковый порт в
  /// тестах означает ту же возможность, что и настоящий трей на Windows; на
  /// Linux строгого режима нет, поэтому опираемся на `supportsStrictMode`, а не
  /// на доступность десктопных интеграций вообще.
  bool get _windowHoldSupported =>
      widget.strictHold != null ||
      (widget.desktop?.supportsStrictMode ?? false);

  StrictHoldPort? get _holdPort => widget.strictHold ?? widget.desktop;

  @override
  void initState() {
    super.initState();
    _keepScreenOn = KeepScreenOnController(
      port: widget.keepScreenOn ?? const NoopKeepScreenOn(),
    );
    _backgroundService = StrictBackgroundController(
      port: widget.strictBackground ?? const NoopStrictBackground(),
      onDiagnostic: widget.diagnosticsLog?.record,
    );
    _transfer = DocumentTransfer(
      engine: widget.session.engine,
      gateway: widget.fileGateway ?? const FilePickerDocumentGateway(),
    );
    // Строгий тикер живёт в оболочке, а не в экране: он должен работать и
    // когда окно скрыто. Экранные тикеры на это время останавливаются.
    _strictTicker = StrictModeTicker(
      engine: widget.session.engine,
      clock: _clock,
      onStateChanged: _onStateChanged,
      onOpenRestScreen: _openRestScreen,
      isRestScreenOpen: () => _isRestScreenOpen,
      holdPort: _windowHoldSupported ? _holdPort : null,
      holdsWindow: _windowHoldSupported,
      // Тикет 07: флаг «экран включён» следует за теми же переходами
      // предложения и отдыха, в том числе когда тикает только оболочка.
      // Тикет 11: тот же снимок включает и держит foreground-сервис.
      onSnapshot: (snapshot) {
        _syncKeepScreenOn(snapshot);
        unawaited(_backgroundService.sync(snapshot));
      },
      onDiagnostic: widget.diagnosticsLog?.record,
      // Новое предложение показывается нативно: PendingIntent раннера явно
      // разрешает фоновый запуск Activity, и экран загорается после долгого
      // фона, когда уведомление плагина Activity уже не поднимает.
      onOffer: _showNativeOffer,
    );

    final diagnosticsLog = widget.diagnosticsLog;
    if (diagnosticsLog != null) {
      _diagnostics = DiagnosticsController(
        engine: widget.session.engine,
        clock: _clock,
        log: diagnosticsLog,
        notifications: widget.notifications,
        reminderStatus: widget.reminderStatus ?? widget.notifications,
        tickerRunning: () => _strictTicker.isRunning,
        lastTickAt: () => _strictTicker.lastTickAt,
      );
      diagnosticsLog.record('оболочка запущена');
    }

    // Уход в фон — последняя точка, где состояние ещё можно записать, а
    // возврат — момент, когда время могло уйти вперёд.
    _lifecycle = AppLifecycleListener(
      onPause: () {
        _save();
        widget.diagnosticsLog?.record('приложение на паузе');
      },
      onHide: () {
        _save();
        widget.diagnosticsLog?.record('приложение скрыто');
      },
      onResume: () {
        _resume();
        widget.diagnosticsLog?.record('возврат в приложение');
      },
    );

    final notifications = widget.notifications;
    if (notifications != null) {
      // Нажатие на напоминание — действие человека: окно нужно поднять и после
      // строгого отдыха оставить на экране, а не вернуть в трей.
      notifications.onOpenRequested = () =>
          _openRestScreen(userInitiated: true);
      WidgetsBinding.instance.addPostFrameCallback((_) => _askPermissions());
    }
    widget.desktop?.onOpenRequested = _openRestScreen;
    // Первый кадр: приложение могло запуститься уже во время предложения или
    // отдыха (например, из full-screen intent на заблокированном экране).
    // Тикер пересчитывается сразу: день мог уже идти при действующем строгом
    // режиме, и тогда тик нужен с первой секунды.
    _syncKeepScreenOn();
    _strictTicker.recompute();
  }

  @override
  void dispose() {
    _strictTicker.dispose();
    // Экран мог остаться удержанным, если оболочку уничтожают во время
    // строгого отдыха: снимаем флаг, пока Activity ещё жива.
    unawaited(_keepScreenOn.release());
    // Процесс завершается: foreground-сервис больше не нужен.
    unawaited(_backgroundService.release());
    _lifecycle.dispose();
    widget.notifications?.onOpenRequested = null;
    widget.desktop?.onOpenRequested = null;
    super.dispose();
  }

  void _save() => unawaited(widget.session.save());

  /// Показать новое предложение через раннер. Запланированное уведомление
  /// этого предложения снимается в адаптере, чтобы не было дубля.
  void _showNativeOffer(WorkDaySnapshot snapshot, WorkDayEvent offer) {
    final notifications = widget.notifications;
    final kind = snapshot.restKind;
    if (notifications == null || kind == null) {
      return;
    }
    final duration =
        snapshot.restDuration ??
        offer.plannedDuration ??
        const Duration(minutes: 3);
    unawaited(
      notifications.showOffer(
        RestReminder(
          at: offer.at,
          kind: kind,
          duration: duration,
          playSound: snapshot.settings.soundEnabled,
        ),
      ),
    );
  }

  /// Привести удержание экрана к текущей фазе. Состояние меняется в явных
  /// точках оболочки (старт, возврат из фона, закрытие экрана отдыха), а на
  /// тиках — через [StrictModeTicker.onSnapshot]: тикер строгого режима
  /// передаёт каждый снимок, поэтому фоновые переходы не теряются.
  void _syncKeepScreenOn([WorkDaySnapshot? snapshot]) {
    final current = snapshot ?? widget.session.engine.snapshot(_clock.now());
    unawaited(_keepScreenOn.sync(current));
  }

  /// Смена состояния: сохранить документ и пересобрать меню трея, чтобы оно
  /// показывало, что можно сделать сейчас.
  void _onStateChanged() {
    _save();
    final trayMenu = widget.trayMenu;
    if (trayMenu != null) {
      unawaited(trayMenu.refresh());
    }
    // Включили или выключили строгий режим — тикер должен появиться или
    // остановиться, не дожидаясь следующей смены фазы. Его onSnapshot —
    // единственная точка синхронизации удержания экрана при смене состояния.
    _strictTicker.recompute();
  }

  /// Возврат в приложение: догнать время и пересчитать строгий тикер — пока
  /// процесс был в фоне, день мог сменить фазу или получить предложение.
  void _resume() {
    _replanReminders();
    _strictTicker.recompute();
    // Запуск сервиса из фона система могла запретить; возврат в приложение —
    // разрешённый момент, чтобы повторить попытку.
    unawaited(
      _backgroundService.sync(
        widget.session.engine.snapshot(_clock.now()),
        force: true,
      ),
    );
  }

  /// Снимок догоняет время, прошедшее в фоне, и заодно перепланирует
  /// напоминания: пока приложение было свёрнуто, точки отдыха могли сдвинуться,
  /// а разрешение на точные будильники — появиться.
  void _replanReminders() {
    unawaited(_replanIfPrecisionChanged());
    // Снимок удержания экрана на возврате передаёт onSnapshot тикера:
    // _resume сразу пересчитывает его, поэтому отдельная синхронизация здесь
    // не нужна.
  }

  /// Переписать раскладку, если разрешение на точные будильники изменилось:
  /// иначе настройки говорят «точные», а запланированные будильники остаются
  /// неточными до следующей смены состояния.
  Future<void> _replanIfPrecisionChanged() async {
    final notifications = widget.notifications;
    if (notifications == null) {
      return;
    }
    if (!await notifications.planPrecisionChanged()) {
      return;
    }
    widget.session.engine.replanReminders(_clock.now());
  }

  Future<void> _askPermissions() async {
    final notifications = widget.notifications;
    if (notifications == null) {
      return;
    }
    if (await notifications.launchedFromNotification()) {
      widget.diagnosticsLog?.record('приложение открыто из уведомления');
      _openRestScreen();
    }
    final settings = widget.session.engine.snapshot(_clock.now()).settings;
    if (settings.notificationsEnabled) {
      await notifications.requestPermissions();
      // Разрешение могли выдать прямо сейчас, и записанная в первом кадре
      // раскладка тогда неточная — переписываем её в новом режиме.
      await _replanIfPrecisionChanged();
    }
  }

  /// Нажатие на напоминание открывает экран отдыха — предложения или идущего
  /// отдыха. Если показывать нечего (отдых уже пропущен), экран не открывается.
  void _openRestScreen({bool userInitiated = false}) {
    final navigator = _navigator.currentState;
    if (navigator == null) {
      return;
    }
    final snapshot = widget.session.engine.snapshot(_clock.now());
    if (snapshot.phase != WorkDayPhase.restOffered &&
        snapshot.phase != WorkDayPhase.resting) {
      return;
    }
    // Нажатие на уведомление — действие человека: окно поднимается, даже если
    // экран отдыха уже открыт тикером. Программный тик открывает экран один
    // раз, поэтому поднимает окно только вместе с новым маршрутом.
    if (userInitiated) {
      final desktop = widget.desktop;
      if (desktop != null) {
        unawaited(desktop.markUserOpened());
      }
      activateAppWindow();
    }
    if (_isRestScreenOpen) {
      return;
    }
    // Уведомление могло открыть экран раньше тикера: это предложение уже
    // показано, и повторно его открывать нельзя.
    _strictTicker.markOfferHandled(snapshot);
    // Окно могло быть свёрнуто: тогда экран отдыха остался бы невидимым.
    if (!userInitiated) {
      activateAppWindow();
    }
    _openRestScreens++;
    unawaited(
      navigator
          .push(
            MaterialPageRoute<void>(
              builder: (_) => RestScreen(
                engine: widget.session.engine,
                clock: _clock,
                onStateChanged: _onStateChanged,
                // Удержание действует на всё строгое предложение и отдых:
                // экран, открытый в предложении, станет удержанным, когда
                // автостарт переведёт день в отдых. Сам экран блокирует
                // только отдых.
                hold:
                    _windowHoldSupported && snapshot.settings.strictModeActive,
              ),
            ),
          )
          .whenComplete(() {
            if (_openRestScreens > 0) {
              _openRestScreens--;
            }
            _syncKeepScreenOn();
          }),
    );
  }

  /// Главный экран открыл свой маршрут отдыха: тикер не должен дублировать
  /// его и не должен переоткрывать закрытый экран в том же предложении.
  void _workDayRestScreenOpened() {
    _openRestScreens++;
    _strictTicker.markCurrentOfferHandled();
  }

  void _workDayRestScreenClosed() {
    if (_openRestScreens > 0) {
      _openRestScreens--;
    }
  }

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'WorkRestTimeBalancer',
      navigatorKey: _navigator,
      theme: ThemeData(colorSchemeSeed: Colors.teal),
      home: WorkDayScreen(
        engine: widget.session.engine,
        clock: _clock,
        transfer: _transfer,
        onStateChanged: _onStateChanged,
        strictHoldSupported: _windowHoldSupported,
        onRestScreenOpened: _workDayRestScreenOpened,
        onRestScreenClosed: () {
          _workDayRestScreenClosed();
          // Отдых мог закончиться сам, пока экран был открыт: сверяем
          // удержание экрана с новой фазой.
          _syncKeepScreenOn();
        },
        reminderStatus: widget.reminderStatus ?? widget.notifications,
        desktop: widget.desktopPreferences ?? widget.desktop,
        diagnostics: _diagnostics,
      ),
    );
  }
}
