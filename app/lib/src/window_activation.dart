import 'dart:async';
import 'dart:ffi';

import 'package:ffi/ffi.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';

/// Класс главного окна Windows-раннера (`app/windows/runner/win32_window.cpp`).
/// Такой же класс у любого Flutter-приложения, поэтому окно ищется вместе с
/// идентификатором своего процесса.
const String _windowClass = 'FLUTTER_RUNNER_WIN32_WINDOW';

/// `SW_RESTORE`: развернуть свёрнутое окно.
const int _swRestore = 9;

/// `SW_SHOW`: показать окно в текущем размещении. В отличие от `SW_RESTORE`
/// не сбрасывает развёрнутое окно в обычный размер.
const int _swShow = 5;

/// `HWND_TOP`: поставить окно выше остальных обычных, но не topmost окон.
const int _hwndTop = 0;

/// `SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW`: поднять окно, не меняя рамку.
const int _raiseWithoutResize = 0x0001 | 0x0002 | 0x0040;

/// `FLASHW_ALL`: мигать заголовком и кнопкой на панели задач.
const int _flashAll = 0x00000003;

/// Сколько раз мигнуть, если Windows отказала в активации окна.
const int _flashCount = 5;

typedef _EnumWindowsNative = Int32 Function(
  Pointer<NativeFunction<Int32 Function(IntPtr, IntPtr)>> callback,
  IntPtr extra,
);
typedef _EnumWindowsDart = int Function(
  Pointer<NativeFunction<Int32 Function(IntPtr, IntPtr)>> callback,
  int extra,
);
typedef _GetWindowThreadProcessIdNative = Uint32 Function(
  IntPtr window,
  Pointer<Uint32> processId,
);
typedef _GetWindowThreadProcessIdDart = int Function(
  int window,
  Pointer<Uint32> processId,
);
typedef _GetClassNameNative = Int32 Function(
  IntPtr window,
  Pointer<Utf16> name,
  Int32 size,
);
typedef _GetClassNameDart = int Function(
  int window,
  Pointer<Utf16> name,
  int size,
);
typedef _GetCurrentProcessIdNative = Uint32 Function();
typedef _GetCurrentProcessIdDart = int Function();
typedef _ShowWindowNative = Int32 Function(IntPtr window, Int32 command);
typedef _ShowWindowDart = int Function(int window, int command);
typedef _IsIconicNative = Int32 Function(IntPtr window);
typedef _IsIconicDart = int Function(int window);
typedef _SetForegroundWindowNative = Int32 Function(IntPtr window);
typedef _SetForegroundWindowDart = int Function(int window);
typedef _SetWindowPosNative = Int32 Function(
  IntPtr window,
  IntPtr insertAfter,
  Int32 x,
  Int32 y,
  Int32 width,
  Int32 height,
  Uint32 flags,
);
typedef _SetWindowPosDart = int Function(
  int window,
  int insertAfter,
  int x,
  int y,
  int width,
  int height,
  int flags,
);
typedef _FlashWindowExNative = Int32 Function(Pointer<_FlashWindowInfo> info);
typedef _FlashWindowExDart = int Function(Pointer<_FlashWindowInfo> info);

/// `FLASHWINFO` из `winuser.h`: параметры `FlashWindowEx`.
final class _FlashWindowInfo extends Struct {
  @Uint32()
  external int size;

  external Pointer<Void> window;

  @Uint32()
  external int flags;

  @Uint32()
  external int count;

  @Uint32()
  external int timeout;
}

/// Канал Linux-раннера: он показывает скрытое окно через `gtk_window_present`.
const MethodChannel _windowChannel = MethodChannel('work_rest/desktop');

/// Показать окно приложения и поднять его на передний план.
///
/// На Windows нажатие на toast приходит в уже запущенный процесс
/// (COM-активатор плагина), но Windows не восстанавливает свёрнутое окно сама,
/// и экран отдыха открылся бы невидимым. Скрытое в трее окно теряет и место в
/// z-порядке, поэтому после показа оно ставится поверх остальных обычных, но
/// не topmost окон: даже если Windows откажет `SetForegroundWindow`,
/// предложение видно поверх активного приложения, а отказ дополнительно
/// отмечается миганием на панели задач.
///
/// На Linux окно показывает раннер по каналу: `gtk_window_present` — лучшее
/// усилие, на Wayland композитор может не дать фокус.
///
/// Ошибки платформы не должны срывать ритм, поэтому любые сбои только
/// логируются.
void activateAppWindow() {
  switch (defaultTargetPlatform) {
    case TargetPlatform.linux:
      unawaited(_showLinuxWindow());
    case TargetPlatform.windows:
      _activateWindowsWindow();
    default:
      return;
  }
}

