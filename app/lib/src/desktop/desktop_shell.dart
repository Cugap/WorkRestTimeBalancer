// Трей и окно намеренно используют классический API пакетов: новые
// nativeapi-биндинги строят меню собственными билдерами, а приложению нужен
// трей с двумя пунктами и перехват закрытия окна. Мост помечен deprecated,
// поэтому предупреждения подавлены осознанно — это единственное место, где
// они возникают.
// ignore_for_file: deprecated_member_use

import 'dart:async';
import 'dart:io';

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

/// Возможности оболочки Windows, нужные экрану настроек. Порт отделён, чтобы
/// экран проверялся без трея и реестра.
abstract interface class DesktopPreferences {
  /// Windows-интеграции доступны: есть и трей, и реестр.
  bool get isSupported;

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

/// Трей и поведение окна на Windows.
///
/// Ядро о трее не знает: ритм и напоминания идут как обычно, а трей только
/// прячет окно и даёт открыть приложение или завершить рабочий день. Ошибки
/// платформы логируются: интеграции не должны срывать работу приложения.
final class DesktopShell
    with TrayListener
    implements DesktopPreferences, TrayMenuRefresher, StrictHoldPort {
  DesktopShell({
    required this.engine,
    required this.clock,
    AutostartPort? autostart,
  }) : autostart = autostart ?? RegistryAutostart();

  /// Ключ пункта меню «Открыть».
  static const String openItemKey = 'open';

  /// Ключ пункта меню «Завершить рабочий день».
  static const String finishItemKey = 'finish';

  /// Ключ пункта меню «Выход».
  static const String exitItemKey = 'exit';

  final WorkDayEngine engine;
  final Clock clock;
  final AutostartPort autostart;

  /// Канал раннера: поведение окна при закрытии задаёт он.
  static const MethodChannel _windowChannel = MethodChannel(
    'work_rest/desktop',
  );

  bool _closeToTray = false;
  bool _started = false;

  @override
  bool get isSupported => Platform.isWindows;

  /// Показать окно приложения: из трея или из уведомления.
  VoidCallback? onOpenRequested;

  /// Выйти из приложения: оболочка сохраняет данные и завершает процесс.
  /// Без этого пункта при включённом трее приложение нечем закрыть.
  VoidCallback? onExitRequested;

  bool get closeToTray => _closeToTray;

  /// Поднять трей и подписаться на закрытие окна. Вызывается один раз при
  /// запуске; повторный вызов ничего не делает.
  ///
  /// Шаги независимы: сбой трея не должен лишать приложение защиты окна, а
  /// сбой автозапуска — ломать трей. Поэтому каждый шаг ловит ошибку сам.
  Future<void> start() async {
    if (!isSupported || _started) {
      return;
    }
    _started = true;

    final settings = engine.snapshot(clock.now()).settings;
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

    await _attempt('tray', () async {
      await trayManager.setIcon('assets/tray_icon.ico');
      await trayManager.setToolTip('WorkRestTimeBalancer');
      await _applyMenu();
      trayManager.addListener(this);
    });
  }

  /// Выполнить шаг интеграции, не давая его ошибке сорвать остальные.
  Future<void> _attempt(String step, Future<void> Function() body) async {
    try {
      await body();
    } on Object catch (error) {
      debugPrint('desktop: $step unavailable: $error');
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
    await trayManager.setContextMenu(Menu(items: menuItems()));
    // Меню открывается правым кликом по значку. Плагин выставляет этот триггер
    // только на Linux; на Windows по умолчанию меню не показывается вовсе.
    trayManager.trayIcon?.setContextMenuTrigger(
      ContextMenuTrigger.rightClicked,
    );
  }

  /// Обновить трей после смены состояния: меню показывает, что можно сейчас.
  @override
  Future<void> refresh() async {
    if (!isSupported || !_started) {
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
    _closeToTray = enabled;
    if (!isSupported) {
      return false;
    }
    // Решение принимает раннер: он перехватывает закрытие окна.
    return _invokeWindowMethod<void>('setCloseToTray', enabled);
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
  /// Вне Windows удержания нет, а ошибка канала не должна срывать отдых.
  @override
  Future<void> setHold(bool hold) async {
    if (!isSupported) {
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
    trayManager.removeListener(this);
    await trayManager.destroy();
    _started = false;
  }
}
