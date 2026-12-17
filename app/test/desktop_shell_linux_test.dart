// Трей проверяется на том же классическом API, что и в оболочке: меню и
// слушатель нельзя собрать через новые nativeapi-билдеры, не поднимая трей.
// ignore_for_file: deprecated_member_use

import 'dart:async';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tray_manager/legacy.dart';
import 'package:work_rest_core/work_rest_core.dart';
import 'package:work_rest_time_balancer/src/desktop/autostart.dart';
import 'package:work_rest_time_balancer/src/desktop/desktop_shell.dart';
import 'package:work_rest_time_balancer/src/desktop/tray_port.dart';
import 'package:work_rest_time_balancer/src/persistence.dart';

import 'debug_print_capture.dart';
import 'fake_clock.dart';
import 'fake_document_store.dart';

/// Автозапуск, который запоминает вызовы и может «отказать».
final class FakeAutostart implements AutostartPort {
  FakeAutostart({List<String>? events, this.accepts = true})
    : events = events ?? <String>[];

  final List<String> events;
  bool accepts;
  bool enabled = false;
  final List<bool> calls = <bool>[];

  @override
  Future<bool> isEnabled() async => enabled;

  @override
  Future<bool> setEnabled(bool value) async {
    calls.add(value);
    events.add('autostart:$value');
    if (!accepts) {
      return false;
    }
    enabled = value;
    return true;
  }
}

/// Трей, который запоминает вызовы и умеет «сломаться» на инициализации.
final class FakeTray implements TrayPort {
  FakeTray({List<String>? events}) : events = events ?? <String>[];

  final List<String> events;
  final List<String> icons = <String>[];
  final List<String> toolTips = <String>[];
  final List<Menu> menus = <Menu>[];
  int listenersAdded = 0;
  int listenersRemoved = 0;
  int destroyCalls = 0;
  Object? iconFailure;
  Object? menuFailure;

  @override
  Future<void> setIcon(String iconPath) async {
    final failure = iconFailure;
    if (failure != null) {
      throw failure;
    }
    icons.add(iconPath);
    events.add('tray:icon:$iconPath');
  }

  @override
  Future<void> setToolTip(String toolTip) async {
    toolTips.add(toolTip);
    events.add('tray:tooltip');
  }

  @override
  Future<void> setContextMenu(Menu menu) async {
    final failure = menuFailure;
    if (failure != null) {
      throw failure;
    }
    menus.add(menu);
    events.add('tray:menu');
  }

  @override
  void addListener(TrayListener listener) {
    listenersAdded++;
    events.add('tray:listener');
  }

  @override
  void removeListener(TrayListener listener) {
    listenersRemoved++;
    events.add('tray:removeListener');
  }

