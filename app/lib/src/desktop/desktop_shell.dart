// Трей и окно намеренно используют классический API пакетов: новые
// nativeapi-биндинги строят меню собственными билдерами, а приложению нужен
// трей с двумя пунктами и перехват закрытия окна. Мост помечен deprecated,
// поэтому предупреждения подавлены осознанно — это единственное место, где
// они возникают.
// ignore_for_file: deprecated_member_use

import 'dart:async';
import 'dart:io';

import 'package:dbus/dbus.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
// Трей на классическом API пакета: приложению нужен значок с пунктами меню,
// а новые nativeapi-биндинги строят меню собственными билдерами.
import 'package:tray_manager/legacy.dart';
// Триггер меню: плагин включает его только на Linux, поэтому на Windows правый
// клик по значку по умолчанию ничего не показывает.
import 'package:tray_manager/tray_manager.dart' show ContextMenuTrigger;
import 'package:win32_registry/win32_registry.dart';
import 'package:work_rest_core/work_rest_core.dart';

import '../clock.dart';
import '../window_activation.dart';
import 'strict_hold.dart';

/// Автозапуск вместе с системой. Ядро хранит только настройку, а запись в
/// систему делает этот порт: правила ритма и экраны о реестре не знают.
abstract interface class AutostartPort {
  Future<bool> isEnabled();
  Future<bool> setEnabled(bool enabled);
}

/// Автозапуск через ключ Run текущего пользователя: права администратора не
/// нужны, а запись действует только для этого пользователя (ADR-0005).
final class RegistryAutostart implements AutostartPort {
  RegistryAutostart({String? executable})
    : _executable = executable ?? Platform.resolvedExecutable;

  /// Ключ автозапуска текущего пользователя.
  static const String runKeyPath =
      r'Software\Microsoft\Windows\CurrentVersion\Run';

  /// Имя значения в ключе автозапуска.
  static const String valueName = 'WorkRestTimeBalancer';

  final String _executable;

  @override
  Future<bool> isEnabled() async {
    if (!Platform.isWindows) {
      return false;
    }
    try {
      final key = CURRENT_USER.open(runKeyPath);
      try {
        return key.getString(valueName) != null;
      } finally {
        key.close();
      }
    } on Object catch (error) {
      debugPrint('autostart: cannot read: $error');
      return false;
    }
  }

  @override
  Future<bool> setEnabled(bool enabled) async {
    if (!Platform.isWindows) {
      return false;
    }
    try {
      final key = CURRENT_USER.create(runKeyPath);
      try {
        if (enabled) {
          // Кавычки нужны, если в пути есть пробелы.
          key.setValue(valueName, RegistryValue.string('"$_executable"'));
        } else if (key.getString(valueName) != null) {
          key.removeValue(valueName);
        }
      } finally {
        key.close();
      }
      // Честный ответ: проверяем, что запись действительно применилась.
      return await isEnabled() == enabled;
    } on Object catch (error) {
      debugPrint('autostart: cannot write: $error');
      return false;
    }
  }
}

/// Автозапуск Linux через XDG autostart: файл `.desktop` в
/// `$XDG_CONFIG_HOME/autostart`, а без него — в `$HOME/.config/autostart`.
///
/// По умолчанию используется абсолютный путь к текущему исполняемому файлу;
/// окружение и каталог можно подменить в тестах.
final class XdgAutostart implements AutostartPort {
  XdgAutostart({
    String? executable,
    Map<String, String>? environment,
    String? directory,
    String? home,
    String? configHome,
  }) : this._(
         executable ?? Platform.resolvedExecutable,
         environment,
         directory,
         home,
         configHome,
       );

  XdgAutostart._(
    this._executable,
    this._environment,
    this._directory,
    this._home,
    this._configHome,
  );

  /// Имя файла автозапуска в каталоге `autostart`.
  static const String fileName = 'work-rest-time-balancer.desktop';

  final String _executable;
  final Map<String, String>? _environment;
  final String? _directory;
  final String? _home;
  final String? _configHome;

  /// Каталог автозапуска или null, если ни `XDG_CONFIG_HOME`, ни `HOME` не
  /// заданы: тогда автозапуск включить некуда.
  Directory? get _autostartDirectory {
    final directory = _directory;
    if (directory != null) {
      return Directory(directory);
    }
    final environment = _environment ?? Platform.environment;
    final configHome = _configHome ?? environment['XDG_CONFIG_HOME'];
    if (configHome != null && configHome.isNotEmpty) {
      return Directory(_joinPath(configHome, ['autostart']));
    }
    final home = _home ?? environment['HOME'];
    if (home != null && home.isNotEmpty) {
      return Directory(_joinPath(home, ['.config', 'autostart']));
    }
    return null;
  }

  File? get _file {
    final directory = _autostartDirectory;
    if (directory == null) {
      return null;
    }
    return File(_joinPath(directory.path, [fileName]));
  }

  @override
  Future<bool> isEnabled() async {
    final file = _file;
    if (file == null) {
      return false;
    }
    try {
      return await file.exists();
    } on Object catch (error) {
      debugPrint('autostart: cannot read: $error');
      return false;
    }
  }

