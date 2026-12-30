namespace WorkRestTimeBalancer.App.Desktop;

/// <summary>Возможности оболочки, нужные экрану настроек.</summary>
public interface IDesktopPreferences
{
    bool IsSupported { get; }

    bool SupportsStrictMode { get; }

    bool StrictModeAvailable { get; }

    bool TrayAvailable { get; }

    bool TrayNeedsStatusNotifierHost { get; }

    /// <summary>
    /// Показывать ли переключатель «Сворачивать в трей»: на macOS жизнь приложения
    /// держат Dock и значок в строке меню, поэтому переключателя там нет.
    /// </summary>
    bool ShowsMinimizeToTrayToggle { get; }

    /// <summary>
    /// Живёт ли значок трея в строке меню: на macOS это так, и тексты настроек
    /// говорят о строке меню, а не о панели задач Windows.
    /// </summary>
    bool TrayLivesInMenuBar { get; }

    Task<bool> SetCloseToTrayAsync(bool enabled);

    Task<bool> SetLaunchAtStartupAsync(bool enabled);
}

/// <summary>Публикация меню в трей: оболочка пересобирает его после смены состояния.</summary>
public interface ITrayMenuRefresher
{
    Task RefreshAsync();
}

public sealed record TrayMenuItem(string Key, string Label);

public sealed class TrayMenu
{
    public TrayMenu(IReadOnlyList<TrayMenuItem> items)
    {
        Items = items;
    }

    public IReadOnlyList<TrayMenuItem> Items { get; }
}

public interface ITrayListener
{
    void OnTrayMenuItemClick(TrayMenuItem item);

    void OnTrayIconMouseDown();
}

/// <summary>Операции трея, которые нужны оболочке.</summary>
public interface ITrayPort
{
    Task SetIconAsync(string iconPath);

    Task SetToolTipAsync(string toolTip);

    Task SetContextMenuAsync(TrayMenu menu);

    void AddListener(ITrayListener listener);

    void RemoveListener(ITrayListener listener);

    Task DestroyAsync();
}

/// <summary>Заглушка трея: ничего не показывает, но может «отказать» при подъёме.</summary>
public sealed class NullTrayPort : ITrayPort
{
    public bool FailOnStartup { get; set; }

    public Task SetIconAsync(string iconPath) =>
        FailOnStartup
            ? Task.FromException(new InvalidOperationException("tray is not available"))
            : Task.CompletedTask;

    public Task SetToolTipAsync(string toolTip) => Task.CompletedTask;

    public Task SetContextMenuAsync(TrayMenu menu) => Task.CompletedTask;

    public void AddListener(ITrayListener listener)
    {
    }

    public void RemoveListener(ITrayListener listener)
    {
    }

    public Task DestroyAsync() => Task.CompletedTask;
}

/// <summary>Проверка доступности хоста StatusNotifierItem.</summary>
public interface ITrayHostProbe
{
    Task<bool> ProbeAsync();
}

/// <summary>
/// Хост трея недоступен: запасная реализация для платформ без D-Bus-проверки
/// (Windows, Other) и тестов; на Linux desktop-голова использует
/// <c>TrayHostProbe</c>.
/// </summary>
public sealed class UnavailableTrayHostProbe : ITrayHostProbe
{
    public Task<bool> ProbeAsync() => Task.FromResult(false);
}

/// <summary>
/// Операции окна, которые в Flutter выполнял канал раннера
/// <c>work_rest/desktop</c>. Успех — true; ошибка платформы — исключение.
/// </summary>
public interface IDesktopWindowPort
{
    Task<bool> SetCloseToTrayAsync(bool enabled);

    Task<bool> ShowWindowAsync();

    Task<bool> MarkUserOpenedAsync();

    Task<bool> SetStrictHoldAsync(bool hold);
}

/// <summary>Порт окна без реализации: ошибка канала, как на платформе без раннера.</summary>
public sealed class UnavailableDesktopWindowPort : IDesktopWindowPort
{
    public Task<bool> SetCloseToTrayAsync(bool enabled) => throw Unavailable();

    public Task<bool> ShowWindowAsync() => throw Unavailable();

    public Task<bool> MarkUserOpenedAsync() => throw Unavailable();

    public Task<bool> SetStrictHoldAsync(bool hold) => throw Unavailable();

    private static Exception Unavailable() =>
        new Ports.MissingPluginException("desktop window channel unavailable");
}
