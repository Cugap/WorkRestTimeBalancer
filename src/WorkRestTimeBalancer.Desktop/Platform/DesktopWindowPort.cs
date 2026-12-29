using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using WorkRestTimeBalancer.App.Desktop;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Управление окном desktop-версии: сворачивание/закрытие в трей, показ из
/// трея и уведомления, удержание окна во время строгого отдыха и событие
/// жизненного цикла приложения. Поведение повторяет Flutter-раннеры:
/// Windows — нативное окно без рамки на все мониторы поверх всех; Linux X11 —
/// без рамки, поверх всех, липкое, с urgency hint при отказе фокуса; Wayland —
/// полноэкранный режим как лучшее усилие.
/// </summary>
public sealed class DesktopWindowPort : IDesktopWindowPort, IDisposable
{
    private enum WindowBackend
    {
        Generic,
        Windows,
        X11,
        Wayland,
    }

    private const string LogPrefix = "desktop window: ";

    private readonly PlatformKind _platform;
    private readonly Action<string>? _log;

    private Window? _window;
    private WindowBackend _backend = WindowBackend.Generic;
    private bool _attached;
    private bool _closeToTray;
    private bool _hold;
    private bool _holdStateSaved;
    private bool _trayHidden;
    private bool _userOpenedDuringHold;
    private bool _forceExit;
    private bool _normalCloseInvoked;
    private bool _inTransition;
    private bool _raising;
    private bool _raiseScheduled;
    private bool _raiseFromDeactivation;
    private bool _isActive;
    private bool _awaitingActivation;
    private bool _hiddenNotified;
    private bool _pausedNotified;
    private bool _wasDeactivated;
    private bool _disposed;

    private WindowState _savedState = WindowState.Normal;
    private WindowDecorations _savedDecorations = WindowDecorations.Full;
    private bool _savedTopmost;
    private bool _savedCanResize = true;
    private PixelPoint _savedPosition;
    private double _savedWidth;
    private double _savedHeight;
    private bool _savedVisible = true;
    private bool _savedX11Above;
    private bool _savedX11Sticky;
    private WindowState _lastNonMinimizedState = WindowState.Normal;
    private DispatcherTimer? _activationTimer;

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
#endif

    public DesktopWindowPort(PlatformKind? platform = null, Action<string>? log = null)
    {
        _platform = platform ?? PlatformContext.Kind;
        _log = log;
    }

    /// <summary>Обычное закрытие окна (не в трей и не удержание): сохранить/убрать хвосты.</summary>
    public Action? OnNormalClose { get; set; }

    public Action? OnAppHidden { get; set; }

    public Action? OnAppPaused { get; set; }

    public Action? OnAppResumed { get; set; }

    public bool UserOpened => !_trayHidden;

    public bool HoldActive => _hold && _holdStateSaved;

    public void Attach(Window window)
    {
        if (_attached)
        {
            return;
        }

        _window = window;
        _attached = true;
        _backend = DetectBackend(window);
        _lastNonMinimizedState = window.WindowState == WindowState.Minimized
            ? WindowState.Normal
            : window.WindowState;
        window.Closing += OnClosing;
        window.Closed += OnClosed;
        window.Activated += OnActivated;
        window.Deactivated += OnDeactivated;
        window.PropertyChanged += OnWindowPropertyChanged;

        if (_backend == WindowBackend.Windows)
        {
            EnsureWindowsHook();
        }

        if (_hold && !_holdStateSaved)
        {
            EnterHold();
        }
    }

    /// <summary>Явный выход из приложения: окно закрывается, даже если удержание включено.</summary>
    public void PrepareForExit()
    {
        _forceExit = true;
        _hold = false;
        CancelActivationCheck();
        CancelScheduledRaise();
    }

    public Task<bool> SetCloseToTrayAsync(bool enabled) =>
        OnUiThreadAsync(() =>
        {
            _closeToTray = enabled;
            return true;
        });

    public Task<bool> ShowWindowAsync() =>
        OnUiThreadAsync(() =>
        {
            var window = _window;
            if (window is null)
            {
                return false;
            }

            if (_hold && _holdStateSaved)
            {
                RaiseHold(fromDeactivation: false);
                return true;
            }

            ShowAndActivate(window);
            return true;
        });

