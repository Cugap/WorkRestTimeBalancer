using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.Window;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Desktop;

/// <summary>
/// Трей и поведение окна на Windows, Linux и macOS. Ядро о трее не знает: ритм и
/// напоминания идут как обычно, а трей прячет окно и даёт открыть приложение
/// или завершить рабочий день. На macOS трей поднимается сразу, как на Windows,
/// без D-Bus-пробы.
/// </summary>
public sealed class DesktopShell :
    IDesktopPreferences,
    ITrayMenuRefresher,
    IStrictHoldPort,
    ITrayListener
{
    public const string OpenItemKey = "open";
    public const string FinishItemKey = "finish";
    public const string ExitItemKey = "exit";
    public static readonly TimeSpan TrayHostCheckTimeout = TimeSpan.FromSeconds(2);

    private readonly PlatformKind? _platform;
    private readonly ITrayHostProbe _trayHostProbe;
    private readonly ITrayPort _tray;
    private readonly IDesktopWindowPort _window;
    private readonly IWindowActivator? _windowActivator;
    private readonly Func<Task>? _saveSession;
    private readonly Action<string>? _log;

    private bool _closeToTray;
    private bool _started;
    private bool _trayAvailable;
    private bool _trayStarted;
    private bool _trayUnavailable;

    public DesktopShell(
        WorkDayEngine engine,
        IClock clock,
        IAutostartPort? autostart = null,
        PlatformKind? platform = null,
        ITrayHostProbe? trayHostProbe = null,
        ITrayPort? tray = null,
        Func<Task>? saveSession = null,
        IDesktopWindowPort? window = null,
        IWindowActivator? windowActivator = null,
        Action<string>? log = null)
    {
        Engine = engine;
        Clock = clock;
        _platform = platform;
        Autostart = autostart ?? AutostartFactory.DefaultAutostart(platform);
        _trayHostProbe = trayHostProbe ?? new UnavailableTrayHostProbe();
        _tray = tray ?? new NullTrayPort();
        _window = window ?? new UnavailableDesktopWindowPort();
        _windowActivator = windowActivator;
        _saveSession = saveSession;
        _log = log;
    }

    public WorkDayEngine Engine { get; }

    public IClock Clock { get; }

    public IAutostartPort Autostart { get; }

    /// <summary>Показать окно приложения: из трея или из уведомления.</summary>
    public Action? OnOpenRequested { get; set; }

    /// <summary>Выйти из приложения: оболочка сохраняет данные и завершает процесс.</summary>
    public Action? OnExitRequested { get; set; }

    public bool CloseToTray => _closeToTray;

    private PlatformKind TargetPlatform => _platform ?? PlatformContext.Kind;

    /// <summary>
    /// Возможности платформы: оболочка даёт модулю вид платформы и факт о трее,
    /// а доступность выводит модуль — сама оболочка формулу не вычисляет.
    /// </summary>
    public PlatformCapabilities Capabilities => new(TargetPlatform, TrayAvailable);

    public bool IsSupported => Capabilities.IsSupported;

    public bool SupportsStrictMode => Capabilities.SupportsStrictMode;

    public bool StrictModeAvailable => Capabilities.StrictModeAvailable;

    /// <summary>Факт о трее: поднят ли он (на Linux — результат пробы хоста).</summary>
    public bool TrayAvailable =>
        TargetPlatform is PlatformKind.Windows or PlatformKind.MacOS ? !_trayUnavailable : _trayAvailable;

    public bool TrayNeedsStatusNotifierHost => Capabilities.TrayNeedsStatusNotifierHost;

    /// <summary>
    /// На macOS переключатель «Сворачивать в трей» не показывается: приложение
    /// держат Dock и значок в строке меню, а закрытие окна всегда прячет его.
    /// </summary>
    public bool ShowsMinimizeToTrayToggle => Capabilities.ShowsMinimizeToTrayToggle;

    /// <summary>
    /// На macOS значок трея живёт в строке меню, а не на панели задач,
    /// поэтому тексты настроек используют формулировки строки меню.
    /// </summary>
    public bool TrayLivesInMenuBar => Capabilities.TrayLivesInMenuBar;

    private string TrayIconPath =>
        TargetPlatform is PlatformKind.Linux or PlatformKind.MacOS
            ? "assets/tray_icon.png"
            : "assets/tray_icon.ico";

    public async Task StartAsync()
    {
        if (!IsSupported || _started)
        {
            return;
        }

        _started = true;
        // Чтение настроек для трея и автозапуска — часы здесь не тикают.
        var settings = Engine.PeekSnapshot(Clock.Now()).Settings;
        if (TargetPlatform == PlatformKind.Linux)
        {
            await StartLinuxAsync(settings).ConfigureAwait(false);
            return;
        }

        // macOS: строгий режим не поддерживается, поэтому сохранённый
        // strictMode выключается при старте с сохранением — как на Linux
        // без хоста трея. На Windows настройки не трогаются.
        if (TargetPlatform == PlatformKind.MacOS)
        {
            settings = await DisableUnavailableSettingsAsync(settings).ConfigureAwait(false);
        }

        // Windows и macOS: трей поднимается сразу, без D-Bus-пробы.
        await StartTrayFirstAsync(settings).ConfigureAwait(false);
    }

    /// <summary>
    /// Путь Windows и macOS: трей поднимается сразу, без D-Bus-пробы, и перехват
    /// закрытия применяется до показа трея.
    /// </summary>
    private async Task StartTrayFirstAsync(RhythmSettings settings)
    {
        _trayUnavailable = false;
        // macOS: закрытие окна всегда прячет его (нативная модель Dock), поэтому
        // перехват закрытия включён всегда, независимо от настройки MinimizeToTray:
        // иначе крестик отменяет напоминания, а приложение живёт в Dock.
        _closeToTray = TargetPlatform == PlatformKind.MacOS
            || settings.MinimizeToTray
            || settings.StrictModeActive;
        await InvokeWindowAsync(() => _window.SetCloseToTrayAsync(_closeToTray)).ConfigureAwait(false);
        await SyncAutostartAsync(settings).ConfigureAwait(false);

        var trayStarted = await AttemptAsync("tray", StartTrayAsync).ConfigureAwait(false);
        if (trayStarted)
        {
            return;
        }

        _trayUnavailable = true;
        await AttemptAsync("tray cleanup", _tray.DestroyAsync).ConfigureAwait(false);
        if (_closeToTray)
        {
            await InvokeWindowAsync(() => _window.SetCloseToTrayAsync(false)).ConfigureAwait(false);
            _closeToTray = false;
        }
    }

    private async Task StartLinuxAsync(RhythmSettings settings)
    {
        _trayAvailable = await CheckTrayHostAsync().ConfigureAwait(false);
        settings = await DisableUnavailableSettingsAsync(settings).ConfigureAwait(false);
        await SyncAutostartAsync(settings).ConfigureAwait(false);
        if (!_trayAvailable)
        {
            return;
        }

        var trayStarted = await AttemptAsync("tray", StartTrayAsync).ConfigureAwait(false);
        if (!trayStarted)
        {
            _trayAvailable = false;
            await AttemptAsync("tray cleanup", _tray.DestroyAsync).ConfigureAwait(false);
            await DisableUnavailableSettingsAsync(settings).ConfigureAwait(false);
            return;
        }

        var desired = settings.MinimizeToTray || settings.StrictModeActive;
        var applied = await InvokeWindowAsync(() => _window.SetCloseToTrayAsync(desired)).ConfigureAwait(false);
        _closeToTray = desired && applied;
    }

    private async Task SyncAutostartAsync(RhythmSettings settings)
    {
        await AttemptAsync(
            "autostart",
            async () => { await Autostart.SetEnabledAsync(settings.LaunchAtStartup).ConfigureAwait(false); })
            .ConfigureAwait(false);
    }

    private async Task<RhythmSettings> DisableUnavailableSettingsAsync(RhythmSettings settings)
    {
        var updated = Capabilities.Reconcile(settings).Settings;
        if (updated == settings)
        {
            return settings;
        }

        var now = Clock.Now();
        var result = Engine.UpdateSettings(now, updated);
        if (result is not WorkDayCommandAccepted)
        {
            _log?.Invoke($"desktop: cannot disable unavailable settings: {result}");
            return settings;
        }

        var save = _saveSession;
        if (save is not null)
        {
            try
            {
                await save().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                _log?.Invoke($"desktop: cannot save settings: {error}");
            }
        }

        // UpdateSettings уже тикнул часы на now — повторный тик не нужен.
        return Engine.PeekSnapshot(now).Settings;
    }

    private async Task<bool> CheckTrayHostAsync()
    {
        try
        {
            return await _trayHostProbe.ProbeAsync().WaitAsync(TrayHostCheckTimeout).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"desktop: tray host check failed: {error}");
            return false;
        }
    }

    private async Task StartTrayAsync()
    {
        await _tray.SetIconAsync(TrayIconPath).ConfigureAwait(false);
        await _tray.SetToolTipAsync("WorkRestTimeBalancer").ConfigureAwait(false);
        await ApplyMenuAsync().ConfigureAwait(false);
        _tray.AddListener(this);
        _trayStarted = true;
    }

    private async Task<bool> AttemptAsync(string step, Func<Task> body)
    {
        try
        {
            await body().ConfigureAwait(false);
            return true;
        }
        catch (Exception error)
        {
            _log?.Invoke($"desktop: {step} unavailable: {error}");
            return false;
        }
    }

    /// <summary>Пункты меню трея для текущего состояния.</summary>
    public IReadOnlyList<TrayMenuItem> MenuItems()
    {
        var snapshot = Engine.Snapshot(Clock.Now());
        var canFinish = snapshot.AvailableCommands.Contains(WorkDayCommand.Finish);
        const string finishLabel = "Завершить рабочий день";
        return new[]
        {
            new TrayMenuItem(OpenItemKey, "Открыть приложение"),
            new TrayMenuItem(
                FinishItemKey,
                canFinish ? finishLabel : $"{finishLabel} (недоступно)"),
            new TrayMenuItem(ExitItemKey, "Выход"),
        };
    }

    private Task ApplyMenuAsync() => _tray.SetContextMenuAsync(new TrayMenu(MenuItems()));

    public async Task RefreshAsync()
    {
        if (!IsSupported || !_started || !TrayAvailable)
        {
            return;
        }

        try
        {
            await ApplyMenuAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"desktop: cannot refresh menu: {error}");
        }
    }

    public void ShowWindow()
    {
        _ = ActivateWindowAsync();
        _ = MarkUserOpenedAsync();
        OnOpenRequested?.Invoke();
    }

    private Task ActivateWindowAsync()
    {
        if (_windowActivator is not null)
        {
            return _windowActivator.ActivateAppWindowAsync();
        }

        return InvokeWindowAsync(() => _window.ShowWindowAsync());
    }

    public async Task MarkUserOpenedAsync()
    {
        if (!IsSupported)
        {
            return;
        }

        await InvokeWindowAsync(() => _window.MarkUserOpenedAsync()).ConfigureAwait(false);
    }

    public async Task<bool> SetCloseToTrayAsync(bool enabled)
    {
        if (!IsSupported)
        {
            _closeToTray = enabled;
            return false;
        }

        // macOS: закрытие окна всегда прячет его (нативная модель Dock),
        // поэтому запросы выключить перехват (сброс «По умолчанию») не действуют.
        if (TargetPlatform == PlatformKind.MacOS)
        {
            enabled = true;
        }

        if (enabled && !TrayAvailable)
        {
            _closeToTray = false;
            return false;
        }

        if (!TrayAvailable)
        {
            _closeToTray = false;
            return true;
        }

        var previous = _closeToTray;
        _closeToTray = enabled;
        var applied = await InvokeWindowAsync(() => _window.SetCloseToTrayAsync(enabled)).ConfigureAwait(false);
        if (!applied && TargetPlatform == PlatformKind.Linux)
        {
            _closeToTray = previous;
        }

        return applied;
    }

    public Task<bool> SetLaunchAtStartupAsync(bool enabled)
    {
        if (!IsSupported)
        {
            return Task.FromResult(false);
        }

        return Autostart.SetEnabledAsync(enabled);
    }

    public async Task SetHoldAsync(bool hold)
    {
        if (!SupportsStrictMode)
        {
            return;
        }

        await InvokeWindowAsync(() => _window.SetStrictHoldAsync(hold)).ConfigureAwait(false);
    }

    private async Task<bool> InvokeWindowAsync(Func<Task<bool>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"desktop: window channel failed: {error}");
            return false;
        }
    }

    public void OnTrayMenuItemClick(TrayMenuItem item)
    {
        switch (item.Key)
        {
            case OpenItemKey:
                ShowWindow();
                break;
            case FinishItemKey:
                Engine.FinishWorkDay(Clock.Now());
                _ = RefreshAsync();
                break;
            case ExitItemKey:
                OnExitRequested?.Invoke();
                break;
        }
    }

    public void OnTrayIconMouseDown() => ShowWindow();

    public async Task DisposeAsync()
    {
        if (!IsSupported || !_started)
        {
            return;
        }

        if (_trayStarted)
        {
            _tray.RemoveListener(this);
            try
            {
                await _tray.DestroyAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                _log?.Invoke($"desktop: cannot destroy tray: {error}");
            }

            _trayStarted = false;
            _trayAvailable = false;
            if (TargetPlatform is PlatformKind.Windows or PlatformKind.MacOS)
            {
                _trayUnavailable = true;
            }
        }

        _started = false;
    }
}
