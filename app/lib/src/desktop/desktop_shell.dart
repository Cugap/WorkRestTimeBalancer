// Трей и окно намеренно используют классический API пакетов: новые
// nativeapi-биндинги строят меню собственными билдерами, а приложению нужен
// трей с двумя пунктами и перехват закрытия окна. Мост помечен deprecated,
// поэтому предупреждения подавлены осознанно — это единственное место, где
// они возникают.
// ignore_for_file: deprecated_member_use

import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
// Трей на классическом API пакета: приложению нужен значок с пунктами меню,
// а новые nativeapi-биндинги строят меню собственными билдерами.
import 'package:tray_manager/legacy.dart';
import 'package:work_rest_core/work_rest_core.dart';

import '../clock.dart';
import '../window_activation.dart';
import 'autostart.dart';
import 'strict_hold.dart';
import 'tray_host_probe.dart';
import 'tray_port.dart';

/// Возможности оболочки, нужные экрану настроек. Порт отделён, чтобы экран
/// проверялся без трея и автозапуска.
///
/// Оболочка есть на Windows и Linux, а признаки говорят о возможностях
/// платформы, а не о её имени: `isSupported` — есть ли десктопные интеграции
/// вообще, `supportsStrictMode` — есть ли удержание окна строгого режима,
/// `strictModeAvailable` — доступен ли строгий режим сейчас с учётом трея,
/// `trayAvailable` — доступен ли трей сейчас, `trayNeedsStatusNotifierHost` —
/// зависит ли трей от внешнего хоста StatusNotifierItem (Linux).
abstract interface class DesktopPreferences {
  /// Десктопные интеграции доступны: Windows и Linux.
  bool get isSupported;

  /// Строгий режим с удержанием окна доступен платформе: Windows и Linux.
  /// Это свойство платформы, а не текущая доступность: на Linux режиму ещё
  /// нужен работающий трей.
  bool get supportsStrictMode;

  /// Строгий режим доступен сейчас: платформа его поддерживает, а если трей
  /// зависит от внешнего хоста StatusNotifierItem (Linux), трей должен
  /// работать. На Windows отказ трея режим не выключает: попытка включения
  /// честно покажет ошибку.
  bool get strictModeAvailable;

  /// Трей доступен сейчас: на Windows всегда, если запуск не сорвался, на
  /// Linux — по проверке хоста и успешному подъёму.
  bool get trayAvailable;

  /// Трею нужен внешний хост StatusNotifierItem (Linux). На Windows трей
  /// встроен в систему и такого хоста не требует.
  bool get trayNeedsStatusNotifierHost;

  /// Закрытие окна сворачивает приложение в трей.
  Future<bool> setCloseToTray(bool enabled);

  /// Приложение запускается вместе с системой.
  Future<bool> setLaunchAtStartup(bool enabled);
}

/// Публикация меню в трей: оболочка пересобирает его после смены состояния
/// дня, чтобы пункты соответствовали фазе.
abstract interface class TrayMenuRefresher {
  Future<void> refresh();
}