    public Task<bool> MarkUserOpenedAsync() =>
        OnUiThreadAsync(() =>
        {
            _trayHidden = false;
            if (_hold && _holdStateSaved)
            {
                _userOpenedDuringHold = true;
            }

            return true;
        });

    public Task<bool> SetStrictHoldAsync(bool hold) =>
        OnUiThreadAsync(() =>
        {
            if (_hold == hold)
            {
                return true;
            }

            _hold = hold;
            if (hold)
            {
                if (_attached && !_holdStateSaved)
                {
                    EnterHold();
                }
            }
            else if (_holdStateSaved)
            {
                ExitHold();
            }

            return true;
        });

    private static WindowBackend DetectBackend(Window window)
    {
        var descriptor = window.TryGetPlatformHandle()?.HandleDescriptor ?? string.Empty;
        if (descriptor.Contains("headless", StringComparison.OrdinalIgnoreCase))
        {
            return WindowBackend.Generic;
        }

        if (OperatingSystem.IsWindows())
        {
            return WindowBackend.Windows;
        }

        if (descriptor.Contains("wayland", StringComparison.OrdinalIgnoreCase) ||
            descriptor.Contains("wl_surface", StringComparison.OrdinalIgnoreCase))
        {
            return WindowBackend.Wayland;
        }

        if (descriptor.Contains("xid", StringComparison.OrdinalIgnoreCase) ||
            descriptor.Contains("x11", StringComparison.OrdinalIgnoreCase))
        {
            return WindowBackend.X11;
        }

        if (OperatingSystem.IsLinux())
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            {
                return WindowBackend.Wayland;
            }

            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            {
                return WindowBackend.X11;
            }
        }

