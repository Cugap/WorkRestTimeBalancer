using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Window;

namespace WorkRestTimeBalancer.App.Tests.Support;

public sealed class FakeAutostart : IAutostartPort
{
    private readonly List<string>? _events;

    public FakeAutostart(List<string>? events = null, bool accepts = true)
    {
        _events = events;
        Accepts = accepts;
    }

    public bool Accepts { get; set; }

    public bool Enabled { get; set; }

    public List<bool> Calls { get; } = new();

    public Task<bool> IsEnabledAsync() => Task.FromResult(Enabled);

    public Task<bool> SetEnabledAsync(bool enabled)
    {
        Calls.Add(enabled);
        _events?.Add($"autostart:{(enabled ? "true" : "false")}");
        if (!Accepts)
        {
            return Task.FromResult(false);
        }

        Enabled = enabled;
        return Task.FromResult(true);
    }
}

public sealed class FakeTrayPort : ITrayPort
{
    public FakeTrayPort(List<string>? events = null) => Events = events;

    public List<string>? Events { get; }

    public List<string> Icons { get; } = new();

    public List<string> ToolTips { get; } = new();

    public List<TrayMenu> Menus { get; } = new();

    public int ListenersAdded { get; private set; }

    public int ListenersRemoved { get; private set; }

    public int DestroyCalls { get; private set; }

    public Exception? IconFailure { get; set; }

    public Exception? MenuFailure { get; set; }

    public Task SetIconAsync(string iconPath)
    {
        if (IconFailure is not null)
        {
            throw IconFailure;
        }

        Icons.Add(iconPath);
        Events?.Add($"tray:icon:{iconPath}");
        return Task.CompletedTask;
    }

    public Task SetToolTipAsync(string toolTip)
    {
        ToolTips.Add(toolTip);
        Events?.Add("tray:tooltip");
        return Task.CompletedTask;
    }

    public Task SetContextMenuAsync(TrayMenu menu)
    {
        if (MenuFailure is not null)
        {
            throw MenuFailure;
        }

        Menus.Add(menu);
        Events?.Add("tray:menu");
        return Task.CompletedTask;
    }

    public void AddListener(ITrayListener listener)
    {
        ListenersAdded++;
        Events?.Add("tray:listener");
    }

    public void RemoveListener(ITrayListener listener)
    {
        ListenersRemoved++;
        Events?.Add("tray:removeListener");
    }

    public Task DestroyAsync()
    {
        DestroyCalls++;
        Events?.Add("tray:destroy");
        return Task.CompletedTask;
    }
}

public sealed class FakeTrayHostProbe : ITrayHostProbe
{
    private readonly Func<Task<bool>> _probe;

    public FakeTrayHostProbe(bool result, List<string>? events = null)
    {
        _probe = () =>
        {
            events?.Add("probe");
            return Task.FromResult(result);
        };
    }

    public FakeTrayHostProbe(Func<Task<bool>> probe) => _probe = probe;

    public Task<bool> ProbeAsync() => _probe();
}

public sealed record WindowCall(string Method, object? Argument);

public sealed class FakeDesktopWindowPort : IDesktopWindowPort
{
    private readonly List<string>? _events;

    public FakeDesktopWindowPort(List<string>? events = null) => _events = events;

    public List<WindowCall> Calls { get; } = new();

    public Exception? Failure { get; set; }

    public Task<bool> SetCloseToTrayAsync(bool enabled) =>
        Record("setCloseToTray", enabled);

    public Task<bool> ShowWindowAsync() =>
        Record("showWindow", null);

    public Task<bool> MarkUserOpenedAsync() =>
        Record("markUserOpened", null);

    public Task<bool> SetStrictHoldAsync(bool hold) =>
        Record("setStrictHold", hold);

    private Task<bool> Record(string method, object? argument)
    {
        Calls.Add(new WindowCall(method, argument));
        var argumentText = argument is bool value
            ? (value ? "true" : "false")
            : argument?.ToString() ?? "null";
        _events?.Add($"channel:{method}:{argumentText}");
        if (Failure is not null)
        {
            throw Failure;
        }

        return Task.FromResult(true);
    }
}

public sealed class FakeTrayMenu : ITrayMenuRefresher
{
    public int Refreshes { get; private set; }

    public Task RefreshAsync()
    {
        Refreshes++;
        return Task.CompletedTask;
    }
}

public sealed class FakeDesktopPreferences : IDesktopPreferences
{
    public FakeDesktopPreferences(
        bool supported = true,
        bool accepts = true,
        bool? supportsStrictMode = null,
        bool? trayAvailable = null,
        bool trayNeedsStatusNotifierHost = false,
        bool showsMinimizeToTrayToggle = true,
        bool trayLivesInMenuBar = false)
    {
        IsSupported = supported;
        Accepts = accepts;
        SupportsStrictMode = supportsStrictMode ?? supported;
        TrayAvailable = trayAvailable ?? supported;
        TrayNeedsStatusNotifierHost = trayNeedsStatusNotifierHost;
        ShowsMinimizeToTrayToggle = showsMinimizeToTrayToggle;
        TrayLivesInMenuBar = trayLivesInMenuBar;
    }

    public bool Accepts { get; set; }

    public bool IsSupported { get; }

    public bool SupportsStrictMode { get; }

    public bool StrictModeAvailable =>
        SupportsStrictMode && (!TrayNeedsStatusNotifierHost || TrayAvailable);

    public bool TrayAvailable { get; }

    public bool TrayNeedsStatusNotifierHost { get; }

    public bool ShowsMinimizeToTrayToggle { get; }

    public bool TrayLivesInMenuBar { get; }

    public bool? CloseToTray { get; private set; }

    public bool? LaunchAtStartup { get; private set; }

    public Task<bool> SetCloseToTrayAsync(bool enabled)
    {
        if (!Accepts || !TrayAvailable)
        {
            return Task.FromResult(false);
        }

        CloseToTray = enabled;
        return Task.FromResult(true);
    }

    public Task<bool> SetLaunchAtStartupAsync(bool enabled)
    {
        if (!Accepts)
        {
            return Task.FromResult(false);
        }

        LaunchAtStartup = enabled;
        return Task.FromResult(true);
    }
}

public sealed class FakeReminderStatusSource : IReminderStatusSource
{
    private ReminderStatus _status;

    public FakeReminderStatusSource(ReminderStatus status) => _status = status;

    public ReminderStatus Status => _status;

    public int ExactAlarmRequests { get; private set; }

    public int FullScreenIntentRequests { get; private set; }

    public Task<ReminderStatus> ReadAsync() => Task.FromResult(_status);

    public Task<ReminderStatus> RequestExactAlarmsAsync()
    {
        ExactAlarmRequests++;
        _status = _status with { ExactAlarms = true };
        return Task.FromResult(_status);
    }

    public Task<ReminderStatus> RequestFullScreenIntentAsync()
    {
        FullScreenIntentRequests++;
        _status = _status with { FullScreenIntent = FullScreenIntentPermission.Granted };
        return Task.FromResult(_status);
    }
}

public sealed class FakeWindowActivator : IWindowActivator
{
    public int Activations { get; private set; }

    public Task ActivateAppWindowAsync()
    {
        Activations++;
        return Task.CompletedTask;
    }
}
