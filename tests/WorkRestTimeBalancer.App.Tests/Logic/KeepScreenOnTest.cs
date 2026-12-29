using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Strict;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class KeepScreenOnTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private readonly FakeKeepScreenOnPort _port = new();
    private readonly KeepScreenOnController _controller;

    public KeepScreenOnTest()
    {
        _controller = new KeepScreenOnController(_port);
    }

    private static WorkDayEngine StrictEngine() =>
        new(settings: new RhythmSettings { StrictMode = true });

    private WorkDaySnapshot Offer(WorkDayEngine engine)
    {
        engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(25));
        var snapshot = engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        return snapshot;
    }

    private WorkDaySnapshot StartRest(WorkDayEngine engine)
    {
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(_clock.Now()));
        return engine.Snapshot(_clock.Now());
    }

    [Fact]
    public async Task EnablesHoldInStrictOffer()
    {
        var engine = StrictEngine();
        await _controller.SyncAsync(Offer(engine));
        Assert.Equal([true], _port.Calls);
    }

    [Fact]
    public async Task KeepsHoldDuringStrictRest()
    {
        var engine = StrictEngine();
        await _controller.SyncAsync(Offer(engine));
        await _controller.SyncAsync(StartRest(engine));
        Assert.Equal([true], _port.Calls);
    }

    [Fact]
    public async Task ReleasesHoldAfterNaturalRestEnd()
    {
        var engine = StrictEngine();
        await _controller.SyncAsync(Offer(engine));
        await _controller.SyncAsync(StartRest(engine));
        _clock.Advance(TimeSpan.FromMinutes(3));
        var snapshot = engine.Snapshot(_clock.Now());
        await _controller.SyncAsync(snapshot);
        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task ReleasesHoldAfterSkip()
    {
        var engine = StrictEngine();
        await _controller.SyncAsync(Offer(engine));
        Assert.IsType<WorkDayCommandAccepted>(engine.SkipRest(_clock.Now()));
        await _controller.SyncAsync(engine.Snapshot(_clock.Now()));
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task ReleasesHoldAfterWorkDayFinishedDuringOffer()
    {
        var engine = StrictEngine();
        await _controller.SyncAsync(Offer(engine));
        engine.FinishWorkDay(_clock.Now());
        await _controller.SyncAsync(engine.Snapshot(_clock.Now()));
        Assert.Equal([true, false], _port.Calls);
    }

    [Fact]
    public async Task NoHoldWithoutActiveStrictMode()
    {
        var engine = new WorkDayEngine();
        await _controller.SyncAsync(Offer(engine));
        Assert.Equal([false], _port.Calls);
    }

    [Fact]
    public async Task StrictModeDoesNotWorkWithNotificationsDisabled()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings { StrictMode = true, NotificationsEnabled = false });
        await _controller.SyncAsync(Offer(engine));
        Assert.Equal([false], _port.Calls);
    }

    [Fact]
    public async Task RepeatedSyncDoesNotCallPort()
    {
        var engine = StrictEngine();
        var offered = Offer(engine);
        await _controller.SyncAsync(offered);
        await _controller.SyncAsync(offered);
        await _controller.SyncAsync(engine.Snapshot(_clock.Now()));
        Assert.Equal([true], _port.Calls);
    }

    [Fact]
    public async Task PortErrorDoesNotThrowOrBreakRest()
    {
        _port.Failure = new PlatformException("unavailable");
        var engine = StrictEngine();
        await _controller.SyncAsync(Offer(engine));
        Assert.Equal([true], _port.Calls);
        _port.Failure = null;
        var resting = StartRest(engine);
        await _controller.SyncAsync(resting);
        Assert.Equal(WorkDayPhase.Resting, resting.Phase);
        Assert.Equal([true], _port.Calls);
    }

    [Fact]
    public async Task ReleaseRemovesHoldOnce()
    {
        var engine = StrictEngine();
        await _controller.SyncAsync(Offer(engine));
        await _controller.ReleaseAsync();
        await _controller.ReleaseAsync();
        Assert.Equal([true, false], _port.Calls);
    }
}
