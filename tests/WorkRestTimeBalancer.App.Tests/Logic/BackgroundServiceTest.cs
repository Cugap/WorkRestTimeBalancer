using WorkRestTimeBalancer.App.Strict;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class BackgroundServiceTest
{
    private static DateTime At(int hour, int minute = 0) => new(2026, 3, 4, hour, minute, 0);

    [Fact]
    public void ServiceIsNeededOnlyForActiveDayWithActiveStrictMode()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var start = At(9);
        Assert.False(StrictBackgroundController.ShouldRun(engine.Snapshot(start)));

        engine.StartWorkDay(start);
        Assert.True(StrictBackgroundController.ShouldRun(engine.Snapshot(start)));

        engine.Pause(start);
        Assert.False(StrictBackgroundController.ShouldRun(engine.Snapshot(start)));

        engine.Resume(start);
        Assert.True(StrictBackgroundController.ShouldRun(engine.Snapshot(start)));

        var offered = engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.True(StrictBackgroundController.ShouldRun(offered));

        engine.StartRest(At(9, 25));
        Assert.True(StrictBackgroundController.ShouldRun(engine.Snapshot(At(9, 26))));

        engine.FinishWorkDay(At(9, 30));
        Assert.False(StrictBackgroundController.ShouldRun(engine.Snapshot(At(9, 30))));
    }

    [Fact]
    public void DisabledStrictModeDoesNotStartService()
    {
        var normal = new WorkDayEngine();
        normal.StartWorkDay(At(9));
        Assert.False(StrictBackgroundController.ShouldRun(normal.Snapshot(At(9))));
    }

    [Fact]
    public async Task ControllerEnablesAndDisablesServiceBySnapshot()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var port = new FakeStrictBackgroundPort();
        var controller = new StrictBackgroundController(port);

        await controller.SyncAsync(engine.Snapshot(At(9)));
        Assert.Equal([false], port.Calls);

        engine.StartWorkDay(At(9));
        await controller.SyncAsync(engine.Snapshot(At(9)));
        Assert.Equal([false, true], port.Calls);

        await controller.SyncAsync(engine.Snapshot(At(9, 1)));
        Assert.Equal([false, true], port.Calls);

        engine.Pause(At(9, 2));
        await controller.SyncAsync(engine.Snapshot(At(9, 2)));
        Assert.Equal([false, true, false], port.Calls);

        await controller.ReleaseAsync();
        Assert.Equal([false, true, false], port.Calls);
    }

    [Fact]
    public async Task ForceRepeatsLaunchRefusedFromBackground()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var port = new FakeStrictBackgroundPort { Result = false };
        var controller = new StrictBackgroundController(port);
        engine.StartWorkDay(At(9));

        await controller.SyncAsync(engine.Snapshot(At(9)));
        await controller.SyncAsync(engine.Snapshot(At(9)));
        Assert.Equal([true], port.Calls);

        await controller.SyncAsync(engine.Snapshot(At(9)), force: true);
        Assert.Equal([true, true], port.Calls);
    }

    [Fact]
    public async Task PortErrorDoesNotBreakRest()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var port = new FakeStrictBackgroundPort { Failure = new InvalidOperationException("нет канала") };
        var controller = new StrictBackgroundController(port);
        engine.StartWorkDay(At(9));

        await controller.SyncAsync(engine.Snapshot(At(9)));
        await controller.ReleaseAsync();

        Assert.Equal([true, false], port.Calls);
    }

    [Fact]
    public async Task ControllerReportsDiagnostics()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var messages = new List<string>();
        var controller = new StrictBackgroundController(
            new FakeStrictBackgroundPort(),
            onDiagnostic: messages.Add);
        engine.StartWorkDay(At(9));

        await controller.SyncAsync(engine.Snapshot(At(9)));
        await controller.SyncAsync(engine.Snapshot(At(9, 1)));
        engine.Pause(At(9, 2));
        await controller.SyncAsync(engine.Snapshot(At(9, 2)));

        Assert.Contains("foreground-сервис включён: да", messages);
        Assert.Contains("foreground-сервис выключен: да", messages);
    }
}