        return WindowBackend.Generic;
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_forceExit)
        {
            return;
        }

        if (_hold)
        {
            e.Cancel = true;
            return;
        }

        if (_closeToTray)
        {
            e.Cancel = true;
            _trayHidden = true;
            _window?.Hide();
            NotifyHiddenIfNeeded();
            return;
        }

        if (!_normalCloseInvoked)
        {
            _normalCloseInvoked = true;
            try
            {
                OnNormalClose?.Invoke();
            }
            catch (Exception error)
            {
                _log?.Invoke($"{LogPrefix}normal close cleanup failed: {error}");
            }
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        Detach();
    }

    private void OnActivated(object? sender, EventArgs e)
    {
        var window = _window;
        if (window is null)
        {
            return;
        }

        _isActive = true;
        CancelActivationCheck();
        _awaitingActivation = false;
        if (_backend == WindowBackend.Windows)
        {
            EnsureWindowsHook();
        }

        if (_backend == WindowBackend.X11)
        {
            X11WindowInterop.SetUrgencyHint(GetX11Handle(window), false);
            if (_hold && _holdStateSaved && !_inTransition)
            {
                ReassertX11Hold(window);
            }
        }

        if (!_inTransition && window.IsVisible && window.WindowState != WindowState.Minimized)
        {
            NotifyResumedIfNeeded();
        }
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        _isActive = false;
        _wasDeactivated = true;
        if (_inTransition || !_hold || !_holdStateSaved)
        {
            return;
        }

        if (_backend == WindowBackend.X11 && X11WindowInterop.IsActiveWindowPanelOrPopup())
        {
            return;
        }

        ScheduleHoldRaise(fromDeactivation: true);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        var window = _window;
        if (window is null || _inTransition)
        {
            return;
        }

        if (e.Property == Window.WindowStateProperty)
        {
            var state = window.WindowState;
            if (state != WindowState.Minimized)
            {
                _lastNonMinimizedState = state;
                return;
            }

            if (_hold && _holdStateSaved)
            {
                RestoreFromHoldMinimize(window);
            }
            else if (_closeToTray)
            {
                _trayHidden = true;
                window.Hide();
                NotifyPausedIfNeeded();
                NotifyHiddenIfNeeded();
            }
            else
            {
                NotifyPausedIfNeeded();
            }

            return;
        }

        if (e.Property == Visual.IsVisibleProperty && !window.IsVisible)
        {
            NotifyHiddenIfNeeded();
        }
    }

    private void RestoreFromHoldMinimize(Window window)
    {
        try
        {
            if (_backend == WindowBackend.Windows)
            {
#if WINDOWS
                var hwnd = GetHwnd(window);
                if (hwnd != IntPtr.Zero)
                {
                    ShowWindow(hwnd, SW_RESTORE);
                    RaiseHoldNativeWindows(hwnd);
                }
#endif
                _inTransition = true;
                try
                {
                    if (window.WindowState == WindowState.Minimized)
                    {
                        window.WindowState = WindowState.Normal;
                    }

                    ApplyHoldWindows(window);
                }
                finally
                {
                    _inTransition = false;
                }

                return;
            }

            if (_backend == WindowBackend.Wayland)
            {
                window.WindowState = WindowState.FullScreen;
            }
            else
            {
                window.WindowState = WindowState.Normal;
                ApplyUnionGeometry(window);
            }

            ScheduleHoldRaise(fromDeactivation: false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"{LogPrefix}cannot restore held window: {error}");
        }
    }

    private void EnterHold()
    {
        var window = _window;
        if (window is null || _holdStateSaved)
        {
            return;
        }

        _inTransition = true;
        _userOpenedDuringHold = false;
        try
        {
            SaveWindowState(window);
            CaptureBackendPreHold(window);
            EnsureShown(window);
            _holdStateSaved = true;
            switch (_backend)
            {
                case WindowBackend.Windows:
                    ApplyHoldWindows(window);
                    break;
                case WindowBackend.Wayland:
                    ApplyHoldWayland(window);
                    break;
                default:
                    ApplyHoldAvalonia(window);
                    break;
            }

            StartActivationCheck();
        }
        catch (Exception error)
        {
            _log?.Invoke($"{LogPrefix}cannot enter strict hold: {error}");
        }
        finally
        {
            _inTransition = false;
        }
    }

    private void ExitHold()
    {
        var window = _window;
        _inTransition = true;
        try
        {
            CancelActivationCheck();
            CancelScheduledRaise();
            if (window is null)
            {
                return;
            }

            switch (_backend)
            {
                case WindowBackend.Windows:
                    RestoreFromHoldWindows(window);
                    break;
                case WindowBackend.Wayland:
                    RestoreFromHoldWayland(window);
                    break;
                default:
                    RestoreFromHoldAvalonia(window);
                    break;
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"{LogPrefix}cannot leave strict hold: {error}");
        }
        finally
        {
            _holdStateSaved = false;
            _inTransition = false;
        }
    }

    private void SaveWindowState(Window window)
    {
        _savedState = window.WindowState == WindowState.Minimized
            ? _lastNonMinimizedState
            : window.WindowState;
        if (_savedState == WindowState.Minimized)
        {
            _savedState = WindowState.Normal;
        }

        _savedDecorations = window.WindowDecorations;
        _savedTopmost = window.Topmost;
        _savedCanResize = window.CanResize;
        _savedPosition = window.Position;
        _savedWidth = window.Width;
        _savedHeight = window.Height;
        _savedVisible = window.IsVisible;
        _savedX11Above = false;
        _savedX11Sticky = false;
    }

    private void CaptureBackendPreHold(Window window)
    {
        if (_backend == WindowBackend.X11)
        {
            var handle = GetX11Handle(window);
            if (handle != IntPtr.Zero)
            {
                var state = X11WindowInterop.QueryWindowState(handle);
                _savedX11Above = state.Above;
                _savedX11Sticky = state.Sticky;
            }
        }

#if WINDOWS
        if (_backend == WindowBackend.Windows)
        {
            EnsureWindowsHook();
            var hwnd = GetHwnd(window);
            _winHwnd = hwnd;
            if (hwnd != IntPtr.Zero)
            {
                _winSavedPlacement = new WINDOWPLACEMENT
                {
                    length = Marshal.SizeOf<WINDOWPLACEMENT>(),
                };
                _winSavedPlacementValid = GetWindowPlacement(hwnd, ref _winSavedPlacement);
                _winSavedStyle = GetWindowLongPtr(hwnd, GWL_STYLE);
                _winSavedExStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
                _winSavedVisible = IsWindowVisible(hwnd);
            }
        }
#endif
    }

    private static void EnsureShown(Window window)
    {
        if (!window.IsVisible)
        {
            window.Show();
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
    }

    private void ApplyHoldWindows(Window window)
    {
#if WINDOWS
        var hwnd = GetHwnd(window);
        if (hwnd != IntPtr.Zero)
        {
            ShowWindow(hwnd, SW_SHOWNORMAL);
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(0x90000000L));
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(_winSavedExStyle.ToInt64() | 0x8L));
            var x = GetSystemMetrics(SM_XVIRTUALSCREEN);
            var y = GetSystemMetrics(SM_YVIRTUALSCREEN);
            var width = GetSystemMetrics(SM_CXVIRTUALSCREEN);
            var height = GetSystemMetrics(SM_CYVIRTUALSCREEN);
            if (width > 0 && height > 0)
            {
                SetWindowPos(
                    hwnd,
                    HWND_TOPMOST,
                    x,
                    y,
                    width,
                    height,
                    SWP_FRAMECHANGED | SWP_SHOWWINDOW);
            }

            SetForegroundWindow(hwnd);
            return;
        }
