using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class StrictModeShellTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private ManualTimerFactory _timers = new();
    private ShellViewModel _shell = null!;
    private ShellHarness _harness = null!;

    private static TimeSpan Seconds(int value) => TimeSpan.FromSeconds(value);
    private static TimeSpan Minutes(int value) => TimeSpan.FromMinutes(value);

    private readonly ManualTimerFactory shellTimers = new();

    private async Task<ShellHarness> OpenShellAsync(
        WorkDayEngine engine,
        ManualTimerFactory? timers = null,
        RestNotifications? notifications = null,
        FakeStrictBackgroundPort? strictBackground = null,
        FakeKeepScreenOnPort? keepScreenOn = null,
        FakeStrictHoldPort? strictHold = null,
        DesktopShell? desktop = null,
        FakeTrayMenu? trayMenu = null,
        WorkDaySession? session = null)
    {
        _timers = timers ?? new ManualTimerFactory();
        _shell = new ShellViewModel(
            session ?? WorkDaySession.InMemory(engine),
            clock: _clock,
            timers: _timers,
            notifications: notifications,
            desktop: desktop,
            strictHold: strictHold,
            keepScreenOn: keepScreenOn,
            strictBackground: strictBackground,
            trayMenu: trayMenu);
        _harness = await ShellHarness.OpenAsync(_shell, _timers);
        return _harness;
    }

    private async Task TapAsync(string key)
    {
        await _harness.TapAsync(key);
        await _harness.PumpAsync();
    }

    [AvaloniaFact]
    public async Task StrictModeEnablesForegroundServiceAndDisablesOnPause()
    {
        var port = new FakeStrictBackgroundPort();
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        using var h = await OpenShellAsync(engine, strictBackground: port);
        await h.PumpAsync();
        await TapAsync("command-start");
        await h.PumpAsync();
        await h.PumpAsync();

        Assert.True(port.Calls[^1]);

        await TapAsync("command-pause");
        await h.PumpAsync();
        await h.PumpAsync();

        Assert.False(port.Calls[^1]);
    }

    [AvaloniaFact]
    public async Task HiddenWindowStrictTickerNoticesOfferSavesRefreshesTrayAndOpensRest()
    {
        var store = new FakeDocumentStore();
        var session = await WorkDaySession.RestoreAsync(store);
        var engine = session.Engine;
        var now = _clock.Now();
        engine.UpdateSettings(now, engine.Snapshot(now).Settings with { StrictMode = true });
        engine.StartWorkDay(now);
        var tray = new FakeTrayMenu();

        using var h = await OpenShellAsync(engine, session: session, trayMenu: tray);
        await h.PumpAsync();
        await h.HideAppAsync();
        await h.PumpAsync();
        var writesBefore = store.Writes;
        var refreshesBefore = tray.Refreshes;

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();

        Assert.Contains(engine.Document().Journal, message => message.Type == WorkDayEventType.RestOffered);
        Assert.True(store.Writes > writesBefore);
        Assert.True(tray.Refreshes > refreshesBefore);

        await h.ShowAppAsync();
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        Assert.NotNull(_shell.Rest);
        Assert.True(h.IsVisible("rest-command-startRest"));
    }

    [AvaloniaFact]
    public async Task EnablingStrictInSettingsStartsTickerAndWorksHidden()
    {
        var engine = new WorkDayEngine();
        using var h = await OpenShellAsync(engine);
        await TapAsync("command-start");

        await TapAsync("open-settings-screen");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await TapAsync("settings-strict-mode");

        Assert.True(engine.Snapshot(_clock.Now()).Settings.StrictModeActive);

        await h.HideAppAsync();
        await h.PumpAsync();
        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();

        Assert.Contains(engine.Document().Journal, message => message.Type == WorkDayEventType.RestOffered);

        await h.ShowAppAsync();
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        Assert.NotNull(_shell.Rest);
    }

    [AvaloniaFact]
    public async Task StrictTickerShowsNewOfferNativelyExactlyOnce()
    {
        var platform = new FakeAndroidRestNotificationPlatform();
        var notifications = new RestNotifications(platform: platform);
        await notifications.InitializeAsync();
        var engine = new WorkDayEngine(
            settings: new RhythmSettings { StrictMode = true },
            reminders: notifications);
        engine.StartWorkDay(_clock.Now());

        using var h = await OpenShellAsync(engine, notifications: notifications);
        await h.PumpAsync();
        await h.HideAppAsync();
        await h.PumpAsync();

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();

        Assert.Single(platform.ShownOffers);
        Assert.Equal(RestNotificationChannels.ShortRest.Id, platform.ShownOffers.Single().ChannelId);

        await h.PumpAsync(Seconds(1));
        Assert.Single(platform.ShownOffers);
    }

    [AvaloniaFact]
    public async Task ScreenOpenedByNotificationNotDuplicatedAndClosedNotReopened()
    {
        var platform = new FakeRestNotificationPlatform();
        var notifications = new RestNotifications(platform: platform);
        await notifications.InitializeAsync();
        var engine = new WorkDayEngine(
            settings: new RhythmSettings { StrictMode = true },
            reminders: notifications);
        engine.StartWorkDay(_clock.Now());
        _clock.Advance(Minutes(25));
        engine.Snapshot(_clock.Now());

        using var h = await OpenShellAsync(engine, notifications: notifications);
        await h.PumpAsync();
        await h.PumpAsync();

        platform.Tap();
        await h.PumpAsync();
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await h.PumpAsync(Seconds(1));
        Assert.NotNull(_shell.Rest);

        await TapAsync("rest-screen-close");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await h.PumpAsync(Seconds(1));
        Assert.Null(_shell.Rest);

        await h.PumpAsync(Seconds(2));
        Assert.Null(_shell.Rest);

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();

        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(_clock.Now()).Phase);
        Assert.Null(_shell.Rest);
    }

    [AvaloniaFact]
    public async Task HiddenTickerSyncsKeepScreenOnOfferRestEnd()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var screenOn = new FakeKeepScreenOnPort();
        using var h = await OpenShellAsync(engine, keepScreenOn: screenOn);
        await TapAsync("command-start");
        await h.HideAppAsync();
        await h.PumpAsync();

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        Assert.True(screenOn.Enabled);

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));
        Assert.Equal(WorkDayEventType.RestStarted, engine.Document().Journal[^1].Type);
        Assert.True(screenOn.Enabled);

        _clock.Advance(Minutes(3));
        await h.PumpAsync(Seconds(1));
        Assert.Equal(WorkDayEventType.RestFinished, engine.Document().Journal[^1].Type);
        Assert.False(screenOn.Enabled);
    }

    [AvaloniaFact]
    public async Task ResumeRecalculatesTickerAfterPhaseChange()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        engine.StartWorkDay(_clock.Now());
        engine.Pause(_clock.Now());
        using var h = await OpenShellAsync(engine);
        await h.PumpAsync();

        await h.HideAppAsync();
        await h.PumpAsync();

        engine.Resume(_clock.Now());
        await h.ShowAppAsync();
        await h.PumpAsync();
        await h.HideAppAsync();
        await h.PumpAsync();

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));

        Assert.Contains(engine.Document().Journal, message => message.Type == WorkDayEventType.RestOffered);
    }

    [AvaloniaFact]
    public async Task WindowsClosedOfferReopensOnRestAndIsHeldImmediately()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var port = new FakeStrictHoldPort();
        using var h = await OpenShellAsync(engine, strictHold: port);
        await TapAsync("command-start");

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();
        Assert.NotNull(_shell.Rest);

        await TapAsync("rest-screen-close");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await h.PumpAsync(Seconds(1));
        Assert.Null(_shell.Rest);

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();

        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(_clock.Now()).Phase);
        Assert.NotNull(_shell.Rest);
        Assert.Equal([true], port.Calls);
        Assert.False(h.IsVisible("rest-screen-close"));
    }

    [AvaloniaFact]
    public async Task LinuxStrictTickerHoldsWindowReopensRestAndReleasesOnFinish()
    {
        var window = new FakeDesktopWindowPort();
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var desktop = new DesktopShell(
            engine,
            _clock,
            autostart: new FakeAutostart(),
            platform: PlatformKind.Linux,
            trayHostProbe: new FakeTrayHostProbe(true),
            window: window);
        using var h = await OpenShellAsync(engine, desktop: desktop);
        await TapAsync("command-start");

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();
        Assert.NotNull(_shell.Rest);

        await TapAsync("rest-screen-close");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await h.PumpAsync(Seconds(1));
        Assert.Null(_shell.Rest);
        Assert.DoesNotContain(window.Calls, call => call.Method == "setStrictHold");

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();
        await h.PumpAsync();

        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(_clock.Now()).Phase);
        Assert.NotNull(_shell.Rest);
        Assert.Single(window.Calls, call => call.Method == "setStrictHold" && Equals(call.Argument, true));
        Assert.False(h.IsVisible("rest-screen-close"));

        await TapAsync("rest-command-finishRest");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));

        Assert.Equal(
            [true, false],
            window.Calls
                .Where(call => call.Method == "setStrictHold")
                .Select(call => call.Argument));
        Assert.Null(_shell.Rest);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(_clock.Now()).Phase);
    }

    [AvaloniaFact]
    public async Task HoldEnablesOnAutoStartAndReleasesWithFinishNow()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var port = new FakeStrictHoldPort();
        using var h = await OpenShellAsync(engine, strictHold: port);
        await TapAsync("command-start");

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();
        Assert.NotNull(_shell.Rest);
        Assert.Empty(port.Calls);

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();

        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(_clock.Now()).Phase);
        Assert.Equal([true], port.Calls);
        Assert.False(h.IsVisible("rest-screen-close"));

        await TapAsync("rest-command-finishRest");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));

        Assert.Equal([true, false], port.Calls);
        Assert.Null(_shell.Rest);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(_clock.Now()).Phase);
    }
}
