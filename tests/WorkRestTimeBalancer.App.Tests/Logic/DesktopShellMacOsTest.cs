using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class DesktopShellMacOsTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private WorkDayEngine _engine = new();
    private readonly List<string> _events = new();
    private readonly FakeDesktopWindowPort _window;
    private readonly List<string> _logs = new();

    public DesktopShellMacOsTest()
    {
        _window = new FakeDesktopWindowPort(_events);
    }

    private DesktopShell BuildShell(
        IAutostartPort? autostart = null,
        ITrayPort? tray = null,
        ITrayHostProbe? trayHostProbe = null,
        Func<Task>? saveSession = null)
    {
        return new DesktopShell(
            _engine,
            _clock,
            autostart: autostart ?? new FakeAutostart(_events),
            platform: PlatformKind.MacOS,
            trayHostProbe: trayHostProbe ?? new FakeTrayHostProbe(false, _events),
            tray: tray ?? new FakeTrayPort(_events),
            saveSession: saveSession,
            window: _window,
            log: _logs.Add);
    }

    private static WorkDayEngine EngineWith(
        bool minimizeToTray = false,
        bool launchAtStartup = false,
        bool strictMode = false) =>
        new(settings: new RhythmSettings
        {
            MinimizeToTray = minimizeToTray,
            LaunchAtStartup = launchAtStartup,
            StrictMode = strictMode,
        });

    [Fact]
    public void MacOsIsSupportedWithoutStrictModeAndTrayHost()
    {
        var macos = BuildShell();

        Assert.True(macos.IsSupported);
        Assert.False(macos.SupportsStrictMode);
        Assert.False(macos.StrictModeAvailable);
        Assert.False(macos.TrayNeedsStatusNotifierHost);
    }

    [Fact]
    public async Task MacOsStartSkipsProbeAndStartsTrayWithPng()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events);
        var probes = 0;
        var shell = BuildShell(
            autostart: autostart,
            tray: tray,
            trayHostProbe: new FakeTrayHostProbe(() => { probes++; return Task.FromResult(false); }));

        await shell.StartAsync();

        Assert.Equal(0, probes);
        Assert.True(shell.TrayAvailable);
        Assert.True(shell.CloseToTray);
        Assert.Equal(["assets/tray_icon.png"], tray.Icons);
        Assert.Equal(["WorkRestTimeBalancer"], tray.ToolTips);
        Assert.Single(tray.Menus);
        Assert.Equal(
            [DesktopShell.OpenItemKey, DesktopShell.FinishItemKey, DesktopShell.ExitItemKey],
            tray.Menus.Single().Items.Select(item => item.Key));
        Assert.Equal(1, tray.ListenersAdded);
        Assert.Equal([true], autostart.Calls);
        Assert.Single(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, true));
    }

    [Fact]
    public async Task MacOsStartForcesCloseToTrayEvenWhenSettingIsOff()
    {
        _engine = EngineWith(minimizeToTray: false);
        var shell = BuildShell(tray: new FakeTrayPort(_events));

        await shell.StartAsync();

        Assert.True(shell.CloseToTray);
        Assert.Contains(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, true));
    }

    [Fact]
    public async Task MacOsStartReconcilesAutostartToDisabledSetting()
    {
        _engine = EngineWith(launchAtStartup: false);
        var autostart = new FakeAutostart(_events);
        var shell = BuildShell(autostart: autostart);

        await shell.StartAsync();

        Assert.Equal([false], autostart.Calls);
    }

    [Fact]
    public async Task MacOsRefreshWithTrayRebuildsMenu()
    {
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray);
        await shell.StartAsync();
        Assert.Single(tray.Menus);

        await shell.RefreshAsync();

        Assert.Equal(2, tray.Menus.Count);
    }

    [Fact]
    public async Task MacOsTrayInitErrorMakesTrayUnavailableAndDisablesCloseInterception()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events) { IconFailure = new InvalidOperationException("icon not found") };
        var shell = BuildShell(autostart: autostart, tray: tray);

        await shell.StartAsync();

        Assert.False(shell.TrayAvailable);
        Assert.False(shell.CloseToTray);
        Assert.Equal(1, tray.DestroyCalls);
        Assert.Equal(
            [true, false],
            _window.Calls.Where(call => call.Method == "setCloseToTray").Select(call => call.Argument));
        Assert.False(await shell.SetCloseToTrayAsync(true));
        Assert.False(shell.CloseToTray);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task MacOsSetCloseToTrayIgnoresDisableBecauseCloseAlwaysHidesWindow()
    {
        var shell = BuildShell();
        await shell.StartAsync();
        _window.Calls.Clear();

        Assert.True(await shell.SetCloseToTrayAsync(true));
        Assert.True(shell.CloseToTray);
        Assert.Equal("setCloseToTray", _window.Calls.Single().Method);
        Assert.Equal(true, _window.Calls.Single().Argument);

        // «По умолчанию» в настройках сбрасывает MinimizeToTray в false и дёргает
        // SetCloseToTrayAsync(false): на macOS это не должно выключать перехват.
        Assert.True(await shell.SetCloseToTrayAsync(false));
        Assert.True(shell.CloseToTray);
        Assert.All(_window.Calls, call => Assert.Equal(true, call.Argument));
    }

    [Fact]
    public async Task MacOsStoredStrictDisabledAtStartAndSavesSession()
    {
        var store = new FakeDocumentStore(
            new PersistedDocument(
                settings: new RhythmSettings
                {
                    StrictMode = true,
                    MinimizeToTray = true,
                    LaunchAtStartup = true,
                },
                journal: Array.Empty<WorkDayEvent>()).ToJsonString());
        var session = await WorkDaySession.RestoreAsync(store);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events);
        var shell = new DesktopShell(
            session.Engine,
            _clock,
            platform: PlatformKind.MacOS,
            autostart: autostart,
            tray: tray,
            trayHostProbe: new FakeTrayHostProbe(false, _events),
            saveSession: session.SaveAsync,
            window: _window,
            log: _logs.Add);

        await shell.StartAsync();

        var saved = session.Engine.Snapshot(_clock.Now()).Settings;
        Assert.False(shell.StrictModeAvailable);
        Assert.False(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.True(saved.MinimizeToTray);
        Assert.True(saved.LaunchAtStartup);
        Assert.Equal(1, store.Writes);
        var persisted = PersistedDocument.FromJsonString(store.Document!);
        Assert.False(persisted.Settings.StrictMode);
        Assert.True(persisted.Settings.MinimizeToTray);
        Assert.True(persisted.Settings.LaunchAtStartup);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task MacOsStoredStrictAloneDisabledAtStartWhileCloseToTrayStaysForced()
    {
        _engine = EngineWith(strictMode: true, minimizeToTray: false);
        var saves = 0;
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(
            tray: tray,
            saveSession: () => { saves++; return Task.CompletedTask; });

        await shell.StartAsync();

        var saved = _engine.Snapshot(_clock.Now()).Settings;
        Assert.False(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.False(saved.MinimizeToTray);
        Assert.True(shell.CloseToTray);
        Assert.Equal(1, saves);
        Assert.Contains(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, true));
    }

    [Fact]
    public async Task MacOsStartWithoutUnavailableSettingsDoesNotSave()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: true);
        var saves = 0;
        var shell = BuildShell(
            tray: new FakeTrayPort(_events),
            saveSession: () => { saves++; return Task.CompletedTask; });

        await shell.StartAsync();

        var saved = _engine.Snapshot(_clock.Now()).Settings;
        Assert.True(saved.MinimizeToTray);
        Assert.Equal(0, saves);
    }

    [Fact]
    public async Task MacOsDisposeRemovesListenerAndDestroysTray()
    {
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray);
        await shell.StartAsync();

        await shell.DisposeAsync();

        Assert.Equal(1, tray.ListenersRemoved);
        Assert.Equal(1, tray.DestroyCalls);
        Assert.False(shell.TrayAvailable);
    }
}
