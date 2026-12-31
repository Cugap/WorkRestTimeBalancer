using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Strict;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

/// <summary>
/// Набор модуля строгого отдыха: секундный таймер, удержание окна, удержание
/// экрана и foreground-сервис проверяются через фейки трёх портов.
/// </summary>
public sealed class StrictRestControllerTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private WorkDayEngine _engine = new(settings: new RhythmSettings { StrictMode = true });
    private readonly ManualTimerFactory _timers = new();

    private StrictRestController Build(
        FakeStrictRestHost? host = null,
        IStrictHoldPort? hold = null,
        IKeepScreenOnPort? keepScreenOn = null,
        IStrictBackgroundPort? background = null,
        Action<string>? onDiagnostic = null,
        Action<string>? log = null) =>
        new(_engine, _clock, host ?? new FakeStrictRestHost(),
            timers: _timers, hold: hold, keepScreenOn: keepScreenOn,
            background: background, onDiagnostic: onDiagnostic, log: log);

    private void Pump(int seconds) => _timers.Advance(TimeSpan.FromSeconds(seconds));

    private WorkDaySnapshot Snapshot() => _engine.Snapshot(_clock.Now());

    private WorkDaySnapshot OfferShortRest()
    {
        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(25));
        var offered = Snapshot();
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        return offered;
    }

    private WorkDaySnapshot StartStrictRest()
    {
        OfferShortRest();
        _clock.Advance(TimeSpan.FromSeconds(15));
        var resting = Snapshot();
        Assert.Equal(WorkDayPhase.Resting, resting.Phase);
        Assert.Equal(RestStartCause.Strict, resting.Events[^1].RestStartCause);
        return resting;
    }

    [Fact]
    public void TicksOnlyWhileStrictModeActiveAndDayActive()
    {
        var controller = Build();

        controller.TickAndSync();
        Assert.False(controller.IsRunning);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.True(controller.IsRunning);

        _engine.Pause(_clock.Now());
        controller.TickAndSync();
        Assert.False(controller.IsRunning);

        _engine.Resume(_clock.Now());
        controller.TickAndSync();
        Assert.True(controller.IsRunning);

        _engine.FinishWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.False(controller.IsRunning);

        controller.Dispose();
        Assert.False(controller.IsRunning);
    }

    [Fact]
    public void TickNoticesOfferReportsEventsAndOpensScreenOnce()
    {
        var host = new FakeStrictRestHost();
        var controller = Build(host);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);

        Assert.Equal(1, host.Opens);
        Assert.True(host.StateChanges >= 1);
        Assert.Single(host.Offers);
        Assert.Equal(WorkDayEventType.RestOffered, _engine.Document().Journal[^1].Type);

        Pump(3);
        Assert.Equal(1, host.Opens);
        controller.Dispose();
    }

    [Fact]
    public void ScreenOpenedByNotificationIsNotDuplicatedAndClosedOfferIsNotReopened()
    {
        var host = new FakeStrictRestHost();
        var controller = Build(host);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        _engine.Snapshot(_clock.Now());
        host.RestScreenOpen = true;
        Pump(2);

        Assert.Equal(0, host.Opens);

        host.RestScreenOpen = false;
        Pump(2);
        Assert.Equal(0, host.Opens);

        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal(WorkDayEventType.RestStarted, _engine.Document().Journal[^1].Type);
        Assert.Equal(0, host.Opens);
        controller.Dispose();
    }

    [Fact]
    public void NewOfferAfterPostponeReopensScreen()
    {
        var host = new FakeStrictRestHost();
        var controller = Build(host);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        Assert.Equal(1, host.Opens);

        host.RestScreenOpen = false;
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(_clock.Now()));
        Pump(1);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Pump(1);

        Assert.Equal(2, host.Opens);
        controller.Dispose();
    }

    [Fact]
    public void HoldEnabledOnStrictRestAndReleasedOnFinish()
    {
        var port = new FakeStrictHoldPort();
        var host = new FakeStrictRestHost();
        var controller = Build(host, hold: port);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);

        Assert.True(host.RestScreenOpen);
        Assert.Empty(port.Calls);

        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal(WorkDayEventType.RestStarted, _engine.Document().Journal[^1].Type);
        Assert.Equal([true], port.Calls);

        _engine.FinishRest(_clock.Now());
        Pump(1);
        Assert.Equal([true, false], port.Calls);
        controller.Dispose();
    }

    [Fact]
    public void ClosedOfferScreenReopensOnRestStartWhenWindowHeld()
    {
        var port = new FakeStrictHoldPort();
        var host = new FakeStrictRestHost();
        var controller = Build(host, hold: port);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        Assert.Equal(1, host.Opens);

        host.RestScreenOpen = false;
        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);

        Assert.Equal(WorkDayEventType.RestStarted, _engine.Document().Journal[^1].Type);
        Assert.Equal(2, host.Opens);
        Assert.Equal([true], port.Calls);
        controller.Dispose();
    }

    [Fact]
    public void DisablingStrictModeDuringRestReleasesHoldAndStopsTicker()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal([true], port.Calls);

        var settings = _engine.Snapshot(_clock.Now()).Settings;
        _engine.UpdateSettings(_clock.Now(), settings with { StrictMode = false });
        Pump(1);

        Assert.Equal([true, false], port.Calls);
        Assert.False(controller.IsRunning);
        controller.Dispose();
    }

    [Fact]
    public void FinishingDayDuringRestReleasesHoldAndStopsTicker()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal([true], port.Calls);

        _engine.FinishWorkDay(_clock.Now());
        Pump(1);

        Assert.Equal([true, false], port.Calls);
        Assert.False(controller.IsRunning);
        controller.Dispose();
    }

    [Fact]
    public void NoHoldWithoutActiveStrictMode()
    {
        _engine = new WorkDayEngine();
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.False(controller.IsRunning);

        _clock.Advance(TimeSpan.FromMinutes(25));
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromSeconds(15));
        controller.TickAndSync();

        Assert.Equal(WorkDayPhase.RestOffered, _engine.Snapshot(_clock.Now()).Phase);
        Assert.Empty(port.Calls);
        controller.Dispose();
    }

    [Fact]
    public void OfferDoesNotHoldRestDoes()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.Empty(port.Calls);

        _clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(WorkDayPhase.Resting, Snapshot().Phase);
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public void LongStrictRestAlsoHoldsWindow()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings
            {
                StrictMode = true,
                ShortRestInterval = TimeSpan.FromHours(12),
                LongRestInterval = TimeSpan.FromMinutes(90),
            });
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(90));
        var offered = Snapshot();
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);

        _clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(WorkDayPhase.Resting, Snapshot().Phase);
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public void RepeatedSyncDoesNotRepeatPortCall()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        StartStrictRest();
        controller.TickAndSync();
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromSeconds(1));
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public void EarlyRestFinishReleasesHold()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        StartStrictRest();
        controller.TickAndSync();
        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishRest(_clock.Now()));
        Assert.Equal(WorkDayPhase.Running, Snapshot().Phase);
        controller.TickAndSync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void NaturalRestEndReleasesHold()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        StartStrictRest();
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(WorkDayPhase.Running, Snapshot().Phase);
        controller.TickAndSync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void FinishDayDuringRestReleasesHold()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        StartStrictRest();
        controller.TickAndSync();
        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishWorkDay(_clock.Now()));
        Assert.Equal(WorkDayPhase.Finished, Snapshot().Phase);
        controller.TickAndSync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void DisablingStrictModeDuringRestReleasesHoldWithoutEndingRest()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        StartStrictRest();
        controller.TickAndSync();
        var settings = Snapshot().Settings;
        Assert.IsType<WorkDayCommandAccepted>(
            _engine.UpdateSettings(_clock.Now(), settings with { StrictMode = false }));
        var after = Snapshot();
        Assert.Equal(WorkDayPhase.Resting, after.Phase);
        Assert.False(after.Settings.StrictModeActive);
        controller.TickAndSync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public async Task ReleaseIsIdempotent()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        StartStrictRest();
        controller.TickAndSync();
        await controller.ReleaseAsync();
        await controller.ReleaseAsync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public async Task ReleaseWithoutHoldSendsNothing()
    {
        var port = new FakeStrictHoldPort();
        var controller = Build(hold: port);

        await controller.ReleaseAsync();
        Assert.Empty(port.Calls);
    }

    [Fact]
    public void PortErrorIsLoggedAndDoesNotBreakRest()
    {
        var logs = new List<string>();
        var port = new FakeStrictHoldPort { Failure = new PlatformException("unavailable") };
        var controller = Build(hold: port, log: logs.Add);

        StartStrictRest();
        controller.TickAndSync();
        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(_clock.Now()).Phase);
        Assert.Single(logs);
        Assert.Contains("strict hold", logs[0]);
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public async Task DesktopShellImplementsHoldPortAndSurvivesMissingChannel()
    {
        var shell = new DesktopShell(_engine, _clock, autostart: new FakeAutostart());
        Assert.IsAssignableFrom<IStrictHoldPort>(shell);
        await shell.SetHoldAsync(true);
        await shell.SetHoldAsync(false);
    }

    [Fact]
    public void LinuxDesktopShellHoldsWindowThroughSetStrictHold()
    {
        var window = new FakeDesktopWindowPort();
        var shell = new DesktopShell(
            _engine,
            _clock,
            autostart: new FakeAutostart(),
            platform: PlatformKind.Linux,
            window: window);
        var controller = Build(hold: shell);

        StartStrictRest();
        controller.TickAndSync();
        Assert.True((bool)window.Calls.Single(call => call.Method == "setStrictHold").Argument!);

        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishRest(_clock.Now()));
        controller.TickAndSync();
        Assert.Equal(
            [true, false],
            window.Calls.Where(call => call.Method == "setStrictHold").Select(call => call.Argument));
    }

    [Fact]
    public void EnablesHoldInStrictOffer()
    {
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public void KeepsHoldDuringStrictRest()
    {
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(_clock.Now()));
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public void ReleasesHoldAfterNaturalRestEnd()
    {
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(_clock.Now()));
        controller.TickAndSync();
        _clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(WorkDayPhase.Running, Snapshot().Phase);
        controller.TickAndSync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void ReleasesHoldAfterSkip()
    {
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.IsType<WorkDayCommandAccepted>(_engine.SkipRest(_clock.Now()));
        controller.TickAndSync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void ReleasesHoldAfterWorkDayFinishedDuringOffer()
    {
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        _engine.FinishWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void NoKeepScreenOnWithoutActiveStrictMode()
    {
        _engine = new WorkDayEngine();
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.Equal([false], port.Calls);
    }

    [Fact]
    public void StrictModeDoesNotWorkWithNotificationsDisabled()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings { StrictMode = true, NotificationsEnabled = false });
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.Equal([false], port.Calls);
    }

    [Fact]
    public void RepeatedKeepScreenOnSyncDoesNotCallPort()
    {
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        controller.TickAndSync();
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public void KeepScreenOnPortErrorDoesNotThrowOrBreakRest()
    {
        var port = new FakeKeepScreenOnPort { Failure = new PlatformException("unavailable") };
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);
        port.Failure = null;
        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(_clock.Now()));
        controller.TickAndSync();
        Assert.Equal(WorkDayPhase.Resting, Snapshot().Phase);
        Assert.Equal([true], port.Calls);
    }

    [Fact]
    public async Task KeepScreenOnReleaseRemovesHoldOnce()
    {
        var port = new FakeKeepScreenOnPort();
        var controller = Build(keepScreenOn: port);

        OfferShortRest();
        controller.TickAndSync();
        await controller.ReleaseAsync();
        await controller.ReleaseAsync();
        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void ServiceIsNeededOnlyForActiveDayWithActiveStrictMode()
    {
        var port = new FakeStrictBackgroundPort();
        var controller = Build(background: port);

        controller.TickAndSync();
        Assert.Equal([false], port.Calls);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([false, true], port.Calls);

        _engine.Pause(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([false, true, false], port.Calls);

        _engine.Resume(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([false, true, false, true], port.Calls);

        _clock.Advance(TimeSpan.FromMinutes(25));
        controller.TickAndSync();
        Assert.Equal(WorkDayPhase.RestOffered, Snapshot().Phase);
        Assert.Equal([false, true, false, true], port.Calls);

        _clock.Advance(TimeSpan.FromSeconds(15));
        controller.TickAndSync();
        Assert.Equal(WorkDayPhase.Resting, Snapshot().Phase);
        Assert.Equal([false, true, false, true], port.Calls);

        _engine.FinishWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([false, true, false, true, false], port.Calls);
    }

    [Fact]
    public void DisabledStrictModeDoesNotStartService()
    {
        _engine = new WorkDayEngine();
        var port = new FakeStrictBackgroundPort();
        var controller = Build(background: port);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([false], port.Calls);
    }

    [Fact]
    public async Task BackgroundServiceFollowsSnapshot()
    {
        var port = new FakeStrictBackgroundPort();
        var controller = Build(background: port);

        controller.TickAndSync();
        Assert.Equal([false], port.Calls);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([false, true], port.Calls);

        controller.TickAndSync();
        Assert.Equal([false, true], port.Calls);

        _engine.Pause(_clock.Now());
        controller.TickAndSync();
        Assert.Equal([false, true, false], port.Calls);

        await controller.ReleaseAsync();
        Assert.Equal([false, true, false], port.Calls);
    }

    [Fact]
    public async Task ForceRepeatsLaunchRefusedFromBackground()
    {
        var port = new FakeStrictBackgroundPort { Result = false };
        var controller = Build(background: port);
        _engine.StartWorkDay(_clock.Now());

        controller.TickAndSync();
        controller.TickAndSync();
        Assert.Equal([true], port.Calls);

        await controller.SyncPortsAsync(forceBackground: true);
        Assert.Equal([true, true], port.Calls);
    }

    [Fact]
    public async Task BackgroundPortErrorDoesNotBreakRest()
    {
        var port = new FakeStrictBackgroundPort
        {
            Failure = new InvalidOperationException("нет канала"),
        };
        var controller = Build(background: port);
        _engine.StartWorkDay(_clock.Now());

        controller.TickAndSync();
        await controller.ReleaseAsync();

        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public void BackgroundServiceReportsDiagnostics()
    {
        var messages = new List<string>();
        var controller = Build(background: new FakeStrictBackgroundPort(), onDiagnostic: messages.Add);
        _engine.StartWorkDay(_clock.Now());

        controller.TickAndSync();
        controller.TickAndSync();
        _engine.Pause(_clock.Now());
        controller.TickAndSync();

        Assert.Contains("foreground-сервис включён: да", messages);
        Assert.Contains("foreground-сервис выключен: да", messages);
    }

    [Fact]
    public void DiagnosticSeesTickGap()
    {
        var messages = new List<string>();
        var controller = new StrictRestController(
            _engine,
            _clock,
            new FakeStrictRestHost(),
            timers: _timers,
            onDiagnostic: messages.Add);

        _engine.StartWorkDay(_clock.Now());
        controller.TickAndSync();
        Pump(1);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Pump(1);

        Assert.Contains("тикер не тикал 5 мин", messages);
        controller.Dispose();
    }

    [Fact]
    public void DisablingActiveStrictModeStopsTicker()
    {
        _engine.StartWorkDay(_clock.Now());
        var controller = Build();
        controller.TickAndSync();
        Assert.True(controller.IsRunning);

        var settings = _engine.Snapshot(_clock.Now()).Settings;
        _engine.UpdateSettings(_clock.Now(), settings with { StrictMode = false });
        controller.TickAndSync();
        Assert.False(controller.IsRunning);

        _engine.UpdateSettings(
            _clock.Now(),
            _engine.Snapshot(_clock.Now()).Settings with
            {
                StrictMode = true,
                NotificationsEnabled = false,
            });
        controller.TickAndSync();
        Assert.False(controller.IsRunning);
        controller.Dispose();
    }

    /// <summary>Оболочка: записывает вызовы модуля и держит экран отдыха.</summary>
    private sealed class FakeStrictRestHost : IStrictRestHost
    {
        public List<string> Calls { get; } = [];

        public List<(WorkDaySnapshot Snapshot, WorkDayEvent Offer)> Offers { get; } = [];

        public bool RestScreenOpen { get; set; }

        public int Opens => Calls.Count(call => call == "open");

        public int StateChanges => Calls.Count(call => call == "state");

        public bool IsRestScreenOpen => RestScreenOpen;

        public void OpenRestScreen()
        {
            Calls.Add("open");
            RestScreenOpen = true;
        }

        public void OnStateChanged() => Calls.Add("state");

        public void ShowOffer(WorkDaySnapshot snapshot, WorkDayEvent offer) =>
            Offers.Add((snapshot, offer));
    }
}
