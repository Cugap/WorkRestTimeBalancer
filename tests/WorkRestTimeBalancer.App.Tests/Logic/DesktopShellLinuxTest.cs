using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class DesktopShellLinuxTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private WorkDayEngine _engine = new();
    private readonly List<string> _events = new();
    private readonly FakeDesktopWindowPort _window;
    private readonly List<string> _logs = new();

    public DesktopShellLinuxTest()
    {
        _window = new FakeDesktopWindowPort(_events);
    }

    private DesktopShell BuildShell(
        PlatformKind platform = PlatformKind.Linux,
        IAutostartPort? autostart = null,
        ITrayPort? tray = null,
        ITrayHostProbe? trayHostProbe = null,
        Func<Task>? saveSession = null)
    {
        return new DesktopShell(
            _engine,
            _clock,
            autostart: autostart ?? new FakeAutostart(_events),
            platform: platform,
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
    public void PlatformFlagsWindowsAndLinuxSupportedStrictOnBoth()
    {
        var windows = BuildShell(platform: PlatformKind.Windows);
        Assert.True(windows.IsSupported);
        Assert.True(windows.SupportsStrictMode);
        Assert.True(windows.StrictModeAvailable);
        Assert.True(windows.TrayAvailable);
        Assert.False(windows.TrayNeedsStatusNotifierHost);

        var linux = BuildShell(platform: PlatformKind.Linux);
        Assert.True(linux.IsSupported);
        Assert.True(linux.SupportsStrictMode);
        Assert.False(linux.StrictModeAvailable);
        Assert.False(linux.TrayAvailable);
        Assert.True(linux.TrayNeedsStatusNotifierHost);

        var android = BuildShell(platform: PlatformKind.Android);
        Assert.False(android.IsSupported);
        Assert.False(android.SupportsStrictMode);
        Assert.False(android.StrictModeAvailable);
        Assert.False(android.TrayAvailable);
        Assert.False(android.TrayNeedsStatusNotifierHost);
    }

    [Fact]
    public void DefaultPlatformComesFromPlatformContext()
    {
        PlatformContext.Kind = PlatformKind.Linux;
        try
        {
            var shell = new DesktopShell(
                _engine,
                _clock,
                autostart: new FakeAutostart(),
                trayHostProbe: new FakeTrayHostProbe(false),
                tray: new FakeTrayPort(),
                window: _window);
            Assert.True(shell.IsSupported);
            Assert.True(shell.SupportsStrictMode);
        }
        finally
        {
            PlatformContext.Kind = PlatformKind.Other;
        }
    }

    [Fact]
    public async Task TrayPngIconLiesInAssetsAndIsAtLeast64()
    {
        var path = Path.Combine(RepoRoot.Find(), "src", "WorkRestTimeBalancer.App", "Assets", "tray_icon.png");
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        var width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
        var height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
        Assert.True(width >= 64);
        Assert.True(height >= 64);
    }

    [Fact]
    public void DefaultAutostartChoosesXdgOnLinuxAndRegistryOnWindows()
    {
        Assert.IsType<XdgAutostart>(AutostartFactory.DefaultAutostart(PlatformKind.Linux));
        Assert.IsType<RegistryAutostart>(AutostartFactory.DefaultAutostart(PlatformKind.Windows));

        PlatformContext.Kind = PlatformKind.Linux;
        try
        {
            Assert.IsType<XdgAutostart>(AutostartFactory.DefaultAutostart());
        }
        finally
        {
            PlatformContext.Kind = PlatformKind.Other;
        }
    }

    [Fact]
    public void DesktopShellDefaultsToXdgOnLinux()
    {
        var shell = new DesktopShell(
            _engine,
            _clock,
            platform: PlatformKind.Linux,
            tray: new FakeTrayPort(_events),
            window: _window);
        Assert.IsType<XdgAutostart>(shell.Autostart);
    }

    [Fact]
    public void LinuxExitAndFinishMenuItemsWorkLikeWindows()
    {
        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(5));
        var exits = 0;
        var shell = BuildShell(trayHostProbe: new FakeTrayHostProbe(true, _events));
        shell.OnExitRequested = () => exits++;

        shell.OnTrayMenuItemClick(new TrayMenuItem(DesktopShell.ExitItemKey, ""));
        Assert.Equal(1, exits);

        shell.OnTrayMenuItemClick(new TrayMenuItem(DesktopShell.FinishItemKey, ""));
        Assert.Equal(WorkDayPhase.Finished, _engine.Snapshot(_clock.Now()).Phase);
    }

    [Fact]
    public async Task LinuxWithoutTrayHostDisablesStrictAndMinimizeAndSavesSession()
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
            platform: PlatformKind.Linux,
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
        Assert.False(saved.MinimizeToTray);
        Assert.True(saved.LaunchAtStartup);
        Assert.Equal(1, store.Writes);
        var persisted = PersistedDocument.FromJsonString(store.Document!);
        Assert.False(persisted.Settings.StrictMode);
        Assert.False(persisted.Settings.MinimizeToTray);
        Assert.True(persisted.Settings.LaunchAtStartup);
        Assert.Equal([true], autostart.Calls);
        Assert.Empty(tray.Icons);
        Assert.Empty(_window.Calls);
    }

    [Fact]
    public async Task LinuxWithoutTrayHostDisablesMinimizeAtStartAndSavesSession()
    {
        var store = new FakeDocumentStore(
            new PersistedDocument(
                settings: new RhythmSettings
                {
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
            platform: PlatformKind.Linux,
            autostart: autostart,
            tray: tray,
            trayHostProbe: new FakeTrayHostProbe(false, _events),
            saveSession: session.SaveAsync,
            window: _window,
            log: _logs.Add);

        await shell.StartAsync();

        var saved = session.Engine.Snapshot(_clock.Now()).Settings;
        Assert.False(saved.MinimizeToTray);
        Assert.True(saved.LaunchAtStartup);
        Assert.Equal(1, store.Writes);
        var persisted = PersistedDocument.FromJsonString(store.Document!);
        Assert.False(persisted.Settings.MinimizeToTray);
        Assert.True(persisted.Settings.LaunchAtStartup);
        Assert.Empty(tray.Icons);
        Assert.Empty(_window.Calls);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task LinuxWithTrayHostPreservesSettings()
    {
        _engine = EngineWith(strictMode: true, minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events);
        var saves = 0;
        var shell = DesktopShellFor(
            platform: PlatformKind.Linux,
            autostart: autostart,
            tray: tray,
            probe: new FakeTrayHostProbe(true, _events),
            saveSession: () => { saves++; return Task.CompletedTask; });

        await shell.StartAsync();

        var saved = _engine.Snapshot(_clock.Now()).Settings;
        Assert.True(shell.StrictModeAvailable);
        Assert.True(saved.StrictMode);
        Assert.True(saved.MinimizeToTray);
        Assert.Equal(0, saves);
        Assert.True(shell.CloseToTray);
        Assert.Equal(["assets/tray_icon.png"], tray.Icons);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task LinuxWithTrayHostEnablesCloseInterceptionByStrictActiveEvenWithoutMinimize()
    {
        _engine = EngineWith(strictMode: true, minimizeToTray: false);
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray, trayHostProbe: new FakeTrayHostProbe(true, _events));

        await shell.StartAsync();

        var saved = _engine.Snapshot(_clock.Now()).Settings;
        Assert.True(saved.StrictMode);
        Assert.True(saved.StrictModeActive);
        Assert.False(saved.MinimizeToTray);
        Assert.True(shell.CloseToTray);
        var closeCalls = _window.Calls.Where(call => call.Method == "setCloseToTray").ToList();
        Assert.Single(closeCalls);
        Assert.Equal(true, closeCalls[0].Argument);
    }

    [Fact]
    public async Task TrayInitErrorDisablesSavedStrictAndMinimizeAndSavesSession()
    {
        _engine = EngineWith(strictMode: true, minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events) { IconFailure = new InvalidOperationException("icon not found") };
        var saves = 0;
        var shell = DesktopShellFor(
            platform: PlatformKind.Linux,
            autostart: autostart,
            tray: tray,
            probe: new FakeTrayHostProbe(true, _events),
            saveSession: () => { saves++; return Task.CompletedTask; });

        await shell.StartAsync();

        var saved = _engine.Snapshot(_clock.Now()).Settings;
        Assert.False(shell.TrayAvailable);
        Assert.False(shell.StrictModeAvailable);
        Assert.False(saved.StrictMode);
        Assert.False(saved.MinimizeToTray);
        Assert.Equal(1, saves);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task WindowsStartDoesNotTouchStrictAndMinimizeAndDoesNotSave()
    {
        _engine = EngineWith(strictMode: true, minimizeToTray: true, launchAtStartup: true);
        var saves = 0;
        var shell = DesktopShellFor(
            platform: PlatformKind.Windows,
            autostart: new FakeAutostart(_events),
            tray: new FakeTrayPort(_events),
            probe: new FakeTrayHostProbe(false, _events),
            saveSession: () => { saves++; return Task.CompletedTask; });

        await shell.StartAsync();

        var saved = _engine.Snapshot(_clock.Now()).Settings;
        Assert.True(saved.StrictMode);
        Assert.True(saved.MinimizeToTray);
        Assert.Equal(0, saves);
        Assert.True(shell.CloseToTray);
    }

    [Fact]
    public async Task LinuxSetHoldSendsTrueAndFalse()
    {
        var shell = BuildShell(trayHostProbe: new FakeTrayHostProbe(true, _events));
        await shell.StartAsync();
        _window.Calls.Clear();

        await shell.SetHoldAsync(true);
        await shell.SetHoldAsync(false);

        Assert.Equal(["setStrictHold", "setStrictHold"], _window.Calls.Select(call => call.Method));
        Assert.Equal([true, false], _window.Calls.Select(call => call.Argument));
    }

    [Fact]
    public async Task LinuxSetHoldLogsChannelErrorAndDoesNotBreakRest()
    {
        var shell = BuildShell(trayHostProbe: new FakeTrayHostProbe(true, _events));
        await shell.StartAsync();
        _logs.Clear();
        _window.Failure = new PlatformException("unavailable");

        await shell.SetHoldAsync(true);
        await shell.SetHoldAsync(false);

        Assert.Equal(2, _logs.Count);
        Assert.All(_logs, message => Assert.Contains("window channel", message));
    }

    [Fact]
    public async Task LinuxWithoutTrayHostDoesNotStartTrayOrInterceptCloseAndSyncsAutostart()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(
            autostart: autostart,
            tray: tray,
            trayHostProbe: new FakeTrayHostProbe(false, _events));

        await shell.StartAsync();

        Assert.False(shell.TrayAvailable);
        Assert.False(shell.CloseToTray);
        Assert.Empty(tray.Icons);
        Assert.Empty(tray.Menus);
        Assert.Equal(0, tray.ListenersAdded);
        Assert.Empty(_window.Calls);
        Assert.Equal([true], autostart.Calls);
        Assert.Equal("probe", _events[0]);
        Assert.Contains("autostart:true", _events);
        Assert.DoesNotContain(_events, item => item.StartsWith("tray:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LinuxWithoutTrayHostStillDisablesAutostartBySetting()
    {
        _engine = EngineWith(launchAtStartup: false);
        var autostart = new FakeAutostart(_events);
        var shell = BuildShell(
            autostart: autostart,
            trayHostProbe: new FakeTrayHostProbe(false, _events));

        await shell.StartAsync();

        Assert.Equal([false], autostart.Calls);
        Assert.False(autostart.Enabled);
    }

    [Fact]
    public async Task TrayHostCheckErrorCountsAsUnavailable()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(
            autostart: autostart,
            tray: tray,
            trayHostProbe: new FakeTrayHostProbe(() => throw new TimeoutException("dbus timeout")));

        await shell.StartAsync();

        Assert.False(shell.TrayAvailable);
        Assert.False(shell.CloseToTray);
        Assert.Empty(tray.Icons);
        Assert.Empty(_window.Calls);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task LinuxWithTrayHostStartsTrayWithPngAndEnablesCloseBySetting()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: false);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(
            autostart: autostart,
            tray: tray,
            trayHostProbe: new FakeTrayHostProbe(true, _events));

        await shell.StartAsync();

        Assert.True(shell.TrayAvailable);
        Assert.True(shell.CloseToTray);
        Assert.Equal(["assets/tray_icon.png"], tray.Icons);
        Assert.Equal(["WorkRestTimeBalancer"], tray.ToolTips);
        Assert.Single(tray.Menus);
        Assert.Equal(
            [DesktopShell.OpenItemKey, DesktopShell.FinishItemKey, DesktopShell.ExitItemKey],
            tray.Menus.Single().Items.Select(item => item.Key));
        Assert.Equal(1, tray.ListenersAdded);
        Assert.Single(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, true));
        Assert.Equal("probe", _events[0]);
        Assert.True(_events.IndexOf("tray:listener") < _events.IndexOf("channel:setCloseToTray:true"));
        Assert.Contains("tray:icon:assets/tray_icon.png", _events);
        Assert.Contains("tray:menu", _events);
        Assert.Equal([false], autostart.Calls);
    }

    [Fact]
    public async Task LinuxWithTrayHostAndMinimizeOffDoesNotInterceptClose()
    {
        _engine = EngineWith(minimizeToTray: false);
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray, trayHostProbe: new FakeTrayHostProbe(true, _events));

        await shell.StartAsync();

        Assert.True(shell.TrayAvailable);
        Assert.False(shell.CloseToTray);
        Assert.Equal(["assets/tray_icon.png"], tray.Icons);
        Assert.DoesNotContain(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, true));
        Assert.Single(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, false));
    }

    [Fact]
    public async Task TrayInitErrorDoesNotCrashAndKeepsCloseDisabled()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events) { IconFailure = new InvalidOperationException("icon not found") };
        var shell = BuildShell(
            autostart: autostart,
            tray: tray,
            trayHostProbe: new FakeTrayHostProbe(true, _events));

        await shell.StartAsync();

        Assert.False(shell.TrayAvailable);
        Assert.False(shell.CloseToTray);
        Assert.Equal(0, tray.ListenersAdded);
        Assert.Empty(_window.Calls);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task MenuErrorDuringTrayInitKeepsCloseDisabled()
    {
        _engine = EngineWith(minimizeToTray: true);
        var tray = new FakeTrayPort(_events) { MenuFailure = new InvalidOperationException("menu failed") };
        var shell = BuildShell(tray: tray, trayHostProbe: new FakeTrayHostProbe(true, _events));

        await shell.StartAsync();

        Assert.False(shell.TrayAvailable);
        Assert.False(shell.CloseToTray);
        Assert.Equal(0, tray.ListenersAdded);
        Assert.Empty(_window.Calls);
    }

    [Fact]
    public async Task LinuxSetCloseToTrayTrueWithUnavailableTrayReturnsFalse()
    {
        _engine = EngineWith(minimizeToTray: true);
        var shell = BuildShell(trayHostProbe: new FakeTrayHostProbe(false, _events));
        await shell.StartAsync();
        _window.Calls.Clear();
        _events.Clear();

        Assert.False(await shell.SetCloseToTrayAsync(true));
        Assert.False(shell.CloseToTray);
        Assert.DoesNotContain(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, true));
    }

    [Fact]
    public async Task LinuxSetCloseToTrayTrueWithAvailableTrayEnablesInterception()
    {
        _engine = EngineWith();
        var shell = BuildShell(trayHostProbe: new FakeTrayHostProbe(true, _events));
        await shell.StartAsync();
        _window.Calls.Clear();

        Assert.True(await shell.SetCloseToTrayAsync(true));
        Assert.True(shell.CloseToTray);
        Assert.Equal("setCloseToTray", _window.Calls.Single().Method);
        Assert.Equal(true, _window.Calls.Single().Argument);

        Assert.True(await shell.SetCloseToTrayAsync(false));
        Assert.False(shell.CloseToTray);
        Assert.Equal(false, _window.Calls[^1].Argument);
    }

    [Fact]
    public async Task LinuxSetLaunchAtStartupWorksWithoutTray()
    {
        var autostart = new FakeAutostart(_events);
        var shell = BuildShell(
            autostart: autostart,
            trayHostProbe: new FakeTrayHostProbe(false, _events));
        await shell.StartAsync();
        Assert.False(shell.TrayAvailable);

        Assert.True(await shell.SetLaunchAtStartupAsync(true));
        Assert.Equal([false, true], autostart.Calls);
        Assert.True(autostart.Enabled);
    }

    [Fact]
    public async Task LinuxRefreshWithoutTrayIsNoOp()
    {
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray, trayHostProbe: new FakeTrayHostProbe(false, _events));
        await shell.StartAsync();

        await shell.RefreshAsync();

        Assert.Empty(tray.Menus);
    }

    [Fact]
    public async Task LinuxRefreshWithTrayRebuildsMenu()
    {
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray, trayHostProbe: new FakeTrayHostProbe(true, _events));
        await shell.StartAsync();
        Assert.Single(tray.Menus);

        await shell.RefreshAsync();

        Assert.Equal(2, tray.Menus.Count);
    }

    [Fact]
    public async Task LinuxDisposeRemovesListenerAndDestroysTray()
    {
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray, trayHostProbe: new FakeTrayHostProbe(true, _events));
        await shell.StartAsync();

        await shell.DisposeAsync();

        Assert.Equal(1, tray.ListenersRemoved);
        Assert.Equal(1, tray.DestroyCalls);
    }

    [Fact]
    public async Task LinuxDisposeWithoutTrayDoesNotTouchTray()
    {
        var tray = new FakeTrayPort(_events);
        var shell = BuildShell(tray: tray, trayHostProbe: new FakeTrayHostProbe(false, _events));
        await shell.StartAsync();

        await shell.DisposeAsync();

        Assert.Equal(0, tray.ListenersRemoved);
        Assert.Equal(0, tray.DestroyCalls);
    }

    [Fact]
    public async Task WindowsStartSendsCloseToTrayUsesIcoAndSkipsProbe()
    {
        _engine = EngineWith(minimizeToTray: true, launchAtStartup: true);
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events);
        var probes = 0;
        var shell = DesktopShellFor(
            platform: PlatformKind.Windows,
            autostart: autostart,
            tray: tray,
            probe: new FakeTrayHostProbe(() => { probes++; return Task.FromResult(false); }));

        await shell.StartAsync();

        Assert.Equal(0, probes);
        Assert.True(shell.CloseToTray);
        Assert.True(shell.TrayAvailable);
        Assert.Equal(["assets/tray_icon.ico"], tray.Icons);
        Assert.Equal([true], autostart.Calls);
        Assert.Single(
            _window.Calls,
            call => call.Method == "setCloseToTray" && Equals(call.Argument, true));
    }

    [Fact]
    public async Task WindowsTrayInitErrorMakesTrayUnavailableAndDisablesCloseInterception()
    {
        _engine = EngineWith(strictMode: true, minimizeToTray: true, launchAtStartup: true);
        var saves = 0;
        var autostart = new FakeAutostart(_events);
        var tray = new FakeTrayPort(_events) { IconFailure = new InvalidOperationException("icon not found") };
        var shell = DesktopShellFor(
            platform: PlatformKind.Windows,
            autostart: autostart,
            tray: tray,
            probe: new FakeTrayHostProbe(false, _events),
            saveSession: () => { saves++; return Task.CompletedTask; });

        await shell.StartAsync();

        Assert.False(shell.TrayAvailable);
        Assert.True(shell.StrictModeAvailable);
        Assert.False(shell.CloseToTray);
        Assert.Equal(1, tray.DestroyCalls);
        Assert.True(_engine.Snapshot(_clock.Now()).Settings.StrictMode);
        Assert.True(_engine.Snapshot(_clock.Now()).Settings.MinimizeToTray);
        Assert.Equal(0, saves);
        Assert.Equal(
            [true, false],
            _window.Calls.Where(call => call.Method == "setCloseToTray").Select(call => call.Argument));
        Assert.False(await shell.SetCloseToTrayAsync(true));
        Assert.False(shell.CloseToTray);
        Assert.Equal([true], autostart.Calls);
    }

    [Fact]
    public async Task WindowsSetCloseToTrayChannelFailureKeepsPreviousBehaviorWithoutRollback()
    {
        var shell = BuildShell(platform: PlatformKind.Windows);
        await shell.StartAsync();
        _window.Failure = new PlatformException("unavailable");

        Assert.False(await shell.SetCloseToTrayAsync(true));
        Assert.True(shell.CloseToTray);
    }

    [Fact]
    public async Task LinuxSetCloseToTrayChannelFailureRollsBackFlag()
    {
        var shell = BuildShell(trayHostProbe: new FakeTrayHostProbe(true, _events));
        await shell.StartAsync();
        _window.Failure = new PlatformException("unavailable");

        Assert.False(await shell.SetCloseToTrayAsync(true));
        Assert.False(shell.CloseToTray);
    }

    [Fact]
    public void TrayOpenItemOnLinuxShowsHiddenWindow()
    {
        var shell = BuildShell(trayHostProbe: new FakeTrayHostProbe(true, _events));
        var opened = 0;
        shell.OnOpenRequested = () => opened++;

        shell.OnTrayMenuItemClick(new TrayMenuItem(DesktopShell.OpenItemKey, ""));

        Assert.Equal(1, opened);
        Assert.Contains("showWindow", _window.Calls.Select(call => call.Method));
        Assert.Contains("markUserOpened", _window.Calls.Select(call => call.Method));
    }

    [Fact]
    public async Task MarkUserOpenedOnLinuxSendsMethodAndSurvivesChannelErrors()
    {
        var shell = BuildShell();

        await shell.MarkUserOpenedAsync();
        Assert.Single(_window.Calls, call => call.Method == "markUserOpened");

        _window.Failure = new PlatformException("unavailable");
        await shell.MarkUserOpenedAsync();

        _window.Failure = new MissingPluginException();
        await shell.MarkUserOpenedAsync();
    }

    private DesktopShell DesktopShellFor(
        PlatformKind platform,
        IAutostartPort autostart,
        ITrayPort tray,
        ITrayHostProbe probe,
        Func<Task>? saveSession = null) =>
        new(
            _engine,
            _clock,
            autostart: autostart,
            platform: platform,
            trayHostProbe: probe,
            tray: tray,
            saveSession: saveSession,
            window: _window,
            log: _logs.Add);
}