  @override
  Future<bool> setEnabled(bool enabled) async {
    final file = _file;
    if (file == null) {
      return false;
    }
    try {
      if (enabled) {
        await file.parent.create(recursive: true);
        await file.writeAsString(_desktopEntry(), flush: true);
      } else if (await file.exists()) {
        await file.delete();
      }
    } on Object catch (error) {
      debugPrint('autostart: cannot write: $error');
      return false;
    }
    // Честный ответ: проверяем, что файл действительно появился или исчез.
    return await isEnabled() == enabled;
  }

  /// Содержимое файла автозапуска. Окно при входе в систему показывается как
  /// обычное видимое: никаких аргументов, прячущих его в трей, нет.
  String _desktopEntry() {
    return '[Desktop Entry]\n'
        'Type=Application\n'
        'Name=WorkRestTimeBalancer\n'
        'Exec=${_execArgument(_executable)}\n'
        'Terminal=false\n'
        'X-GNOME-Autostart-enabled=true\n';
  }

  /// Аргумент `Exec` в кавычках по правилам Desktop Entry: спецсимволы
  /// экранируются сначала для quoting в Exec, затем общим правилом строк
  /// Desktop Entry (обратный слэш удваивается).
  static String _execArgument(String executable) {
    final escaped = StringBuffer();
    for (final rune in executable.runes) {
      final char = String.fromCharCode(rune);
      if (char == '"' || char == '`' || char == r'$' || char == r'\') {
        escaped.write(r'\');
        escaped.write(char);
      } else if (char == '%') {
        // Полевые коды вида %f не должны появляться из пути.
        escaped.write('%%');
      } else {
        escaped.write(char);
      }
    }
    final quoted = '"$escaped"';
    final out = StringBuffer();
    for (final rune in quoted.runes) {
      final char = String.fromCharCode(rune);
      switch (char) {
        case r'\':
          out.write(r'\\');
        case '\n':
          out.write(r'\n');
        case '\t':
          out.write(r'\t');
        case '\r':
          out.write(r'\r');
        default:
          out.write(char);
      }
    }
    return out.toString();
  }

  static String _joinPath(String base, List<String> parts) {
    var result = base;
    for (final part in parts) {
      if (result.endsWith('/') || result.endsWith(r'\')) {
        result = '$result$part';
      } else {
        result = '$result${Platform.pathSeparator}$part';
      }
    }
    return result;
  }
}

/// Платформенный автозапуск по умолчанию: XDG на Linux, реестр на Windows.
AutostartPort defaultAutostart([TargetPlatform? platform]) {
  final target = platform ?? defaultTargetPlatform;
  return target == TargetPlatform.linux
      ? XdgAutostart()
      : RegistryAutostart();
}

/// Имя хоста StatusNotifierItem в сессионном D-Bus.
const String statusNotifierWatcherName = 'org.kde.StatusNotifierWatcher';

/// Сколько ждать ответа проверки хоста трея: недоступный D-Bus не должен
/// задерживать старт приложения.
const Duration trayHostCheckTimeout = Duration(seconds: 2);

/// Проверка доступности хоста трея. Возвращает false при любой ошибке,
/// отказе или таймауте.
typedef TrayHostProbe = Future<bool> Function();

/// Проверка хоста трея в сессионном D-Bus: без
/// `org.kde.StatusNotifierWatcher` иконка StatusNotifierItem не появится ни в
/// одной панели.
Future<bool> defaultTrayHostProbe() async {
  DBusClient? client;
  try {
    client = DBusClient.session();
    final result = await client
        .callMethod(
          destination: 'org.freedesktop.DBus',
          path: DBusObjectPath('/org/freedesktop/DBus'),
          interface: 'org.freedesktop.DBus',
          name: 'NameHasOwner',
          values: const [DBusString(statusNotifierWatcherName)],
          replySignature: DBusSignature.boolean,
        )
        .timeout(trayHostCheckTimeout);
    final values = result.returnValues;
    return values.isNotEmpty && values.first.asBoolean();
  } on Object catch (error) {
    debugPrint('desktop: tray host check failed: $error');
    return false;
  } finally {
    try {
      await client?.close();
    } on Object catch (error) {
      debugPrint('desktop: cannot close tray host check: $error');
    }
  }
}

/// Операции трея, которые нужны оболочке. Порт отделён, чтобы тесты
/// проверяли оболочку без настоящего значка и хоста StatusNotifier.
abstract interface class TrayPort {
  Future<void> setIcon(String iconPath);
  Future<void> setToolTip(String toolTip);
  Future<void> setContextMenu(Menu menu);
  void addListener(TrayListener listener);
  void removeListener(TrayListener listener);
  Future<void> destroy();
}

/// Настоящий трей через `tray_manager` (StatusNotifierItem на Linux).
final class PlatformTray implements TrayPort {
  const PlatformTray();

  @override
  Future<void> setIcon(String iconPath) => trayManager.setIcon(iconPath);

  @override
  Future<void> setToolTip(String toolTip) => trayManager.setToolTip(toolTip);

  @override
  Future<void> setContextMenu(Menu menu) async {
    await trayManager.setContextMenu(menu);
    // Меню открывается правым кликом по значку. Плагин выставляет этот триггер
    // только на Linux; на Windows по умолчанию меню не показывается вовсе.
    trayManager.trayIcon?.setContextMenuTrigger(
      ContextMenuTrigger.rightClicked,
    );
  }

  @override
  void addListener(TrayListener listener) => trayManager.addListener(listener);

  @override
  void removeListener(TrayListener listener) =>
      trayManager.removeListener(listener);

  @override
  Future<void> destroy() => trayManager.destroy();
}

/// Возможности оболочки, нужные экрану настроек. Порт отделён, чтобы экран
/// проверялся без трея и автозапуска.
///
/// Оболочка есть на Windows и Linux, а признаки говорят о возможностях
/// платформы, а не о её имени: `isSupported` — есть ли десктопные интеграции
/// вообще, `supportsStrictMode` — есть ли удержание окна строгого режима,
/// `trayAvailable` — доступен ли трей сейчас.
abstract interface class DesktopPreferences {
  /// Десктопные интеграции доступны: Windows и Linux.
  bool get isSupported;

  /// Строгий режим с удержанием окна доступен: только Windows.
  bool get supportsStrictMode;

  /// Трей доступен сейчас: на Windows всегда, на Linux — по проверке хоста.
  bool get trayAvailable;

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
/// оболочка при старте выключает в ядре настройки, которые платформа не
/// поддерживает (строгий режим и сворачивание в трей без хоста
/// StatusNotifierItem), и сохраняет сессию. Ошибки платформы логируются:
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

  TargetPlatform get _targetPlatform => _platform ?? defaultTargetPlatform;

  @override
  bool get isSupported =>
      _targetPlatform == TargetPlatform.windows ||
      _targetPlatform == TargetPlatform.linux;

  @override
  bool get supportsStrictMode => _targetPlatform == TargetPlatform.windows;

  @override
  bool get trayAvailable =>
      _targetPlatform == TargetPlatform.windows ? true : _trayAvailable;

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
  /// Linux без трея перехват намеренно не включается.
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

  /// Старт на Windows: прежний порядок и прежнее поведение.
  Future<void> _startWindows(RhythmSettings settings) async {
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
    await _attempt(
      'autostart',
      () => autostart.setEnabled(settings.launchAtStartup),
    );

    await _attempt('tray', _startTray);
  }

  /// Старт на Linux: сначала проверяется хост StatusNotifierItem. Без него
  /// трей не поднимается и закрытие окна не перехватывается — иначе закрытое
  /// окно нечем было бы вернуть. Автозапуск синхронизируется в любом случае.
  /// Недоступные платформе настройки выключаются в ядре до их применения.
  Future<void> _startLinux(RhythmSettings settings) async {
    _trayAvailable = await _checkTrayHost();
    settings = await _disableUnavailableSettings(settings);
    await _attempt(
      'autostart',
      () => autostart.setEnabled(settings.launchAtStartup),
    );
    if (!_trayAvailable) {
      return;
    }
    final trayStarted = await _attempt('tray', _startTray);
    if (!trayStarted) {
      _trayAvailable = false;
      // Значок мог успеть появиться до ошибки меню или подписки: убираем
      // частично поднятый трей, чтобы не оставить висящий значок.
      await _attempt('tray cleanup', _tray.destroy);
      // Трей так и не поднялся: сохранённое сворачивание в трей выключаем,
      // иначе оно останется в документе обещанием несуществующего трея.
      await _disableUnavailableSettings(settings);
      return;
    }
    // Перехват закрытия включается только после успешного подъёма трея.
    final desired = settings.minimizeToTray || settings.strictModeActive;
    final applied = await _invokeWindowMethod<void>(
      'setCloseToTray',
      desired,
    );
    _closeToTray = desired && applied;
  }

  /// Выключить в ядре настройки, недоступные платформе сейчас: строгий режим
  /// без удержания окна и сворачивание в трей без хоста. Ядро о платформах не
  /// знает, поэтому оболочка сама обновляет настройки и просит сохранить
  /// сессию, чтобы выключенное не вернулось после перезапуска.
  Future<RhythmSettings> _disableUnavailableSettings(
    RhythmSettings settings,
  ) async {
    final updated = settings.copyWith(
      strictMode: supportsStrictMode ? null : false,
      minimizeToTray: trayAvailable ? null : false,
    );
    if (updated == settings) {
      return settings;
    }
    final now = clock.now();
    final result = engine.updateSettings(now, updated);
    if (result is! WorkDayCommandAccepted) {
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
    if (!applied) {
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

  /// Удержать окно на время строгого отдыха. Решение принимает раннер:
  /// полноэкранный topmost-режим, перехват закрытия и сворачивания.
  /// Удержания нет на платформах без `supportsStrictMode` (Linux, Android), а
  /// ошибка канала не должна срывать отдых.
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
    }
    _started = false;
  }
}
