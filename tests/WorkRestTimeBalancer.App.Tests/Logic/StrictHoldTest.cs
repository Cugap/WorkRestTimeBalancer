using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class StrictHoldTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private WorkDayEngine _engine = new(settings: new RhythmSettings { StrictMode = true });
    private readonly FakeStrictHoldPort _port = new();
    private readonly StrictHoldController _controller;

    public StrictHoldTest()
    {
        _controller = new StrictHoldController(_port);
    }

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
    public async Task OfferDoesNotHoldRestDoes()
    {
        var offered = OfferShortRest();
        await _controller.SyncAsync(offered);
        Assert.Empty(_port.Calls);

        _clock.Advance(TimeSpan.FromSeconds(15));
        var resting = Snapshot();
        Assert.Equal(WorkDayPhase.Resting, resting.Phase);
        await _controller.SyncAsync(resting);
        Assert.Equal([true], _port.Calls);
    }

    [Fact]
    public async Task LongStrictRestAlsoHoldsWindow()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings
            {
                StrictMode = true,
                ShortRestInterval = TimeSpan.FromHours(12),
                LongRestInterval = TimeSpan.FromMinutes(90),
            });
        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(90));
        var offered = Snapshot();
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);

        _clock.Advance(TimeSpan.FromSeconds(15));
        var resting = Snapshot();
        Assert.Equal(WorkDayPhase.Resting, resting.Phase);
        await _controller.SyncAsync(resting);
        Assert.Equal([true], _port.Calls);
    }

    [Fact]
    public async Task RepeatedSyncDoesNotRepeatPortCall()
    {
        var resting = StartStrictRest();
        await _controller.SyncAsync(resting);
        await _controller.SyncAsync(resting);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await _controller.SyncAsync(Snapshot());
        Assert.Equal([true], _port.Calls);
    }

    [Fact]
    public async Task EarlyRestFinishReleasesHold()
    {
        var resting = StartStrictRest();
        await _controller.SyncAsync(resting);
        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishRest(_clock.Now()));
        var after = Snapshot();
        Assert.Equal(WorkDayPhase.Running, after.Phase);
        await _controller.SyncAsync(after);
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task NaturalRestEndReleasesHold()
    {
        var resting = StartStrictRest();
        await _controller.SyncAsync(resting);
        _clock.Advance(TimeSpan.FromMinutes(3));
        var after = Snapshot();
        Assert.Equal(WorkDayPhase.Running, after.Phase);
        await _controller.SyncAsync(after);
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task FinishDayDuringRestReleasesHold()
    {
        var resting = StartStrictRest();
        await _controller.SyncAsync(resting);
        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishWorkDay(_clock.Now()));
        var finished = Snapshot();
        Assert.Equal(WorkDayPhase.Finished, finished.Phase);
        await _controller.SyncAsync(finished);
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task DisablingStrictModeDuringRestReleasesHoldWithoutEndingRest()
    {
        var resting = StartStrictRest();
        await _controller.SyncAsync(resting);
        var settings = Snapshot().Settings;
        Assert.IsType<WorkDayCommandAccepted>(
            _engine.UpdateSettings(_clock.Now(), settings with { StrictMode = false }));
        var after = Snapshot();
        Assert.Equal(WorkDayPhase.Resting, after.Phase);
        Assert.False(after.Settings.StrictModeActive);
        await _controller.SyncAsync(after);
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task ReleaseIsIdempotent()
    {
        var resting = StartStrictRest();
        await _controller.SyncAsync(resting);
        await _controller.ReleaseAsync();
        await _controller.ReleaseAsync();
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task ReleaseWithoutHoldSendsNothing()
    {
        await _controller.ReleaseAsync();
        Assert.Empty(_port.Calls);
    }

    [Fact]
    public async Task PortErrorIsLoggedAndDoesNotBreakRest()
    {
        var logs = new List<string>();
        var controller = new StrictHoldController(_port, logs.Add);
        _port.Failure = new PlatformException("unavailable");
        var resting = StartStrictRest();
        await controller.SyncAsync(resting);
        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(_clock.Now()).Phase);
        Assert.Single(logs);
        Assert.Contains("strict hold", logs[0]);
        await controller.SyncAsync(_engine.Snapshot(_clock.Now()));
        Assert.Equal([true], _port.Calls);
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
    public async Task LinuxDesktopShellHoldsWindowThroughSetStrictHold()
    {
        var calls = new List<string>();
        var window = new FakeDesktopWindowPort(calls);
        var shell = new DesktopShell(
            _engine,
            _clock,
            autostart: new FakeAutostart(),
            platform: PlatformKind.Linux,
            window: window);
        var controller = new StrictHoldController(shell);

        var resting = StartStrictRest();
        await controller.SyncAsync(resting);
        Assert.True((bool)window.Calls.Single(call => call.Method == "setStrictHold").Argument!);

        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishRest(_clock.Now()));
        await controller.SyncAsync(Snapshot());
        Assert.Equal(
            [true, false],
            window.Calls.Where(call => call.Method == "setStrictHold").Select(call => call.Argument));
    }
}
