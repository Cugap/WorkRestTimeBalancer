import 'package:dbus/dbus.dart';
import 'package:flutter/foundation.dart';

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
