// Трей намеренно использует классический API пакета: приложению нужен
// значок с пунктами меню, а новые nativeapi-биндинги строят меню собственными
// билдерами.
// ignore_for_file: deprecated_member_use

// Триггер меню: плагин включает его только на Linux, поэтому на Windows правый
// клик по значку по умолчанию ничего не показывает.
import 'package:tray_manager/legacy.dart';
import 'package:tray_manager/tray_manager.dart' show ContextMenuTrigger;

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
