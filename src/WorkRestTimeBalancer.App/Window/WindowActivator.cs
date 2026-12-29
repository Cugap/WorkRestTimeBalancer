using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Ports;

namespace WorkRestTimeBalancer.App.Window;

/// <summary>Показать окно приложения и поднять его на передний план.</summary>
public interface IWindowActivator
{
    Task ActivateAppWindowAsync();
}

/// <summary>Ничего не делает: платформа без показа окна.</summary>
public sealed class NoopWindowActivator : IWindowActivator
{
    public Task ActivateAppWindowAsync() => Task.CompletedTask;
}

/// <summary>
/// Порт <c>activateAppWindow</c>: на Windows, Linux и macOS поднимает окно через
/// порт окна, на остальных платформах ничего не делает. Ошибки только логируются
/// и не срывают ритм.
/// </summary>
public sealed class DesktopWindowActivator : IWindowActivator
{
    private readonly PlatformKind _platform;
    private readonly IDesktopWindowPort _window;
    private readonly Action<string>? _log;

    public DesktopWindowActivator(
        PlatformKind platform,
        IDesktopWindowPort window,
        Action<string>? log = null)
    {
        _platform = platform;
        _window = window;
        _log = log;
    }

    public async Task ActivateAppWindowAsync()
    {
        if (_platform is not (PlatformKind.Linux or PlatformKind.Windows or PlatformKind.MacOS))
        {
            return;
        }

        try
        {
            await _window.ShowWindowAsync().ConfigureAwait(false);
        }
        catch (MissingPluginException error)
        {
            _log?.Invoke($"rest reminders: window channel unavailable: {error}");
        }
        catch (PlatformException error)
        {
            _log?.Invoke($"rest reminders: window channel failed: {error}");
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: cannot raise window: {error}");
        }
    }
}
