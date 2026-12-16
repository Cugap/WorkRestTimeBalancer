import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_time_balancer/src/desktop/autostart.dart';

void main() {
  late Directory tempDir;

  setUp(() async {
    tempDir = await Directory.systemTemp.createTemp('wrb-xdg-autostart-');
  });

  tearDown(() async {
    if (await tempDir.exists()) {
      await tempDir.delete(recursive: true);
    }
  });

  String path(List<String> parts) =>
      [tempDir.path, ...parts].join(Platform.pathSeparator);

  File autostartFileUnder(List<String> dirParts) => File(
    path([
      ...dirParts,
      XdgAutostart.fileName,
    ]),
  );

  test('создаёт файл автозапуска с ожидаемым содержимым и кавычками', () async {
    final autostart = XdgAutostart(
      executable: '/opt/Work Rest/work_rest_time_balancer',
      environment: {'XDG_CONFIG_HOME': tempDir.path},
    );

    expect(await autostart.isEnabled(), isFalse);
    expect(await autostart.setEnabled(true), isTrue);
    expect(await autostart.isEnabled(), isTrue);

    final file = autostartFileUnder(['autostart']);
    expect(await file.exists(), isTrue);
    expect(
      await file.readAsString(),
      '[Desktop Entry]\n'
      'Type=Application\n'
      'Name=WorkRestTimeBalancer\n'
      'Exec="/opt/Work Rest/work_rest_time_balancer"\n'
      'Terminal=false\n'
      'X-GNOME-Autostart-enabled=true\n',
    );
  });

  test('путь с пробелами и спецсимволами экранируется по Desktop Entry', () async {
    final autostart = XdgAutostart(
      executable: r'/opt/My "App" $HOME/a\b%c',
      environment: {'XDG_CONFIG_HOME': tempDir.path},
    );

    expect(await autostart.setEnabled(true), isTrue);

    final content = await autostartFileUnder(['autostart']).readAsString();
    expect(
      content,
      contains(r'Exec="/opt/My \\"App\\" \\$HOME/a\\\\b%%c"' '\n'),
    );
  });

  test('XDG_CONFIG_HOME важнее HOME', () async {
    final configHome = path(['xdg']);
    final home = path(['home']);
    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      environment: {'XDG_CONFIG_HOME': configHome, 'HOME': home},
    );

    expect(await autostart.setEnabled(true), isTrue);

    expect(
      await File(
        [configHome, 'autostart', XdgAutostart.fileName].join(
          Platform.pathSeparator,
        ),
      ).exists(),
      isTrue,
    );
    expect(
      await File(
        [
          home,
          '.config',
          'autostart',
          XdgAutostart.fileName,
        ].join(Platform.pathSeparator),
      ).exists(),
      isFalse,
    );
  });

  test('без XDG_CONFIG_HOME пишет в HOME/.config/autostart', () async {
    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      environment: {'HOME': tempDir.path},
    );

    expect(await autostart.setEnabled(true), isTrue);
    expect(await autostart.isEnabled(), isTrue);
    expect(
      await autostartFileUnder(['.config', 'autostart']).exists(),
      isTrue,
    );
  });

  test('пустой XDG_CONFIG_HOME считается отсутствующим', () async {
    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      environment: {'XDG_CONFIG_HOME': '', 'HOME': tempDir.path},
    );

    expect(await autostart.setEnabled(true), isTrue);
    expect(
      await autostartFileUnder(['.config', 'autostart']).exists(),
      isTrue,
    );
  });

  test('isEnabled отражает наличие файла, созданного извне', () async {
    final file = autostartFileUnder(['autostart']);
    await file.parent.create(recursive: true);
    await file.writeAsString('test');

    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      environment: {'XDG_CONFIG_HOME': tempDir.path},
    );

    expect(await autostart.isEnabled(), isTrue);
  });

  test('setEnabled(false) удаляет файл и возвращает фактическое состояние', () async {
    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      environment: {'XDG_CONFIG_HOME': tempDir.path},
    );

    expect(await autostart.setEnabled(true), isTrue);
    expect(await autostartFileUnder(['autostart']).exists(), isTrue);

    expect(await autostart.setEnabled(false), isTrue);
    expect(await autostartFileUnder(['autostart']).exists(), isFalse);
    expect(await autostart.isEnabled(), isFalse);

    // Файла уже нет — фактическое состояние всё равно «выключено».
    expect(await autostart.setEnabled(false), isTrue);
  });

  test('без HOME и XDG_CONFIG_HOME setEnabled возвращает false', () async {
    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      environment: const <String, String>{},
    );

    expect(await autostart.isEnabled(), isFalse);
    expect(await autostart.setEnabled(true), isFalse);
    expect(await autostart.setEnabled(false), isFalse);
  });

  test('каталог можно подставить напрямую', () async {
    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      directory: path(['custom', 'autostart']),
    );

    expect(await autostart.setEnabled(true), isTrue);
    expect(
      await File(
        [
          tempDir.path,
          'custom',
          'autostart',
          XdgAutostart.fileName,
        ].join(Platform.pathSeparator),
      ).exists(),
      isTrue,
    );
  });

  test('явный каталог важнее окружения', () async {
    final autostart = XdgAutostart(
      executable: '/usr/bin/work_rest_time_balancer',
      environment: {'XDG_CONFIG_HOME': path(['ignored'])},
      directory: path(['explicit', 'autostart']),
    );

    expect(await autostart.setEnabled(true), isTrue);
    expect(
      await File(
        [
          tempDir.path,
          'explicit',
          'autostart',
          XdgAutostart.fileName,
        ].join(Platform.pathSeparator),
      ).exists(),
      isTrue,
    );
    expect(
      await File(
        [tempDir.path, 'ignored', 'autostart', XdgAutostart.fileName].join(
          Platform.pathSeparator,
        ),
      ).exists(),
      isFalse,
    );
  });
}