Future<void> _showLinuxWindow() async {
  try {
    await _windowChannel.invokeMethod<void>('showWindow');
  } on MissingPluginException catch (error) {
    debugPrint('rest reminders: Linux window channel unavailable: $error');
  } on PlatformException catch (error) {
    debugPrint('rest reminders: Linux window channel failed: $error');
  } on Object catch (error) {
    debugPrint('rest reminders: cannot raise window: $error');
  }
}

void _activateWindowsWindow() {
  try {
    final user32 = DynamicLibrary.open('user32.dll');
    final kernel32 = DynamicLibrary.open('kernel32.dll');
    final window = _findOwnWindow(user32, kernel32);
    if (window == 0) {
      return;
    }
    // Свёрнутое окно восстанавливаем, остальные показываем в текущем
    // размещении. `SW_RESTORE` для развёрнутого окна вернул бы его в обычный
    // размер — а строгое удержание должно сохранить то размещение, которое
    // было до программного подъёма предложения.
    final iconified = user32
        .lookupFunction<_IsIconicNative, _IsIconicDart>('IsIconic')
        .call(window);
    user32
        .lookupFunction<_ShowWindowNative, _ShowWindowDart>('ShowWindow')
        .call(window, iconified != 0 ? _swRestore : _swShow);
    final raised = user32
        .lookupFunction<_SetWindowPosNative, _SetWindowPosDart>('SetWindowPos')
        .call(window, _hwndTop, 0, 0, 0, 0, _raiseWithoutResize);
    if (raised == 0) {
      debugPrint('rest reminders: Windows refused to raise the window');
    }
    final foreground = user32
        .lookupFunction<_SetForegroundWindowNative, _SetForegroundWindowDart>(
          'SetForegroundWindow',
        )
        .call(window);
    if (foreground == 0) {
      debugPrint('rest reminders: Windows refused foreground activation');
      _flashWindow(user32, window);
    }
  } catch (error) {
    debugPrint('rest reminders: cannot raise window: $error');
  }
}

/// Отметить окно миганием, когда Windows не пустила его на передний план:
/// кнопка на панели задач привлечёт внимание вместо забранного фокуса.
void _flashWindow(DynamicLibrary user32, int window) {
  final flashWindowEx = user32
      .lookupFunction<_FlashWindowExNative, _FlashWindowExDart>(
        'FlashWindowEx',
      );
  final info = calloc<_FlashWindowInfo>();
  try {
    info.ref
      ..size = sizeOf<_FlashWindowInfo>()
      ..window = Pointer<Void>.fromAddress(window)
      ..flags = _flashAll
      ..count = _flashCount
      ..timeout = 0;
    flashWindowEx(info);
  } finally {
    calloc.free(info);
  }
}

/// Окно раннера этого процесса: 0, если окна ещё нет.
int _findOwnWindow(DynamicLibrary user32, DynamicLibrary kernel32) {
  final ownProcess = kernel32
      .lookupFunction<_GetCurrentProcessIdNative, _GetCurrentProcessIdDart>(
        'GetCurrentProcessId',
      )
      .call();
  final enumWindows = user32
      .lookupFunction<_EnumWindowsNative, _EnumWindowsDart>('EnumWindows');
  final processOf = user32
      .lookupFunction<
        _GetWindowThreadProcessIdNative,
        _GetWindowThreadProcessIdDart
      >('GetWindowThreadProcessId');
  final classNameOf = user32
      .lookupFunction<_GetClassNameNative, _GetClassNameDart>('GetClassNameW');

  final process = calloc<Uint32>();
  final className = calloc<Uint16>(_windowClass.length + 1).cast<Utf16>();
  var found = 0;
  final callback = NativeCallable<Int32 Function(IntPtr, IntPtr)>.isolateLocal((
    int window,
    int extra,
  ) {
    processOf(window, process);
    if (process.value != ownProcess) {
      return 1;
    }
    classNameOf(window, className, _windowClass.length + 1);
    if (className.toDartString() != _windowClass) {
      return 1;
    }
    found = window;
    return 0;
  }, exceptionalReturn: 0);
  try {
    enumWindows(callback.nativeFunction, 0);
  } finally {
    callback.close();
    calloc
      ..free(process)
      ..free(className);
  }
  return found;
}