#endif
        ApplyHoldAvalonia(window);
    }

    private void ApplyHoldWayland(Window window)
    {
        window.WindowDecorations = WindowDecorations.None;
        window.CanResize = false;
        window.Topmost = true;
        window.WindowState = WindowState.FullScreen;
        window.Activate();
    }

    private void ApplyHoldAvalonia(Window window)
    {
        if (window.WindowState == WindowState.Maximized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.WindowDecorations = WindowDecorations.None;
        window.CanResize = false;
        window.Topmost = true;
        ApplyUnionGeometry(window);
        if (_backend == WindowBackend.X11)
        {
            var handle = GetX11Handle(window);
            X11WindowInterop.SetWmState(handle, above: true, sticky: true);
            X11WindowInterop.RequestActivate(handle);
        }

        window.Activate();
    }

    private void ApplyUnionGeometry(Window window)
    {
        var screens = window.Screens.All;
        if (screens.Count == 0)
        {
            return;
        }

        var scale = window.Screens.Primary?.Scaling ?? window.RenderScaling;
        if (scale <= 0)
        {
            scale = 1;
        }

        var minX = screens.Min(screen => screen.Bounds.X);
        var minY = screens.Min(screen => screen.Bounds.Y);
        var maxX = screens.Max(screen => screen.Bounds.X + screen.Bounds.Width);
        var maxY = screens.Max(screen => screen.Bounds.Y + screen.Bounds.Height);
        if (maxX <= minX || maxY <= minY)
        {
            return;
        }

        window.Position = new PixelPoint(minX, minY);
        window.Width = (maxX - minX) / scale;
        window.Height = (maxY - minY) / scale;
    }

    private void RestoreFromHoldWindows(Window window)
    {
#if WINDOWS
        var hwnd = GetHwnd(window);
        if (hwnd == IntPtr.Zero)
        {
            RestoreFromHoldAvalonia(window);
            return;
        }

        SetWindowLongPtr(hwnd, GWL_EXSTYLE, _winSavedExStyle);
        SetWindowLongPtr(hwnd, GWL_STYLE, _winSavedStyle);
        if (_winSavedPlacementValid)
        {
            SetWindowPlacement(hwnd, ref _winSavedPlacement);
        }

        SetWindowPos(
            hwnd,
            HWND_NOTOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        if (_trayHidden || (!_winSavedVisible && !_userOpenedDuringHold))
        {
            window.Hide();
            return;
        }

        var maximized = _winSavedPlacementValid && _winSavedPlacement.showCmd == SW_SHOWMAXIMIZED;
        if (!window.IsVisible)
        {
            window.Show();
        }

        ShowWindow(hwnd, maximized ? SW_SHOWMAXIMIZED : SW_SHOWNORMAL);
        window.WindowState = maximized ? WindowState.Maximized : WindowState.Normal;
#else
        RestoreFromHoldAvalonia(window);
#endif
    }

    private void RestoreFromHoldWayland(Window window)
    {
        if (window.WindowState == WindowState.FullScreen)
        {
            window.WindowState = WindowState.Normal;
        }

        window.WindowDecorations = _savedDecorations;
        window.CanResize = _savedCanResize;
        window.Topmost = _savedTopmost;
        window.Width = _savedWidth;
        window.Height = _savedHeight;
        var target = _savedState == WindowState.Maximized
            ? WindowState.Maximized
            : WindowState.Normal;
        window.WindowState = target;
        RestoreVisibilityAfterHold(window, target);
    }

    private void RestoreFromHoldAvalonia(Window window)
    {
        if (window.WindowState == WindowState.FullScreen)
        {
            window.WindowState = WindowState.Normal;
        }

        window.WindowDecorations = _savedDecorations;
        window.CanResize = _savedCanResize;
        window.Topmost = _savedTopmost;
        if (_backend == WindowBackend.X11)
        {
            var handle = GetX11Handle(window);
            X11WindowInterop.SetUrgencyHint(handle, false);
            X11WindowInterop.SetWmState(handle, _savedX11Above, _savedX11Sticky);
        }

        window.WindowState = WindowState.Normal;
        window.Position = _savedPosition;
        window.Width = _savedWidth;
        window.Height = _savedHeight;
        var target = _savedState == WindowState.Maximized
            ? WindowState.Maximized
            : WindowState.Normal;
        window.WindowState = target;
        RestoreVisibilityAfterHold(window, target);
    }

    private void RestoreVisibilityAfterHold(Window window, WindowState target)
    {
        if (_trayHidden || (!_savedVisible && !_userOpenedDuringHold))
        {
            window.Hide();
            return;
        }

        if (!window.IsVisible)
        {
            window.Show();
        }

        if (target == WindowState.Maximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    private void ShowAndActivate(Window window)
    {
        if (_backend == WindowBackend.Windows)
        {
#if WINDOWS
            var hwnd = GetHwnd(window);
            if (hwnd != IntPtr.Zero)
            {
                if (!window.IsVisible)
                {
                    window.Show();
                }

                if (window.WindowState == WindowState.Minimized)
                {
                    window.WindowState = _lastNonMinimizedState == WindowState.Minimized
                        ? WindowState.Normal
                        : _lastNonMinimizedState;
                }

                if (IsIconic(hwnd))
                {
                    ShowWindow(hwnd, SW_RESTORE);
                }
                else
                {
                    ShowWindow(hwnd, SW_SHOW);
                }

                SetWindowPos(
                    hwnd,
                    HWND_TOP,
                    0,
                    0,
                    0,
                    0,
                    SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW);
                if (!SetForegroundWindow(hwnd))
                {
                    var flash = new FLASHWINFO
                    {
                        cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
                        hwnd = hwnd,
                        dwFlags = FLASHW_ALL,
                        uCount = 5,
                        dwTimeout = 0,
                    };
                    FlashWindowEx(ref flash);
                }

                return;
            }
#endif
        }

        if (!window.IsVisible)
        {
            window.Show();
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = _lastNonMinimizedState == WindowState.Minimized
                ? WindowState.Normal
                : _lastNonMinimizedState;
        }

        if (_backend == WindowBackend.X11)
        {
            X11WindowInterop.RequestActivate(GetX11Handle(window));
        }

        window.Activate();
        StartActivationCheck();
    }

    private void ReassertX11Hold(Window window)
    {
        if (_backend != WindowBackend.X11)
        {
            return;
        }

        ApplyUnionGeometry(window);
        window.Topmost = true;
        X11WindowInterop.SetWmState(GetX11Handle(window), above: true, sticky: true);
    }

    private void ScheduleHoldRaise(bool fromDeactivation)
    {
        if (fromDeactivation)
        {
            _raiseFromDeactivation = true;
        }

        if (_raiseScheduled)
        {
            return;
        }

        _raiseScheduled = true;
        Dispatcher.UIThread.Post(() =>
        {
            _raiseScheduled = false;
            var fromDeact = _raiseFromDeactivation;
            _raiseFromDeactivation = false;
            RaiseHold(fromDeact);
        });
    }

    private void CancelScheduledRaise()
    {
        _raiseScheduled = false;
        _raiseFromDeactivation = false;
    }

    private void RaiseHold(bool fromDeactivation)
    {
        var window = _window;
        if (window is null || !_hold || !_holdStateSaved || _inTransition || _raising)
        {
            return;
        }

        if (fromDeactivation &&
            _backend == WindowBackend.X11 &&
            X11WindowInterop.IsActiveWindowPanelOrPopup())
        {
            return;
        }

        _raising = true;
        try
        {
            switch (_backend)
            {
                case WindowBackend.Windows:
                    EnsureShown(window);
#if WINDOWS
                    var hwnd = GetHwnd(window);
                    if (hwnd != IntPtr.Zero)
                    {
                        RaiseHoldNativeWindows(hwnd);
                    }
#endif
                    break;
                case WindowBackend.X11:
                    EnsureShown(window);
                    ApplyUnionGeometry(window);
                    window.Topmost = true;
                    var handle = GetX11Handle(window);
                    X11WindowInterop.SetWmState(handle, above: true, sticky: true);
                    X11WindowInterop.RequestActivate(handle);
                    window.Activate();
                    StartActivationCheck();
                    break;
                case WindowBackend.Wayland:
                    if (!window.IsVisible)
                    {
                        window.Show();
                    }

                    if (window.WindowState == WindowState.Minimized)
                    {
                        window.WindowState = WindowState.Normal;
                    }

                    if (window.WindowState != WindowState.FullScreen)
                    {
                        window.WindowState = WindowState.FullScreen;
                    }

                    window.Activate();
                    break;
                default:
                    EnsureShown(window);
                    ApplyUnionGeometry(window);
                    window.Topmost = true;
                    window.Activate();
                    break;
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"{LogPrefix}cannot raise held window: {error}");
        }
        finally
        {
            _raising = false;
        }
    }

    private void StartActivationCheck()
    {
        if (_backend != WindowBackend.X11)
        {
            return;
        }

        CancelActivationCheck();
        _awaitingActivation = true;
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(300),
        };
        timer.Tick += OnActivationTimerTick;
        _activationTimer = timer;
        timer.Start();
    }

    private void OnActivationTimerTick(object? sender, EventArgs e)
    {
        var timer = _activationTimer;
        _activationTimer = null;
        if (timer is not null)
        {
            timer.Tick -= OnActivationTimerTick;
            timer.Stop();
        }

        var shouldCheck = (_hold && _holdStateSaved) || _awaitingActivation;
        _awaitingActivation = false;
        var window = _window;
        if (!shouldCheck ||
            window is null ||
            _backend != WindowBackend.X11 ||
            _isActive ||
            !window.IsVisible)
        {
            return;
        }

        X11WindowInterop.SetUrgencyHint(GetX11Handle(window), true);
    }

    private void CancelActivationCheck()
    {
        var timer = _activationTimer;
        _activationTimer = null;
        if (timer is not null)
        {
            timer.Tick -= OnActivationTimerTick;
            timer.Stop();
        }

        _awaitingActivation = false;
    }

    private void NotifyHiddenIfNeeded()
    {
        if (_hiddenNotified)
        {
            return;
        }

        _hiddenNotified = true;
        try
        {
            OnAppHidden?.Invoke();
        }
        catch (Exception error)
        {
            _log?.Invoke($"{LogPrefix}app hidden callback failed: {error}");
        }
    }

    private void NotifyPausedIfNeeded()
    {
        if (_pausedNotified)
        {
            return;
        }

        _pausedNotified = true;
        try
        {
            OnAppPaused?.Invoke();
        }
        catch (Exception error)
        {
            _log?.Invoke($"{LogPrefix}app paused callback failed: {error}");
        }
    }

    private void NotifyResumedIfNeeded()
    {
        if (!_hiddenNotified && !_pausedNotified && !_wasDeactivated)
        {
            return;
        }

        _hiddenNotified = false;
        _pausedNotified = false;
        _wasDeactivated = false;
        try
        {
            OnAppResumed?.Invoke();
        }
        catch (Exception error)
        {
            _log?.Invoke($"{LogPrefix}app resumed callback failed: {error}");
        }
    }

    private static IntPtr GetX11Handle(Window window) =>
        window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    private bool GetHwndCore(Window window, out IntPtr hwnd)
    {
        hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        return hwnd != IntPtr.Zero;
    }

#if WINDOWS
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

    private void Detach()
    {
        var window = _window;
        if (window is not null)
        {
            window.Closing -= OnClosing;
            window.Closed -= OnClosed;
            window.Activated -= OnActivated;
            window.Deactivated -= OnDeactivated;
            window.PropertyChanged -= OnWindowPropertyChanged;
        }

        CancelActivationCheck();
        CancelScheduledRaise();
#if WINDOWS
        DetachWindowsHook();
#endif
        _window = null;
        _attached = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Detach();
    }

    private static async Task<T> OnUiThreadAsync<T>(Func<T> action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            return action();
        }

        return await Dispatcher.UIThread.InvokeAsync(action);
    }
}