/// Трей и поведение окна на Windows и Linux.
///
/// Ядро о трее не знает: ритм и напоминания идут как обычно, а трей только
/// прячет окно и даёт открыть приложение или завершить рабочий день. На Linux
/// оболочка при старте выключает в ядре настройки, недоступные без трея
/// (строгий режим и сворачивание в трей без хоста StatusNotifierItem или при
/// сбое подъёма трея), и сохраняет сессию. Ошибки платформы логируются:
/// интеграции не должны срывать работу приложения.
final class DesktopShell
    with TrayListener
    implements DesktopPreferences, TrayMenuRefresher, StrictHoldPort {
  DesktopShell({
    required this.engine,
    required this.clock,
    AutostartPort? autostart,
    TargetPlatform? platform,
    TrayHostProbe? trayHostProbe,
    TrayPort? tray,
    this.saveSession,
  }) : _platform = platform,
       autostart = autostart ?? defaultAutostart(platform),
       _trayHostProbe = trayHostProbe ?? defaultTrayHostProbe,
       _tray = tray ?? const PlatformTray();

  /// Ключ пункта меню «Открыть».
  static const String openItemKey = 'open';

  /// Ключ пункта меню «Завершить рабочий день».
  static const String finishItemKey = 'finish';

  /// Ключ пункта меню «Выход».
  static const String exitItemKey = 'exit';

  final WorkDayEngine engine;
  final Clock clock;
  final AutostartPort autostart;
  final TargetPlatform? _platform;
  final TrayHostProbe _trayHostProbe;
  final TrayPort _tray;

  /// Сохранить сессию после того, как оболочка выключила недоступную
  /// платформе настройку при старте. Null — сохранять некуда (тесты и
  /// свободная оболочка).
  final Future<void> Function()? saveSession;

  /// Канал раннера: поведение окна при закрытии задаёт он.
  static const MethodChannel _windowChannel = MethodChannel(
    'work_rest/desktop',
  );

  bool _closeToTray = false;
  bool _started = false;
  bool _trayAvailable = false;
  bool _trayStarted = false;
  bool _trayUnavailable = false;

  TargetPlatform get _targetPlatform => _platform ?? defaultTargetPlatform;

  @override
  bool get isSupported =>
      _targetPlatform == TargetPlatform.windows ||
      _targetPlatform == TargetPlatform.linux;

  @override
  bool get supportsStrictMode =>
      _targetPlatform == TargetPlatform.windows ||
      _targetPlatform == TargetPlatform.linux;

  @override
  bool get strictModeAvailable =>
      supportsStrictMode && (!trayNeedsStatusNotifierHost || trayAvailable);

  @override
  bool get trayAvailable => _targetPlatform == TargetPlatform.windows
      ? !_trayUnavailable
      : _trayAvailable;

  @override
  bool get trayNeedsStatusNotifierHost =>
      _targetPlatform == TargetPlatform.linux;

  /// Значок трея: на Linux PNG (загрузчик изображений не обещает `.ico`), на
  /// Windows прежний ICO.
  String get _trayIconPath => _targetPlatform == TargetPlatform.linux
      ? 'assets/tray_icon.png'
      : 'assets/tray_icon.ico';

  /// Показать окно приложения: из трея или из уведомления.
  VoidCallback? onOpenRequested;

  /// Выйти из приложения: оболочка сохраняет данные и завершает процесс.
  /// Без этого пункта при включённом трее приложение нечем закрыть.
  VoidCallback? onExitRequested;

  bool get closeToTray => _closeToTray;

  /// Поднять трей и подписаться на закрытие окна. Вызывается один раз при
  /// запуске; повторный вызов ничего не делает.
  ///
  /// Сбой автозапуска не должен ломать трей, поэтому каждый шаг ловит ошибку
  /// сам. На Windows сбой трея не лишает приложение перехвата закрытия, а на
  /// Linux без трея перехват намеренно не включается и строгий режим
  /// выключается.
  Future<void> start() async {
    if (!isSupported || _started) {
      return;
    }
    _started = true;

    final settings = engine.snapshot(clock.now()).settings;
    if (_targetPlatform == TargetPlatform.linux) {
      await _startLinux(settings);
      return;
    }
    await _startWindows(settings);
  }

  /// Старт на Windows: прежний порядок и прежнее поведение. Если трей не
  /// поднялся, перехват закрытия выключается: спрятанное окно нечем было бы
  /// вернуть без значка.
  Future<void> _startWindows(RhythmSettings settings) async {
    _trayUnavailable = false;
    // Действующий строгий режим требует работающего процесса: окно должно
    // сворачиваться в трей. Рассогласованная сохранённая пара (импорт или
    // старый документ) не должна оставить строгий режим без сворачивания,
    // поэтому при старте достаточно любого из двух признаков. Настройку в
    // ядре это не меняет: лишнего события журнала нет.
    _closeToTray = settings.minimizeToTray || settings.strictModeActive;
    // Раннер перехватывает закрытие окна сам: сообщаем ему решение.
    await _attempt(
      'close',
      () => _windowChannel.invokeMethod<void>('setCloseToTray', _closeToTray),
    );

    // Автозапуск приводится к настройке при каждом старте: так реестр
    // восстанавливается, даже если запись потерялась.
    await _syncAutostart(settings);

    final trayStarted = await _attempt('tray', _startTray);
    if (trayStarted) {
      return;
    }
    _trayUnavailable = true;
    // Значок мог успеть появиться до ошибки меню или подписки: убираем
    // частично поднятый трей, чтобы не оставить висящий значок.
    await _attempt('tray cleanup', _tray.destroy);
    if (_closeToTray) {
      await _attempt(
        'close',
        () => _windowChannel.invokeMethod<void>('setCloseToTray', false),
      );
      _closeToTray = false;
    }
  }

  /// Старт на Linux: сначала проверяется хост StatusNotifierItem. Без него
  /// трей не поднимается и закрытие окна не перехватывается — иначе закрытое
  /// окно нечем было бы вернуть. Без доступного трея строгий режим и
  /// сворачивание в трей выключаются в ядре и сохраняются в сессию.
  /// Автозапуск синхронизируется в любом случае.
  Future<void> _startLinux(RhythmSettings settings) async {
    _trayAvailable = await _checkTrayHost();
    settings = await _disableUnavailableSettings(settings);
    await _syncAutostart(settings);
    if (!_trayAvailable) {
      return;
    }
    final trayStarted = await _attempt('tray', _startTray);
    if (!trayStarted) {
      _trayAvailable = false;
      // Значок мог успеть появиться до ошибки меню или подписки: убираем
      // частично поднятый трей, чтобы не оставить висящий значок.
      await _attempt('tray cleanup', _tray.destroy);
      // Трей так и не поднялся: сохранённые строгий режим и сворачивание в
      // трей выключаем, иначе они останутся в документе обещанием
      // несуществующего трея.
      await _disableUnavailableSettings(settings);
      return;
    }
    // Перехват закрытия включается только после успешного подъёма трея.
    final desired = settings.minimizeToTray || settings.strictModeActive;
    final applied = await _invokeWindowMethod<void>('setCloseToTray', desired);
    _closeToTray = desired && applied;
  }

  /// Привести системный автозапуск к настройке ядра. Одинаково для Windows и
  /// Linux: ошибка автозапуска логируется и не срывает остальные шаги старта.
  Future<bool> _syncAutostart(RhythmSettings settings) => _attempt(
    'autostart',
    () => autostart.setEnabled(settings.launchAtStartup),
  );

  /// Выключить в ядре настройки, недоступные платформе сейчас: строгий режим
  /// без поддержки платформы или без трея на Linux и сворачивание в трей без
  /// хоста. Ядро о платформах не знает, поэтому оболочка сама обновляет
  /// настройки и просит сохранить сессию, чтобы выключенное не вернулось после
  /// перезапуска.
  Future<RhythmSettings> _disableUnavailableSettings(
    RhythmSettings settings,
  ) async {
    final updated = settings.copyWith(
      strictMode: strictModeAvailable ? null : false,
      minimizeToTray: trayAvailable ? null : false,
    );
    if (updated == settings) {
      return settings;
    }
    final now = clock.now();
    final result = engine.updateSettings(now, updated);
    if (result is! WorkDayCommandAccepted) {
      // Ядро отклоняет любую кандидатскую настройку, если в действующих
      // настройках есть нарушение диапазонов (например, из повреждённого
      // файла), а чинить чужие значения или сбрасывать ритм оболочка не
      // вправе. Отказ логируется: без изменения ядра или потери ритма
      // выключить недоступную настройку в таком документе нельзя.
      debugPrint('desktop: cannot disable unavailable settings: $result');
      return settings;
    }
    final save = saveSession;
    if (save != null) {
      try {
        await save();
      } on Object catch (error) {
        debugPrint('desktop: cannot save settings: $error');
      }
    }
    return engine.snapshot(now).settings;
  }

  Future<bool> _checkTrayHost() async {
    try {
      return await _trayHostProbe().timeout(trayHostCheckTimeout);
    } on Object catch (error) {
      debugPrint('desktop: tray host check failed: $error');
      return false;
    }
  }

  Future<void> _startTray() async {
    await _tray.setIcon(_trayIconPath);
    await _tray.setToolTip('WorkRestTimeBalancer');
    await _applyMenu();
    _tray.addListener(this);
    _trayStarted = true;
  }

  /// Выполнить шаг интеграции, не давая его ошибке сорвать остальные.
  /// Возвращает, завершился ли шаг успешно.
  Future<bool> _attempt(String step, Future<void> Function() body) async {
    try {
      await body();
      return true;
    } on Object catch (error) {
      debugPrint('desktop: $step unavailable: $error');
      return false;
    }
  }

  /// Пункты меню трея для текущего состояния: открыть окно, завершить рабочий
  /// день (когда он идёт) и выйти из приложения.
  ///
  /// Вынесено отдельным методом, чтобы состав меню проверялся тестом: значок в
  /// трее руками не нажимается, а без пункта «Выход» приложение нечем закрыть.
  @visibleForTesting
  List<MenuItem> menuItems() {
    final snapshot = engine.snapshot(clock.now());
    final canFinish = snapshot.availableCommands.contains(
      WorkDayCommand.finish,
    );
    // В меню трея нет экрана вокруг пункта, поэтому подпись называет предмет
    // целиком: «Завершить» без контекста читается как «закрыть приложение».
    const finishLabel = 'Завершить рабочий день';
    return [
      MenuItem(key: openItemKey, label: 'Открыть приложение'),
      MenuItem(
        key: finishItemKey,
        label: canFinish ? finishLabel : '$finishLabel (недоступно)',
      ),
      MenuItem(key: exitItemKey, label: 'Выход'),
    ];
  }

  /// Пункты меню зависят от фазы: завершать можно только идущий день.
  Future<void> _applyMenu() async {
    await _tray.setContextMenu(Menu(items: menuItems()));
  }

  /// Обновить трей после смены состояния: меню показывает, что можно сейчас.
  /// При недоступном трее обновлять нечего.
  @override
  Future<void> refresh() async {
    if (!isSupported || !_started || !trayAvailable) {
      return;
    }
    try {
      await _applyMenu();
    } on Object catch (error) {
      debugPrint('desktop: cannot refresh menu: $error');
    }
  }

  void _showWindow() {
    activateAppWindow();
    // Человек открыл окно сам: после следующего строгого отдыха оно останется
    // на экране, а не вернётся в трей, как было до предложения.
    unawaited(markUserOpened());
    onOpenRequested?.call();
  }

  /// Отметить, что человек сам открыл приложение из трея. Признак живёт в
  /// раннере вместе с видимостью окна: программный подъём предложения его не
  /// сбрасывает.
  Future<void> markUserOpened() async {
    if (!isSupported) {
      return;
    }
    await _invokeWindowMethod<void>('markUserOpened');
  }

  @override
  Future<bool> setCloseToTray(bool enabled) async {
    if (!isSupported) {
      _closeToTray = enabled;
      return false;
    }
    if (enabled && !trayAvailable) {
      _closeToTray = false;
      return false;
    }
    if (!trayAvailable) {
      // Без трея перехват и так не включался: выключать нечего.
      _closeToTray = false;
      return true;
    }
    final previous = _closeToTray;
    _closeToTray = enabled;
    // Решение принимает раннер: он перехватывает закрытие окна.
    final applied = await _invokeWindowMethod<void>('setCloseToTray', enabled);
    // На Windows прежнее поведение при сбое канала не меняем. На Linux
    // откатываем флаг, чтобы состояние оболочки не расходилось с раннером.
    if (!applied && _targetPlatform == TargetPlatform.linux) {
      _closeToTray = previous;
    }
    return applied;
  }

  @override
  Future<bool> setLaunchAtStartup(bool enabled) async {
    if (!isSupported) {
      return false;
    }
    return autostart.setEnabled(enabled);
  }

  /// Удержать окно на время строгого отдыха. Решение принимает раннер: на
  /// Windows и Linux (X11 — в полном объёме, Wayland — в пределах возможностей
  /// композитора) он разворачивает окно, перехватывает закрытие и возвращает
  /// его наверх. Удержания нет на платформах без `supportsStrictMode`
  /// (Android), а ошибка канала не должна срывать отдых.
  @override
  Future<void> setHold(bool hold) async {
    if (!supportsStrictMode) {
      return;
    }
    await _invokeWindowMethod<void>('setStrictHold', hold);
  }

  /// Вызвать метод канала раннера. Отсутствие плагина и ошибка платформы
  /// логируются и считаются отказом: интеграция — лучшее усилие и не должна
  /// срывать отдых.
  Future<bool> _invokeWindowMethod<T>(
    String method, [
    Object? arguments,
  ]) async {
    try {
      await _windowChannel.invokeMethod<T>(method, arguments);
      return true;
    } on MissingPluginException catch (error) {
      debugPrint('desktop: window channel unavailable: $error');
      return false;
    } on PlatformException catch (error) {
      debugPrint('desktop: window channel failed: $error');
      return false;
    } on Object catch (error) {
      debugPrint('desktop: window channel failed: $error');
      return false;
    }
  }

  /// Пункт меню трея.
  @override
  void onTrayMenuItemClick(MenuItem menuItem) {
    switch (menuItem.key) {
      case openItemKey:
        _showWindow();
      case finishItemKey:
        engine.finishWorkDay(clock.now());
        refresh();
      case exitItemKey:
        onExitRequested?.call();
    }
  }

  /// Клик по значку трея открывает окно: привычное поведение Windows.
  @override
  void onTrayIconMouseDown() => _showWindow();

  /// Отпустить платформенные подписки.
  Future<void> dispose() async {
    if (!isSupported || !_started) {
      return;
    }
    if (_trayStarted) {
      _tray.removeListener(this);
      try {
        await _tray.destroy();
      } on Object catch (error) {
        debugPrint('desktop: cannot destroy tray: $error');
      }
      _trayStarted = false;
      _trayAvailable = false;
      if (_targetPlatform == TargetPlatform.windows) {
        _trayUnavailable = true;
      }
    }
    _started = false;
  }
}