  @override
  Future<void> destroy() async {
    destroyCalls++;
    events.add('tray:destroy');
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  const windowChannel = MethodChannel('work_rest/desktop');

  late FakeClock clock;
  late WorkDayEngine engine;
  late List<MethodCall> windowCalls;
  late List<String> events;
  Object? channelFailure;

  setUp(() {
    clock = FakeClock(DateTime(2026, 3, 4, 9));
    engine = WorkDayEngine();
    windowCalls = <MethodCall>[];
    events = <String>[];
    channelFailure = null;
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(windowChannel, (call) async {
          windowCalls.add(call);
          events.add('channel:${call.method}:${call.arguments}');
          final failure = channelFailure;
          if (failure != null) {
            throw failure;
          }
          return null;
        });
  });

  tearDown(() {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(windowChannel, null);
    debugDefaultTargetPlatformOverride = null;
  });

  DesktopShell buildShell({
    TargetPlatform platform = TargetPlatform.linux,
    AutostartPort? autostart,
    TrayPort? tray,
    Future<bool> Function()? trayHostProbe,
    Future<void> Function()? saveSession,
  }) {
    return DesktopShell(
      engine: engine,
      clock: clock,
      platform: platform,
      autostart: autostart ?? FakeAutostart(events: events),
      tray: tray ?? FakeTray(events: events),
      trayHostProbe: trayHostProbe ?? () async => false,
      saveSession: saveSession,
    );
  }

  WorkDayEngine engineWith({
    bool minimizeToTray = false,
    bool launchAtStartup = false,
    bool strictMode = false,
  }) {
    return WorkDayEngine(
      settings: RhythmSettings(
        minimizeToTray: minimizeToTray,
        launchAtStartup: launchAtStartup,
        strictMode: strictMode,
      ),
    );
  }

  test('признаки платформы: Windows и Linux поддержаны, строгий режим есть на '
      'обоих', () {
    final windows = buildShell(platform: TargetPlatform.windows);
    expect(windows.isSupported, isTrue);
    expect(windows.supportsStrictMode, isTrue);
    expect(windows.strictModeAvailable, isTrue);
    expect(windows.trayAvailable, isTrue);
    expect(windows.trayNeedsStatusNotifierHost, isFalse);

    final linux = buildShell(platform: TargetPlatform.linux);
    expect(linux.isSupported, isTrue);
    expect(linux.supportsStrictMode, isTrue);
    expect(
      linux.strictModeAvailable,
      isFalse,
      reason: 'до проверки хоста трея строгий режим недоступен',
    );
    expect(
      linux.trayAvailable,
      isFalse,
      reason: 'до проверки хоста трея доступность неизвестна',
    );
    expect(linux.trayNeedsStatusNotifierHost, isTrue);

    final android = buildShell(platform: TargetPlatform.android);
    expect(android.isSupported, isFalse);
    expect(android.supportsStrictMode, isFalse);
    expect(android.strictModeAvailable, isFalse);
    expect(android.trayAvailable, isFalse);
    expect(android.trayNeedsStatusNotifierHost, isFalse);
  });

  test('платформа по умолчанию берётся из defaultTargetPlatform', () {
    debugDefaultTargetPlatformOverride = TargetPlatform.linux;

    final shell = DesktopShell(
      engine: engine,
      clock: clock,
      autostart: FakeAutostart(events: events),
      tray: FakeTray(events: events),
      trayHostProbe: () async => false,
    );

    expect(shell.isSupported, isTrue);
    expect(shell.supportsStrictMode, isTrue);
  });

  test('PNG-иконка трея лежит в assets и не меньше 64×64', () async {
    final bytes = await File('assets/tray_icon.png').readAsBytes();
    // PNG: сигнатура, затем IHDR с шириной и высотой в big-endian.
    expect(bytes.sublist(0, 8), [137, 80, 78, 71, 13, 10, 26, 10]);
    final width =
        (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
    final height =
        (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
    expect(width, greaterThanOrEqualTo(64));
    expect(height, greaterThanOrEqualTo(64));
  });

  test('defaultAutostart выбирает XDG на Linux и реестр на Windows', () {
    expect(defaultAutostart(TargetPlatform.linux), isA<XdgAutostart>());
    expect(defaultAutostart(TargetPlatform.windows), isA<RegistryAutostart>());

    debugDefaultTargetPlatformOverride = TargetPlatform.linux;
    expect(defaultAutostart(), isA<XdgAutostart>());
  });

  test('DesktopShell по умолчанию выбирает XDG на Linux', () {
    final shell = DesktopShell(
      engine: engine,
      clock: clock,
      platform: TargetPlatform.linux,
      tray: FakeTray(events: events),
    );

    expect(shell.autostart, isA<XdgAutostart>());
  });

  test(
    'на Linux пункты меню «Выход» и «Завершить» работают как на Windows',
    () {
      engine.startWorkDay(clock.now());
      clock.advance(const Duration(minutes: 5));
      var exits = 0;
      final shell = buildShell(trayHostProbe: () async => true);
      shell.onExitRequested = () => exits++;

      shell.onTrayMenuItemClick(MenuItem(key: DesktopShell.exitItemKey));
      expect(exits, 1);

      shell.onTrayMenuItemClick(MenuItem(key: DesktopShell.finishItemKey));
      expect(engine.snapshot(clock.now()).phase, WorkDayPhase.finished);
    },
  );

  test('Linux без хоста трея выключает strictMode и minimizeToTray и сохраняет '
      'сессию', () async {
    final store = FakeDocumentStore(
      PersistedDocument(
        settings: const RhythmSettings(
          strictMode: true,
          minimizeToTray: true,
          launchAtStartup: true,
        ),
        journal: const <WorkDayEvent>[],
      ).toJsonString(),
    );
    final session = await WorkDaySession.restore(store);
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events);
    final shell = DesktopShell(
      engine: session.engine,
      clock: clock,
      platform: TargetPlatform.linux,
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async => false,
      saveSession: session.save,
    );

    await shell.start();

    final saved = session.engine.snapshot(clock.now()).settings;
    expect(shell.strictModeAvailable, isFalse);
    expect(saved.strictMode, isFalse);
    expect(saved.strictModeActive, isFalse);
    expect(saved.minimizeToTray, isFalse);
    expect(saved.launchAtStartup, isTrue);
    expect(
      store.writes,
      1,
      reason: 'выключенные настройки сохраняются в сессию',
    );
    final persisted = PersistedDocument.fromJsonString(store.document!);
    expect(persisted.settings.strictMode, isFalse);
    expect(persisted.settings.minimizeToTray, isFalse);
    expect(persisted.settings.launchAtStartup, isTrue);
    expect(autostart.calls, [
      true,
    ], reason: 'остальные настройки не теряются при выключении недоступных');
    expect(tray.icons, isEmpty);
    expect(windowCalls, isEmpty);
  });

  test('Linux без хоста трея выключает minimizeToTray при старте и сохраняет '
      'сессию', () async {
    final store = FakeDocumentStore(
      PersistedDocument(
        settings: const RhythmSettings(
          minimizeToTray: true,
          launchAtStartup: true,
        ),
        journal: const <WorkDayEvent>[],
      ).toJsonString(),
    );
    final session = await WorkDaySession.restore(store);
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events);
    final shell = DesktopShell(
      engine: session.engine,
      clock: clock,
      platform: TargetPlatform.linux,
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async => false,
      saveSession: session.save,
    );

    await shell.start();

    final saved = session.engine.snapshot(clock.now()).settings;
    expect(saved.minimizeToTray, isFalse);
    expect(saved.launchAtStartup, isTrue);
    expect(store.writes, 1);
    final persisted = PersistedDocument.fromJsonString(store.document!);
    expect(persisted.settings.minimizeToTray, isFalse);
    expect(persisted.settings.launchAtStartup, isTrue);
    expect(tray.icons, isEmpty);
    expect(windowCalls, isEmpty);
    expect(autostart.calls, [true]);
  });

  test('Linux с хостом трея сохраняет strictMode и minimizeToTray и не '
      'выключает настройки', () async {
    engine = engineWith(
      strictMode: true,
      minimizeToTray: true,
      launchAtStartup: true,
    );
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events);
    var saves = 0;
    final shell = DesktopShell(
      engine: engine,
      clock: clock,
      platform: TargetPlatform.linux,
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async => true,
      saveSession: () async => saves++,
    );

    await shell.start();

    final saved = engine.snapshot(clock.now()).settings;
    expect(shell.strictModeAvailable, isTrue);
    expect(saved.strictMode, isTrue);
    expect(saved.minimizeToTray, isTrue);
    expect(saves, 0);
    expect(shell.closeToTray, isTrue);
    expect(tray.icons, ['assets/tray_icon.png']);
    expect(autostart.calls, [true]);
  });

