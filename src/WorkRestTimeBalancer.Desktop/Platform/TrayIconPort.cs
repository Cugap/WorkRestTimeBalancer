using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using WorkRestTimeBalancer.App.Desktop;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Трей через Avalonia <see cref="TrayIcon"/>: иконка, подсказка, нативное
/// меню из пунктов оболочки и клики. Все обращения к UI выполняются в потоке
/// диспетчера; ошибки пробрасываются, чтобы оболочка пометила трей
/// недоступным и сняла перехват закрытия.
/// </summary>
public sealed class TrayIconPort : ITrayPort
{
    public const string AssemblyName = "WorkRestTimeBalancer.App";

    private readonly object _gate = new();
    private readonly List<ITrayListener> _listeners = new();
    private TrayIcon? _tray;
    private TrayIcons? _icons;
    private NativeMenu? _menu;

    public static string ResolveIconUri(string iconPath)
    {
        if (iconPath.StartsWith("avares://", StringComparison.Ordinal))
        {
            return iconPath;
        }

        var relative = iconPath.Replace('\\', '/').TrimStart('/');
        if (relative.StartsWith("assets/", StringComparison.OrdinalIgnoreCase))
        {
            relative = "Assets/" + relative["assets/".Length..];
        }

        return $"avares://{AssemblyName}/{relative}";
    }

    public Task SetIconAsync(string iconPath) =>
        OnUiThread(() =>
        {
            var app = Application.Current ??
                throw new InvalidOperationException("Avalonia application is not initialized");
            var stream = AssetLoader.Open(new Uri(ResolveIconUri(iconPath)));
            var icon = new WindowIcon(stream);
            if (_tray is null)
            {
                var tray = new TrayIcon
                {
                    Icon = icon,
                    IsVisible = true,
                };
                tray.Clicked += OnTrayIconClicked;
                var icons = new TrayIcons { tray };
                TrayIcon.SetIcons(app, icons);
                _tray = tray;
                _icons = icons;
            }
            else
            {
                _tray.Icon = icon;
                _tray.IsVisible = true;
            }
        });

    public Task SetToolTipAsync(string toolTip) =>
        OnUiThread(() =>
        {
            var tray = _tray ?? throw new InvalidOperationException("tray is not initialized");
            tray.ToolTipText = toolTip;
        });

    public Task SetContextMenuAsync(TrayMenu menu) =>
        OnUiThread(() =>
        {
            var tray = _tray ?? throw new InvalidOperationException("tray is not initialized");
            var nativeMenu = new NativeMenu();
            foreach (var item in menu.Items)
            {
                var captured = item;
                var nativeItem = new NativeMenuItem(item.Label);
                nativeItem.Click += (_, _) => NotifyMenuClicked(captured);
                nativeMenu.Items.Add(nativeItem);
            }

            _menu = nativeMenu;
            tray.Menu = nativeMenu;
        });

    public void AddListener(ITrayListener listener)
    {
        lock (_gate)
        {
            if (!_listeners.Contains(listener))
            {
                _listeners.Add(listener);
            }
        }
    }

    public void RemoveListener(ITrayListener listener)
    {
        lock (_gate)
        {
            _listeners.Remove(listener);
        }
    }

    public Task DestroyAsync() =>
        OnUiThread(() =>
        {
            var tray = _tray;
            if (tray is not null)
            {
                tray.Clicked -= OnTrayIconClicked;
                tray.IsVisible = false;
                tray.Menu = null;
            }

            var app = Application.Current;
            if (app is not null && _icons is not null)
            {
                _icons.Clear();
                TrayIcon.SetIcons(app, _icons);
            }

            _tray = null;
            _icons = null;
            _menu = null;
        });

    private void OnTrayIconClicked(object? sender, EventArgs e)
    {
        ITrayListener[] listeners;
        lock (_gate)
        {
            listeners = _listeners.ToArray();
        }

        foreach (var listener in listeners)
        {
            listener.OnTrayIconMouseDown();
        }
    }

    private void NotifyMenuClicked(TrayMenuItem item)
    {
        ITrayListener[] listeners;
        lock (_gate)
        {
            listeners = _listeners.ToArray();
        }

        foreach (var listener in listeners)
        {
            listener.OnTrayMenuItemClick(item);
        }
    }

    private static async Task OnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(action);
    }
}
