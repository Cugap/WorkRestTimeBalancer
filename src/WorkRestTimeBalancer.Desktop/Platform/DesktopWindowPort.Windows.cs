using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Win32-часть управления окном: P/Invoke user32, wndproc-хук для удержания
/// строгого режима и перехвата закрытия/сворачивания. На не-Windows-сборке
/// остаются только пустые заглушки методов.
/// </summary>
public sealed partial class DesktopWindowPort
{
#if WINDOWS
    private IntPtr _winHwnd;
    private WINDOWPLACEMENT _winSavedPlacement;
    private bool _winSavedPlacementValid;
    private IntPtr _winSavedStyle;
    private IntPtr _winSavedExStyle;
    private bool _winSavedVisible;
    private WndProcDelegate? _wndProcDelegate;
    private IntPtr _oldWndProc;
    private IntPtr _hookedHwnd;
    private bool _wndProcHooked;

    private IntPtr GetHwnd(Window window) =>
        window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    private void EnsureWindowsHook()
    {
        if (_backend != WindowBackend.Windows || _wndProcHooked)
        {
            return;
        }

        var window = _window;
        if (window is null)
        {
            return;
        }

        var hwnd = GetHwnd(window);
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        _wndProcDelegate = WndProcHook;
        _oldWndProc = SetWindowLongPtr(
            hwnd,
            GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_wndProcDelegate));
        if (_oldWndProc != IntPtr.Zero)
        {
            _hookedHwnd = hwnd;
            _wndProcHooked = true;
        }
    }

    private void DetachWindowsHook()
    {
        if (_wndProcHooked && _hookedHwnd != IntPtr.Zero)
        {
            SetWindowLongPtr(_hookedHwnd, GWLP_WNDPROC, _oldWndProc);
        }

        _wndProcHooked = false;
        _hookedHwnd = IntPtr.Zero;
        _oldWndProc = IntPtr.Zero;
        _wndProcDelegate = null;
    }

    private IntPtr WndProcHook(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (_hold && _holdStateSaved && !_forceExit)
        {
            switch (message)
            {
                case WM_CLOSE:
                    return IntPtr.Zero;
                case WM_SYSCOMMAND:
                    if ((wParam.ToInt64() & 0xFFF0) == SC_MINIMIZE)
                    {
                        return IntPtr.Zero;
                    }

                    break;
                case WM_SIZE:
                    if (wParam.ToInt64() == SIZE_MINIMIZED)
                    {
                        ShowWindow(hwnd, SW_RESTORE);
                        RaiseHoldNativeWindows(hwnd);
                        return IntPtr.Zero;
                    }

                    break;
                case WM_ACTIVATEAPP:
                    if (wParam == IntPtr.Zero)
                    {
                        RaiseHoldNativeWindows(hwnd);
                        return IntPtr.Zero;
                    }

                    break;
            }
        }

        if (message == WM_ENDSESSION && wParam != IntPtr.Zero)
        {
            WindowsRestNotificationPlatform.ClearAppNotifications(_log);
        }

        return CallWindowProc(_oldWndProc, hwnd, message, wParam, lParam);
    }

    private static void RaiseHoldNativeWindows(IntPtr hwnd)
    {
        SetWindowPos(
            hwnd,
            HWND_TOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        SetForegroundWindow(hwnd);
    }

    private delegate IntPtr WndProcDelegate(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT
    {
        public int length;
        public int flags;
        public int showCmd;
        public POINT ptMinPosition;
        public POINT ptMaxPosition;
        public RECT rcNormalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int GWLP_WNDPROC = -4;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_SIZE = 0x0005;
    private const uint WM_SYSCOMMAND = 0x0112;
    private const uint WM_ACTIVATEAPP = 0x001C;
    private const uint WM_ENDSESSION = 0x0016;
    private const long SC_MINIMIZE = 0xF020;
    private const long SIZE_MINIMIZED = 1;
    private const int SW_HIDE = 0;
    private const int SW_SHOWNORMAL = 1;
    private const int SW_SHOWMAXIMIZED = 3;
    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const uint SWP_NOSIZE = 0x1;
    private const uint SWP_NOMOVE = 0x2;
    private const uint SWP_NOACTIVATE = 0x10;
    private const uint SWP_FRAMECHANGED = 0x20;
    private const uint SWP_SHOWWINDOW = 0x40;
    private const uint FLASHW_ALL = 3;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern IntPtr CallWindowProc(
        IntPtr lpPrevWndFunc,
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
#else
    private IntPtr GetHwnd(Window window) => IntPtr.Zero;

    private void EnsureWindowsHook()
    {
    }

    private void DetachWindowsHook()
    {
    }
#endif
}
