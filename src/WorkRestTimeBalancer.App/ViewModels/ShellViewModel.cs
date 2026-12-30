using CommunityToolkit.Mvvm.ComponentModel;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Strict;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.Timing;
using WorkRestTimeBalancer.App.Window;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.ViewModels;

/// <summary>
/// Корень оболочки: сохраняет документ после изменений, ведёт строгий тикер,
/// удержание экрана и foreground-сервис, открывает экраны отдыха, настроек и
/// диагностики. Аналог <c>WorkRestApp</c> из Flutter-версии.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IWorkDayNavigation, IDisposable
{
    public const string WindowTitle = "WorkRestTimeBalancer";

    private readonly WorkDaySession _session;
    private readonly IClock _clock;
    private readonly DocumentTransfer _transfer;
    private readonly RestNotifications? _notifications;
    private readonly IReminderStatusSource? _reminderStatus;
    private readonly DesktopShell? _desktop;
    private readonly IDesktopPreferences? _desktopPreferences;
    private readonly IStrictHoldPort? _strictHold;
    private readonly ITrayMenuRefresher? _trayMenu;
    private readonly StrictModeTicker _strictTicker;
    private readonly KeepScreenOnController _keepScreenOn;
    private readonly StrictBackgroundController _backgroundService;
    private readonly DiagnosticsController? _diagnosticsController;
    private readonly DiagnosticsLog? _diagnosticsLog;
    private readonly IAppTimerFactory _timers;
    private readonly PlatformKind _platform;
    private readonly IWindowActivator? _windowActivator;
    private readonly IClipboard _clipboard;
    private readonly Action<string>? _log;

    private int _openRestScreens;
    private bool _restOpenedFromWorkDay;

    [ObservableProperty]
    private RestViewModel? _rest;

    [ObservableProperty]
    private SettingsViewModel? _settings;

    [ObservableProperty]
    private DiagnosticsViewModel? _diagnostics;

    public ShellViewModel(
        WorkDaySession session,
        IClock? clock = null,
        IAppTimerFactory? timers = null,
        DocumentFileGateway? fileGateway = null,
        RestNotifications? notifications = null,
        IReminderStatusSource? reminderStatus = null,
        DesktopShell? desktop = null,
        IDesktopPreferences? desktopPreferences = null,
        IStrictHoldPort? strictHold = null,
        ITrayMenuRefresher? trayMenu = null,
        IKeepScreenOnPort? keepScreenOn = null,
        IStrictBackgroundPort? strictBackground = null,
        DiagnosticsLog? diagnosticsLog = null,
        PlatformKind? platform = null,
        IWindowActivator? windowActivator = null,
        IClipboard? clipboard = null,
        Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _clock = clock ?? new MonotonicClock();
        _timers = timers ?? new AvaloniaTimerFactory();
        _notifications = notifications;
        _reminderStatus = reminderStatus ?? notifications;
        _desktop = desktop;
        _desktopPreferences = desktopPreferences ?? desktop;
        _strictHold = strictHold;
        _trayMenu = trayMenu ?? desktop;
        _diagnosticsLog = diagnosticsLog;
        _platform = platform ?? PlatformContext.Kind;
        _windowActivator = windowActivator;
        _clipboard = clipboard ?? new NullClipboard();
        _log = log;

        _transfer = new DocumentTransfer(session.Engine, fileGateway ?? new NoopDocumentFileGateway());
        _keepScreenOn = new KeepScreenOnController(keepScreenOn ?? new NoopKeepScreenOnPort(), log);
        _backgroundService = new StrictBackgroundController(
            strictBackground ?? new NoopStrictBackgroundPort(),
            onDiagnostic: message => diagnosticsLog?.Record(message),
            log: log);

        var windowHoldSupported = _strictHold is not null || (_desktop?.SupportsStrictMode ?? false);
        var holdPort = _strictHold ?? _desktop;

        _strictTicker = new StrictModeTicker(
            session.Engine,
            _clock,
            timers: _timers,
            onStateChanged: OnStateChanged,
            onOpenRestScreen: () => OpenRestScreen(userInitiated: false),
            isRestScreenOpen: () => IsRestScreenOpen,
            holdPort: windowHoldSupported ? holdPort : null,
            holdsWindow: windowHoldSupported,
            onSnapshot: snapshot =>
            {
                SyncKeepScreenOn(snapshot);
                _ = _backgroundService.SyncAsync(snapshot);
            },
            onDiagnostic: message => diagnosticsLog?.Record(message),
            onOffer: ShowNativeOffer,
            log: log);
        WindowHoldSupported = windowHoldSupported;

        if (diagnosticsLog is not null)
        {
            _diagnosticsController = new DiagnosticsController(
                session.Engine,
                _clock,
                diagnosticsLog,
                notifications: _notifications,
                reminderStatus: _reminderStatus,
                tickerRunning: () => _strictTicker.IsRunning,
                lastTickAt: () => _strictTicker.LastTickAt);
            diagnosticsLog.Record("оболочка запущена");
        }

        WorkDay = new WorkDayViewModel(
            session.Engine,
            _clock,
            timers: _timers,
            navigation: this,
            onStateChanged: OnStateChanged,
            reminderStatus: _reminderStatus,
            platform: _platform,
            log: log);

        if (_notifications is not null)
        {
            _notifications.OnOpenRequested = () => OpenRestScreen(userInitiated: true);
        }

        if (_desktop is not null)
        {
            _desktop.OnOpenRequested = () => OpenRestScreen(userInitiated: false);
        }

        SyncKeepScreenOn();
        _strictTicker.Recompute();

        if (_notifications is not null)
        {
            _ = AskPermissionsAsync();
        }
    }

    public WorkDayViewModel WorkDay { get; }

    public WorkDayEngine Engine => _session.Engine;

    public bool WindowHoldSupported { get; }

    public bool HasRest => Rest is not null;

    public bool HasSettings => Settings is not null;

    public bool HasDiagnostics => Diagnostics is not null;

    /// <summary>Экран отдыха — верхний слой: перекрывает настройки, диагностику и рабочий день.</summary>
    public bool ShowRest => Rest is not null;

    /// <summary>Диагностика перекрывает настройки, но уступает экрану отдыха.</summary>
    public bool ShowDiagnostics => Rest is null && Diagnostics is not null;

    /// <summary>Настройки перекрывают рабочий день, пока поверх них нет диагностики или отдыха.</summary>
    public bool ShowSettings =>
        Rest is null && Diagnostics is null && Settings is not null;

    /// <summary>Рабочий день виден, только когда не открыт ни один экран поверх него.</summary>
    public bool ShowWorkDay =>
        Rest is null && Diagnostics is null && Settings is null;

    public bool IsRestScreenOpen => _openRestScreens > 0;

    public WorkDaySession Session => _session;

    public Task OpenRestScreenFromWorkDayAsync(WorkDaySnapshot snapshot)
    {
        _openRestScreens++;
        _strictTicker.MarkCurrentOfferHandled();
        _restOpenedFromWorkDay = true;
        Rest = CreateRest(WindowHoldSupported && snapshot.Settings.StrictModeActive);
        return Task.CompletedTask;
    }

    public Task OpenSettingsScreenAsync()
    {
        Settings = new SettingsViewModel(
            _session.Engine,
            _clock,
            _transfer,
            onStateChanged: OnStateChanged,
            onClose: CloseSettingsScreen,
            reminderStatus: _reminderStatus,
            desktop: _desktopPreferences,
            diagnostics: _diagnosticsController,
            openDiagnostics: OpenDiagnosticsAsync,
            log: _log);
        return Task.CompletedTask;
    }

    /// <summary>Нажатие на напоминание или тик открывает экран отдыха.</summary>
    public void OpenRestScreen(bool userInitiated = false)
    {
        var snapshot = _session.Engine.Snapshot(_clock.Now());
        if (snapshot.Phase is not (WorkDayPhase.RestOffered or WorkDayPhase.Resting))
        {
            return;
        }

        if (userInitiated)
        {
            if (_desktop is not null)
            {
                _ = _desktop.MarkUserOpenedAsync();
            }

            _ = _windowActivator?.ActivateAppWindowAsync();
        }

        if (IsRestScreenOpen)
        {
            return;
        }

        _strictTicker.MarkOfferHandled(snapshot);
        if (!userInitiated)
        {
            _ = _windowActivator?.ActivateAppWindowAsync();
        }

        _openRestScreens++;
        _restOpenedFromWorkDay = false;
        Rest = CreateRest(WindowHoldSupported && snapshot.Settings.StrictModeActive);
    }

    public void CloseRestScreen()
    {
        var rest = Rest;
        if (rest is null)
        {
            return;
        }

        Rest = null;
        rest.Dispose();
        var fromWorkDay = _restOpenedFromWorkDay;
        _restOpenedFromWorkDay = false;
        if (fromWorkDay)
        {
            WorkDay.Refresh();
        }

        if (_openRestScreens > 0)
        {
            _openRestScreens--;
        }

        SyncKeepScreenOn();
    }

    /// <summary>
    /// Оболочка платформы запущена (трей, проверка хоста, отключение
    /// недоступных настроек на Linux): пересчитать тикер и экран.
    /// </summary>
    public void OnDesktopStarted()
    {
        WorkDay.Refresh();
        _strictTicker.Recompute();
    }

    public void CloseSettingsScreen()
    {
        if (Settings is null)
        {
            return;
        }

        Settings = null;
        WorkDay.Refresh();
        _ = WorkDay.LoadReminderStatusAsync();
    }

    public Task OpenDiagnosticsAsync()
    {
        if (_diagnosticsController is null)
        {
            return Task.CompletedTask;
        }

        Diagnostics = new DiagnosticsViewModel(
            _diagnosticsController,
            _clipboard,
            onClose: CloseDiagnostics);
        return Task.CompletedTask;
    }

    public void CloseDiagnostics()
    {
        if (Diagnostics is null)
        {
            return;
        }

        Diagnostics = null;
        if (Settings is not null)
        {
            _ = Settings.RefreshPermissionsAsync();
        }
    }

    public async Task OnAppHiddenAsync()
    {
        WorkDay.OnAppHidden();
        Rest?.OnAppHidden();
        await _session.SaveAsync().ConfigureAwait(true);
        _diagnosticsLog?.Record("приложение скрыто");
    }

    public async Task OnAppPausedAsync()
    {
        WorkDay.OnAppHidden();
        Rest?.OnAppHidden();
        await _session.SaveAsync().ConfigureAwait(true);
        _diagnosticsLog?.Record("приложение на паузе");
    }

    public async Task OnAppResumedAsync()
    {
        WorkDay.OnAppResumed();
        Rest?.OnAppResumed();
        await ReplanIfPrecisionChangedAsync().ConfigureAwait(true);
        _strictTicker.Recompute();
        // Возобновлённые экраны уже тикнули часы на now — здесь чистое чтение.
        await _backgroundService
            .SyncAsync(_session.Engine.PeekSnapshot(_clock.Now()), force: true)
            .ConfigureAwait(true);
        _diagnosticsLog?.Record("возврат в приложение");
    }

    public void Dispose()
    {
        _strictTicker.Dispose();
        _ = _keepScreenOn.ReleaseAsync();
        _ = _backgroundService.ReleaseAsync();
        if (_notifications is not null)
        {
            _notifications.OnOpenRequested = null;
        }

        if (_desktop is not null)
        {
            _desktop.OnOpenRequested = null;
        }

        Rest?.Dispose();
        Rest = null;
        WorkDay.Dispose();
    }

    private RestViewModel CreateRest(bool hold) =>
        new(
            _session.Engine,
            _clock,
            timers: _timers,
            onStateChanged: OnStateChanged,
            hold: hold,
            onCloseRequested: CloseRestScreen);

    private void OnStateChanged()
    {
        _ = _session.SaveAsync();
        if (_trayMenu is not null)
        {
            _ = _trayMenu.RefreshAsync();
        }

        _strictTicker.Recompute();
    }

    private void SyncKeepScreenOn(WorkDaySnapshot? snapshot = null)
    {
        // Вызывающие пути уже тикнули часы на now — здесь чистое чтение.
        var current = snapshot ?? _session.Engine.PeekSnapshot(_clock.Now());
        _ = _keepScreenOn.SyncAsync(current);
    }

    private void ShowNativeOffer(WorkDaySnapshot snapshot, WorkDayEvent offer)
    {
        var notifications = _notifications;
        var kind = snapshot.RestKind;
        if (notifications is null || kind is null)
        {
            return;
        }

        var duration = snapshot.RestDuration ?? offer.PlannedDuration ?? TimeSpan.FromMinutes(3);
        _ = notifications.ShowOfferAsync(new RestReminder(
            offer.At,
            kind.Value,
            duration,
            snapshot.Settings.SoundEnabled));
    }

    private async Task ReplanIfPrecisionChangedAsync()
    {
        var notifications = _notifications;
        if (notifications is null)
        {
            return;
        }

        if (!await notifications.PlanPrecisionChangedAsync().ConfigureAwait(true))
        {
            return;
        }

        _session.Engine.ReplanReminders(_clock.Now());
    }

    private async Task AskPermissionsAsync()
    {
        var notifications = _notifications;
        if (notifications is null)
        {
            return;
        }

        if (await notifications.LaunchedFromNotificationAsync().ConfigureAwait(true))
        {
            _diagnosticsLog?.Record("приложение открыто из уведомления");
            OpenRestScreen();
        }

        // Настройки не зависят от хода часов — чтение без тика.
        var settings = _session.Engine.PeekSnapshot(_clock.Now()).Settings;
        if (settings.NotificationsEnabled)
        {
            await notifications.RequestPermissionsAsync().ConfigureAwait(true);
            await ReplanIfPrecisionChangedAsync().ConfigureAwait(true);
        }
    }

    partial void OnRestChanged(RestViewModel? value)
    {
        OnPropertyChanged(nameof(HasRest));
        NotifyLayerVisibilityChanged();
    }

    partial void OnSettingsChanged(SettingsViewModel? value)
    {
        OnPropertyChanged(nameof(HasSettings));
        NotifyLayerVisibilityChanged();
    }

    partial void OnDiagnosticsChanged(DiagnosticsViewModel? value)
    {
        OnPropertyChanged(nameof(HasDiagnostics));
        NotifyLayerVisibilityChanged();
    }

    private void NotifyLayerVisibilityChanged()
    {
        OnPropertyChanged(nameof(ShowRest));
        OnPropertyChanged(nameof(ShowDiagnostics));
        OnPropertyChanged(nameof(ShowSettings));
        OnPropertyChanged(nameof(ShowWorkDay));
    }
}
