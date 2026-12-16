import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:win32_registry/win32_registry.dart';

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
/// окружение и каталог можно подменить в тестах. Окружение передаётся целиком:
/// явно заданная карта не смешивается с окружением процесса.
final class XdgAutostart implements AutostartPort {
  XdgAutostart({
    String? executable,
    Map<String, String>? environment,
    String? directory,
  }) : this._(
         executable ?? Platform.resolvedExecutable,
         environment,
         directory,
       );

  XdgAutostart._(this._executable, this._environment, this._directory);

  /// Имя файла автозапуска в каталоге `autostart`.
  static const String fileName = 'work-rest-time-balancer.desktop';

  final String _executable;
  final Map<String, String>? _environment;
  final String? _directory;

  /// Каталог автозапуска или null, если ни `XDG_CONFIG_HOME`, ни `HOME` не
  /// заданы: тогда автозапуск включить некуда.
  Directory? get _autostartDirectory {
    final directory = _directory;
    if (directory != null) {
      return Directory(directory);
    }
    final environment = _environment ?? Platform.environment;
    final configHome = environment['XDG_CONFIG_HOME'];
    if (configHome != null && configHome.isNotEmpty) {
      return Directory(_joinPath(configHome, ['autostart']));
    }
    final home = environment['HOME'];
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
