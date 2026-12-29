using WorkRestTimeBalancer.App.Timing;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class StrictModeTickerTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private WorkDayEngine _engine = new(settings: new RhythmSettings { StrictMode = true });
    private readonly ManualTimerFactory _timers = new();

    private StrictModeTicker BuildTicker(
        Action? onStateChanged = null,
        Action? onOpenRestScreen = null,
        Func<bool>? isRestScreenOpen = null,
        FakeStrictHoldPort? holdPort = null,
        bool holdsWindow = false,
        Action<string>? onDiagnostic = null)
    {
        return new StrictModeTicker(
            _engine,
            _clock,
            timers: _timers,
            onStateChanged: onStateChanged,
            onOpenRestScreen: onOpenRestScreen,
            isRestScreenOpen: isRestScreenOpen,
            holdPort: holdPort,
            holdsWindow: holdsWindow,
            onDiagnostic: onDiagnostic);
    }

    private void Pump(int seconds) => _timers.Advance(TimeSpan.FromSeconds(seconds));

    [Fact]
    public void TicksOnlyWhileStrictModeActiveAndDayActive()
    {
        var ticker = BuildTicker();

        ticker.Recompute();
        Assert.False(ticker.IsTicking);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        Assert.True(ticker.IsTicking);

        _engine.Pause(_clock.Now());
        ticker.Recompute();
        Assert.False(ticker.IsTicking);

        _engine.Resume(_clock.Now());
        ticker.Recompute();
        Assert.True(ticker.IsTicking);

        _engine.FinishWorkDay(_clock.Now());
        ticker.Recompute();
        Assert.False(ticker.IsTicking);

        ticker.Dispose();
        Assert.False(ticker.IsTicking);
    }

    [Fact]
    public void TickNoticesOfferReportsEventsAndOpensScreenOnce()
    {
        var stateChanges = 0;
        var opens = 0;
        var ticker = BuildTicker(
            onStateChanged: () => stateChanges++,
            onOpenRestScreen: () => opens++);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);

        Assert.Equal(1, opens);
        Assert.True(stateChanges >= 1);
        Assert.Equal(WorkDayEventType.RestOffered, _engine.Document().Journal[^1].Type);

        Pump(3);
        Assert.Equal(1, opens);
        ticker.Dispose();
    }

    [Fact]
    public void ScreenOpenedByNotificationIsNotDuplicatedAndClosedOfferIsNotReopened()
    {
        var opens = 0;
        var screenOpen = false;
        var ticker = BuildTicker(
            onOpenRestScreen: () =>
            {
                opens++;
                screenOpen = true;
            },
            isRestScreenOpen: () => screenOpen);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromMinutes(25));
        _engine.Snapshot(_clock.Now());
        screenOpen = true;
        Pump(2);

        Assert.Equal(0, opens);

        screenOpen = false;
        Pump(2);
        Assert.Equal(0, opens);

        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal(WorkDayEventType.RestStarted, _engine.Document().Journal[^1].Type);
        Assert.Equal(0, opens);
        ticker.Dispose();
    }

    [Fact]
    public void NewOfferAfterPostponeReopensScreen()
    {
        var opens = 0;
        var screenOpen = false;
        var ticker = BuildTicker(
            onOpenRestScreen: () =>
            {
                opens++;
                screenOpen = true;
            },
            isRestScreenOpen: () => screenOpen);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        Assert.Equal(1, opens);

        screenOpen = false;
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(_clock.Now()));
        Pump(1);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Pump(1);

        Assert.Equal(2, opens);
        ticker.Dispose();
    }

    [Fact]
    public void HoldEnabledOnStrictRestAndReleasedOnFinish()
    {
        var port = new FakeStrictHoldPort();
        var screenOpen = false;
        var ticker = BuildTicker(
            holdPort: port,
            holdsWindow: true,
            onOpenRestScreen: () => screenOpen = true,
            isRestScreenOpen: () => screenOpen);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);

        Assert.True(screenOpen);
        Assert.Empty(port.Calls);

        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal(WorkDayEventType.RestStarted, _engine.Document().Journal[^1].Type);
        Assert.Equal([true], port.Calls);

        _engine.FinishRest(_clock.Now());
        Pump(1);
        Assert.Equal([true, false], port.Calls);
        ticker.Dispose();
    }

    [Fact]
    public void ClosedOfferScreenReopensOnRestStartWhenWindowHeld()
    {
        var port = new FakeStrictHoldPort();
        var opens = 0;
        var screenOpen = false;
        var ticker = BuildTicker(
            holdPort: port,
            holdsWindow: true,
            onOpenRestScreen: () =>
            {
                opens++;
                screenOpen = true;
            },
            isRestScreenOpen: () => screenOpen);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        Assert.Equal(1, opens);

        screenOpen = false;
        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);

        Assert.Equal(WorkDayEventType.RestStarted, _engine.Document().Journal[^1].Type);
        Assert.Equal(2, opens);
        Assert.Equal([true], port.Calls);
        ticker.Dispose();
    }

    [Fact]
    public void DisablingStrictModeDuringRestReleasesHoldAndStopsTicker()
    {
        var port = new FakeStrictHoldPort();
        var screenOpen = true;
        var ticker = BuildTicker(
            holdPort: port,
            holdsWindow: true,
            onOpenRestScreen: () => screenOpen = true,
            isRestScreenOpen: () => screenOpen);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal([true], port.Calls);

        var settings = _engine.Snapshot(_clock.Now()).Settings;
        _engine.UpdateSettings(_clock.Now(), settings with { StrictMode = false });
        Pump(1);

        Assert.Equal([true, false], port.Calls);
        Assert.False(ticker.IsTicking);
        ticker.Dispose();
    }

    [Fact]
    public void FinishingDayDuringRestReleasesHoldAndStopsTicker()
    {
        var port = new FakeStrictHoldPort();
        var screenOpen = true;
        var ticker = BuildTicker(
            holdPort: port,
            holdsWindow: true,
            onOpenRestScreen: () => screenOpen = true,
            isRestScreenOpen: () => screenOpen);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromMinutes(25));
        Pump(1);
        _clock.Advance(TimeSpan.FromSeconds(15));
        Pump(1);
        Assert.Equal([true], port.Calls);

        _engine.FinishWorkDay(_clock.Now());
        Pump(1);

        Assert.Equal([true, false], port.Calls);
        Assert.False(ticker.IsTicking);
        ticker.Dispose();
    }

    [Fact]
    public void NoHoldWithoutActiveStrictMode()
    {
        _engine = new WorkDayEngine();
        var port = new FakeStrictHoldPort();
        var screenOpen = false;
        var ticker = BuildTicker(
            holdPort: port,
            holdsWindow: true,
            onOpenRestScreen: () => screenOpen = true,
            isRestScreenOpen: () => screenOpen);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        Assert.False(ticker.IsTicking);

        _clock.Advance(TimeSpan.FromMinutes(25));
        ticker.Recompute();
        _clock.Advance(TimeSpan.FromSeconds(15));
        ticker.Recompute();

        Assert.Equal(WorkDayPhase.RestOffered, _engine.Snapshot(_clock.Now()).Phase);
        Assert.Empty(port.Calls);
        ticker.Dispose();
    }

    [Fact]
    public void DiagnosticSeesTickGap()
    {
        var messages = new List<string>();
        var ticker = BuildTicker(onDiagnostic: messages.Add);

        _engine.StartWorkDay(_clock.Now());
        ticker.Recompute();
        Pump(1);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Pump(1);

        Assert.Contains("тикер не тикал 5 мин", messages);
        ticker.Dispose();
    }

    [Fact]
    public void DisablingActiveStrictModeStopsTicker()
    {
        _engine.StartWorkDay(_clock.Now());
        var ticker = BuildTicker();
        ticker.Recompute();
        Assert.True(ticker.IsTicking);

        var settings = _engine.Snapshot(_clock.Now()).Settings;
        _engine.UpdateSettings(_clock.Now(), settings with { StrictMode = false });
        ticker.Recompute();
        Assert.False(ticker.IsTicking);

        _engine.UpdateSettings(
            _clock.Now(),
            _engine.Snapshot(_clock.Now()).Settings with
            {
                StrictMode = true,
                NotificationsEnabled = false,
            });
        ticker.Recompute();
        Assert.False(ticker.IsTicking);
        ticker.Dispose();
    }
}
