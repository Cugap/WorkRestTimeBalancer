import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:work_rest_time_balancer/src/window_activation.dart';

import 'debug_print_capture.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  const windowChannel = MethodChannel('work_rest/desktop');
  late List<MethodCall> calls;
  late List<String> logs;
  void Function(MethodCall call)? onCall;

  setUp(() {
    debugDefaultTargetPlatformOverride = TargetPlatform.linux;
    calls = <MethodCall>[];
    logs = captureDebugPrint();
    onCall = null;
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(windowChannel, (call) async {
          calls.add(call);
          onCall?.call(call);
          return null;
        });
  });

  tearDown(() {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(windowChannel, null);
    debugDefaultTargetPlatformOverride = null;
  });

  test('на Linux activateAppWindow вызывает showWindow канала', () async {
    activateAppWindow();
    await pumpEventQueue();

    expect(calls, hasLength(1));
    expect(calls.single.method, 'showWindow');
    expect(calls.single.arguments, isNull);
  });

  test('ошибка канала showWindow только логируется и не бросается', () async {
    onCall = (_) => throw PlatformException(
      code: 'unavailable',
      message: 'cannot show window',
    );

    activateAppWindow();
    await pumpEventQueue();

    expect(calls, hasLength(1));
    expect(logs, isNotEmpty, reason: 'ошибка должна попасть в журнал');
  });

  test('отсутствие канала showWindow не роняет приложение', () async {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(windowChannel, null);

    activateAppWindow();
    await pumpEventQueue();

    expect(logs, isNotEmpty);
  });

  test('на Android activateAppWindow ничего не вызывает', () async {
    debugDefaultTargetPlatformOverride = TargetPlatform.android;

    activateAppWindow();
    await pumpEventQueue();

    expect(calls, isEmpty);
  });
}
