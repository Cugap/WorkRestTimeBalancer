using Avalonia.Controls;
using WorkRestTimeBalancer.App.Desktop;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Заглушка порта окна до полноценного контроллера удержания/трея (тикет 04).
/// Даёт базовое поведение: показать/поднять окно, свернуть в трей по флагу,
/// удерживать поверх при строгом отдыхе.
/// </summary>
public sealed class DesktopWindowPort : IDesktopWindowPort
{
    private Window? _window;
    private bool _closeToTray;
    private bool _hold;
    private bool _userOpened;
    private WindowState _savedState = WindowState.Normal;
    private bool _savedTopmost;
    private bool _savedCanResize = true;

    public void Attach(Window window)
    {
        _window = window;
        window.Closing += OnClosing;
    }

    public Task<bool> SetCloseToTrayAsync(bool enabled)
    {
        _closeToTray = enabled;
        return Task.FromResult(true);
    }

    public Task<bool> ShowWindowAsync()
    {
        var window = _window;
        if (window is null)
        {
            return Task.FromResult(false);
        }

        if (!window.IsVisible)
        {
            window.Show();
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        return Task.FromResult(true);
    }

    public bool UserOpened => _userOpened;

    public Task<bool> MarkUserOpenedAsync()
    {
        _userOpened = true;
        return Task.FromResult(true);
    }

    public Task<bool> SetStrictHoldAsync(bool hold)
    {
        _hold = hold;
        var window = _window;
        if (window is null)
        {
            return Task.FromResult(true);
        }

        if (hold)
        {
            _savedState = window.WindowState;
            _savedTopmost = window.Topmost;
            _savedCanResize = window.CanResize;
            window.CanResize = false;
            window.Topmost = true;
            window.WindowState = WindowState.FullScreen;
            window.Activate();
        }
        else
        {
            window.Topmost = _savedTopmost;
            window.CanResize = _savedCanResize;
            window.WindowState = _savedState;
        }

        return Task.FromResult(true);
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_hold)
        {
            e.Cancel = true;
            return;
        }

        if (_closeToTray)
        {
            e.Cancel = true;
            _window?.Hide();
        }
    }
}