  test('Linux с хостом трея включает перехват закрытия по strictModeActive '
      'даже без minimizeToTray', () async {
    engine = engineWith(strictMode: true, minimizeToTray: false);
    final tray = FakeTray(events: events);
    final shell = buildShell(tray: tray, trayHostProbe: () async => true);

    await shell.start();

    final saved = engine.snapshot(clock.now()).settings;
    expect(saved.strictMode, isTrue);
    expect(saved.strictModeActive, isTrue);
    expect(saved.minimizeToTray, isFalse);
    expect(shell.closeToTray, isTrue);
    expect(
      windowCalls.where((call) => call.method == 'setCloseToTray'),
      hasLength(1),
    );
    expect(windowCalls.single.arguments, isTrue);
  });

  test('ошибка инициализации трея выключает сохранённые strictMode и '
      'minimizeToTray и сохраняет сессию', () async {
    engine = engineWith(
      strictMode: true,
      minimizeToTray: true,
      launchAtStartup: true,
    );
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events)
      ..iconFailure = StateError('icon not found');
    var saves = 0;
    final shell = DesktopShell(
      engine: engine,
      clock: clock,
      platform: TargetPlatform.linux,
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async => true,
      saveSession: () async => saves++,
    );

    await shell.start();

    final saved = engine.snapshot(clock.now()).settings;
    expect(shell.trayAvailable, isFalse);
    expect(shell.strictModeAvailable, isFalse);
    expect(saved.strictMode, isFalse);
    expect(saved.minimizeToTray, isFalse);
    expect(saves, 1);
    expect(autostart.calls, [true]);
  });

  test('Windows start не трогает strictMode и minimizeToTray и не сохраняет '
      'сессию', () async {
    engine = engineWith(
      strictMode: true,
      minimizeToTray: true,
      launchAtStartup: true,
    );
    var saves = 0;
    final shell = DesktopShell(
      engine: engine,
      clock: clock,
      platform: TargetPlatform.windows,
      autostart: FakeAutostart(events: events),
      tray: FakeTray(events: events),
      trayHostProbe: () async => false,
      saveSession: () async => saves++,
    );

    await shell.start();

    final saved = engine.snapshot(clock.now()).settings;
    expect(saved.strictMode, isTrue);
    expect(saved.minimizeToTray, isTrue);
    expect(saves, 0);
    expect(shell.closeToTray, isTrue);
  });

  test('Linux setHold отправляет setStrictHold true и false', () async {
    final shell = buildShell(trayHostProbe: () async => true);
    await shell.start();
    windowCalls.clear();

    await shell.setHold(true);
    await shell.setHold(false);

    expect(windowCalls.map((call) => call.method), [
      'setStrictHold',
      'setStrictHold',
    ]);
    expect(windowCalls.map((call) => call.arguments), [true, false]);
  });

  test('Linux setHold логирует ошибку канала и не срывает отдых', () async {
    final logs = captureDebugPrint();
    final shell = buildShell(trayHostProbe: () async => true);
    await shell.start();
    channelFailure = PlatformException(code: 'unavailable');

    await expectLater(shell.setHold(true), completes);
    await expectLater(shell.setHold(false), completes);

    expect(logs, hasLength(2));
    expect(logs.every((message) => message.contains('window channel')), isTrue);
  });

  test('Linux без хоста трея: трей не поднимается, закрытие не '
      'перехватывается, автозапуск синхронизируется', () async {
    engine = engineWith(minimizeToTray: true, launchAtStartup: true);
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events);
    final shell = buildShell(
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async {
        events.add('probe');
        return false;
      },
    );

    await shell.start();

    expect(shell.trayAvailable, isFalse);
    expect(shell.closeToTray, isFalse);
    expect(tray.icons, isEmpty);
    expect(tray.menus, isEmpty);
    expect(tray.listenersAdded, 0);
    expect(
      windowCalls.where(
        (call) => call.method == 'setCloseToTray' && call.arguments == true,
      ),
      isEmpty,
      reason: 'без трея раннер не должен прятать окно',
    );
    expect(windowCalls, isEmpty);
    expect(autostart.calls, [true]);
    expect(events.first, 'probe', reason: 'сначала проверяется хост трея');
    expect(events, contains('autostart:true'));
    expect(events.where((event) => event.startsWith('tray:')), isEmpty);
  });

  test(
    'Linux без хоста трея всё равно выключает автозапуск по настройке',
    () async {
      engine = engineWith(launchAtStartup: false);
      final autostart = FakeAutostart(events: events);
      final shell = buildShell(
        autostart: autostart,
        trayHostProbe: () async => false,
      );

      await shell.start();

      expect(autostart.calls, [false]);
      expect(autostart.enabled, isFalse);
    },
  );

  test('ошибка проверки хоста трея считается недоступностью', () async {
    engine = engineWith(minimizeToTray: true, launchAtStartup: true);
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events);
    final shell = buildShell(
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async => throw TimeoutException('dbus timeout'),
    );

    await shell.start();

    expect(shell.trayAvailable, isFalse);
    expect(shell.closeToTray, isFalse);
    expect(tray.icons, isEmpty);
    expect(windowCalls, isEmpty);
    expect(autostart.calls, [true]);
  });

  test(
    'Linux с хостом трея поднимает трей с PNG и включает перехват по настройке',
    () async {
      engine = engineWith(minimizeToTray: true, launchAtStartup: false);
      final autostart = FakeAutostart(events: events);
      final tray = FakeTray(events: events);
      final shell = buildShell(
        autostart: autostart,
        tray: tray,
        trayHostProbe: () async {
          events.add('probe');
          return true;
        },
      );

      await shell.start();

      expect(shell.trayAvailable, isTrue);
      expect(shell.closeToTray, isTrue);
      expect(tray.icons, ['assets/tray_icon.png']);
      expect(tray.toolTips, ['WorkRestTimeBalancer']);
      expect(tray.menus, hasLength(1));
      expect(tray.menus.single.items!.map((item) => item.key), [
        DesktopShell.openItemKey,
        DesktopShell.finishItemKey,
        DesktopShell.exitItemKey,
      ]);
      expect(tray.listenersAdded, 1);
      expect(
        windowCalls.where(
          (call) => call.method == 'setCloseToTray' && call.arguments == true,
        ),
        hasLength(1),
      );
      expect(events.first, 'probe');
      expect(
        events.indexOf('tray:listener'),
        lessThan(events.indexOf('channel:setCloseToTray:true')),
        reason: 'перехват включается только после успешного подъёма трея',
      );
      expect(events, contains('tray:icon:assets/tray_icon.png'));
      expect(events, contains('tray:menu'));
      expect(autostart.calls, [false]);
    },
  );

  test('Linux с хостом трея при выключенном сворачивании не перехватывает '
      'закрытие', () async {
    engine = engineWith(minimizeToTray: false);
    final tray = FakeTray(events: events);
    final shell = buildShell(tray: tray, trayHostProbe: () async => true);

    await shell.start();

    expect(shell.trayAvailable, isTrue);
    expect(shell.closeToTray, isFalse);
    expect(tray.icons, ['assets/tray_icon.png']);
    expect(
      windowCalls.where(
        (call) => call.method == 'setCloseToTray' && call.arguments == true,
      ),
      isEmpty,
    );
    expect(
      windowCalls.where(
        (call) => call.method == 'setCloseToTray' && call.arguments == false,
      ),
      hasLength(1),
    );
  });

  test('ошибка инициализации трея не роняет приложение и оставляет перехват '
      'выключенным', () async {
    engine = engineWith(minimizeToTray: true, launchAtStartup: true);
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events)
      ..iconFailure = StateError('icon not found');
    final shell = buildShell(
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async => true,
    );

    await expectLater(shell.start(), completes);

    expect(shell.trayAvailable, isFalse);
    expect(shell.closeToTray, isFalse);
    expect(tray.listenersAdded, 0);
    expect(windowCalls, isEmpty);
    expect(autostart.calls, [true]);
  });

  test('ошибка меню при инициализации трея тоже оставляет перехват '
      'выключенным', () async {
    engine = engineWith(minimizeToTray: true);
    final tray = FakeTray(events: events)
      ..menuFailure = StateError('menu failed');
    final shell = buildShell(tray: tray, trayHostProbe: () async => true);

    await expectLater(shell.start(), completes);

    expect(shell.trayAvailable, isFalse);
    expect(shell.closeToTray, isFalse);
    expect(tray.listenersAdded, 0);
    expect(windowCalls, isEmpty);
  });

  test(
    'Linux setCloseToTray(true) при недоступном трее возвращает false',
    () async {
      engine = engineWith(minimizeToTray: true);
      final shell = buildShell(trayHostProbe: () async => false);
      await shell.start();
      windowCalls.clear();
      events.clear();

      expect(await shell.setCloseToTray(true), isFalse);
      expect(shell.closeToTray, isFalse);
      expect(
        windowCalls.where(
          (call) => call.method == 'setCloseToTray' && call.arguments == true,
        ),
        isEmpty,
      );
    },
  );

  test(
    'Linux setCloseToTray(true) при доступном трее включает перехват',
    () async {
      engine = engineWith();
      final shell = buildShell(trayHostProbe: () async => true);
      await shell.start();
      windowCalls.clear();

      expect(await shell.setCloseToTray(true), isTrue);
      expect(shell.closeToTray, isTrue);
      expect(windowCalls.single.method, 'setCloseToTray');
      expect(windowCalls.single.arguments, true);

      expect(await shell.setCloseToTray(false), isTrue);
      expect(shell.closeToTray, isFalse);
      expect(windowCalls.last.arguments, false);
    },
  );

  test(
    'Linux setLaunchAtStartup работает независимо от доступности трея',
    () async {
      final autostart = FakeAutostart(events: events);
      final shell = buildShell(
        autostart: autostart,
        trayHostProbe: () async => false,
      );
      await shell.start();
      expect(shell.trayAvailable, isFalse);

      expect(await shell.setLaunchAtStartup(true), isTrue);
      expect(autostart.calls, [false, true]);
      expect(autostart.enabled, isTrue);
    },
  );

  test('Linux refresh при недоступном трее — no-op', () async {
    final tray = FakeTray(events: events);
    final shell = buildShell(tray: tray, trayHostProbe: () async => false);
    await shell.start();

    await shell.refresh();

    expect(tray.menus, isEmpty);
  });

  test('Linux refresh при доступном трее пересобирает меню', () async {
    final tray = FakeTray(events: events);
    final shell = buildShell(tray: tray, trayHostProbe: () async => true);
    await shell.start();
    expect(tray.menus, hasLength(1));

    await shell.refresh();

    expect(tray.menus, hasLength(2));
  });

  test('Linux dispose снимает подписку и уничтожает поднятый трей', () async {
    final tray = FakeTray(events: events);
    final shell = buildShell(tray: tray, trayHostProbe: () async => true);
    await shell.start();

    await shell.dispose();

    expect(tray.listenersRemoved, 1);
    expect(tray.destroyCalls, 1);
  });

  test('Linux dispose без трея не трогает трей', () async {
    final tray = FakeTray(events: events);
    final shell = buildShell(tray: tray, trayHostProbe: () async => false);
    await shell.start();

    await shell.dispose();

    expect(tray.listenersRemoved, 0);
    expect(tray.destroyCalls, 0);
  });

  test('на Windows start по-прежнему шлёт setCloseToTray, берёт ICO и не '
      'проверяет хост трея', () async {
    engine = engineWith(minimizeToTray: true, launchAtStartup: true);
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events);
    var probes = 0;
    final shell = buildShell(
      platform: TargetPlatform.windows,
      autostart: autostart,
      tray: tray,
      trayHostProbe: () async {
        probes++;
        return false;
      },
    );

    await shell.start();

    expect(probes, 0);
    expect(shell.closeToTray, isTrue);
    expect(shell.trayAvailable, isTrue);
    expect(tray.icons, ['assets/tray_icon.ico']);
    expect(autostart.calls, [true]);
    expect(
      windowCalls.where(
        (call) => call.method == 'setCloseToTray' && call.arguments == true,
      ),
      hasLength(1),
    );
  });

  test('на Windows ошибка инициализации трея делает трей недоступным и '
      'выключает перехват закрытия', () async {
    engine = engineWith(
      strictMode: true,
      minimizeToTray: true,
      launchAtStartup: true,
    );
    var saves = 0;
    final autostart = FakeAutostart(events: events);
    final tray = FakeTray(events: events)
      ..iconFailure = StateError('icon not found');
    final shell = buildShell(
      platform: TargetPlatform.windows,
      autostart: autostart,
      tray: tray,
      saveSession: () async => saves++,
    );

    await expectLater(shell.start(), completes);

    expect(shell.trayAvailable, isFalse);
    expect(
      shell.strictModeAvailable,
      isTrue,
      reason: 'на Windows отказ трея не выключает строгий режим',
    );
    expect(shell.closeToTray, isFalse);
    expect(tray.destroyCalls, 1);
    expect(engine.snapshot(clock.now()).settings.strictMode, isTrue);
    expect(engine.snapshot(clock.now()).settings.minimizeToTray, isTrue);
    expect(saves, 0, reason: 'Windows-путь не выключает настройки');
    expect(
      windowCalls
          .where((call) => call.method == 'setCloseToTray')
          .map((call) => call.arguments),
      [true, false],
      reason: 'без трея окно не должно прятаться в никуда',
    );
    expect(await shell.setCloseToTray(true), isFalse);
    expect(shell.closeToTray, isFalse);
    expect(autostart.calls, [true]);
  });

  test('на Windows сбой канала setCloseToTray сохраняет прежнее поведение '
      'без отката флага', () async {
    final shell = buildShell(platform: TargetPlatform.windows);
    await shell.start();
    channelFailure = PlatformException(code: 'unavailable');

    expect(await shell.setCloseToTray(true), isFalse);
    expect(shell.closeToTray, isTrue);
  });

  test('Linux setCloseToTray при сбое канала откатывает флаг', () async {
    final shell = buildShell(trayHostProbe: () async => true);
    await shell.start();
    channelFailure = PlatformException(code: 'unavailable');

    expect(await shell.setCloseToTray(true), isFalse);
    expect(shell.closeToTray, isFalse);
  });

  test(
    'пункт трея «Открыть приложение» на Linux показывает скрытое окно',
    () async {
      debugDefaultTargetPlatformOverride = TargetPlatform.linux;
      final shell = buildShell(trayHostProbe: () async => true);
      var opened = 0;
      shell.onOpenRequested = () => opened++;

      shell.onTrayMenuItemClick(MenuItem(key: DesktopShell.openItemKey));
      await pumpEventQueue();

      expect(opened, 1);
      expect(
        windowCalls.map((call) => call.method),
        containsAll(<String>['showWindow', 'markUserOpened']),
      );
    },
  );

  test(
    'markUserOpened на Linux отправляет метод и переживает ошибку канала',
    () async {
      final shell = buildShell();

      await shell.markUserOpened();
      expect(
        windowCalls.where((call) => call.method == 'markUserOpened'),
        hasLength(1),
      );

      channelFailure = PlatformException(code: 'unavailable');
      await expectLater(shell.markUserOpened(), completes);

      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(windowChannel, null);
      await expectLater(shell.markUserOpened(), completes);
    },
  );
}
