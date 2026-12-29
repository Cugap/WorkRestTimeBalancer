using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class KeepScreenOnWidgetTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private readonly FakeKeepScreenOnPort _port = new();
    private ManualTimerFactory _timers = new();
    private ShellViewModel _shell = null!;
    private ShellHarness _harness = null!;

    private async Task<ShellHarness> PumpAppAsync(WorkDayEngine engine)
    {
        _timers = new ManualTimerFactory();
        _shell = new ShellViewModel(
            WorkDaySession.InMemory(engine),
            clock: _clock,
            timers: _timers,
            keepScreenOn: _port);
        _harness = await ShellHarness.OpenAsync(_shell, _timers);
        return _harness;
    }

    private static WorkDayEngine StrictEngine() =>
        new(settings: new RhythmSettings { StrictMode = true });

    private async Task TapCommandAsync(WorkDayCommand command)
    {
        await _harness.TapAsync($"command-{App.Formatting.KeyNames.Name(command)}");
        await _harness.PumpAsync();
    }

    private async Task TapRestCommandAsync(WorkDayCommand command)
    {
        await _harness.TapAsync($"rest-command-{App.Formatting.KeyNames.Name(command)}");
        await _harness.PumpAsync();
    }

    private async Task OfferRestAsync()
    {
        await TapCommandAsync(WorkDayCommand.Start);
        _clock.Advance(TimeSpan.FromMinutes(25));
        await _harness.PumpAsync(TimeSpan.FromSeconds(1));
        await _harness.PumpAsync();
    }

    [AvaloniaFact]
    public async Task HoldEnabledInStrictOfferAndRestAndReleasedAfterRestEnd()
    {
        var engine = StrictEngine();
        using var h = await PumpAppAsync(engine);
        Assert.Equal([false], _port.Calls);

        await OfferRestAsync();
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(_clock.Now()).Phase);
        Assert.True(_port.Enabled);
        var callsAtOffer = _port.Calls.Count;

        _clock.Advance(TimeSpan.FromSeconds(1));
        await h.PumpAsync(TimeSpan.FromSeconds(1));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await h.PumpAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(callsAtOffer, _port.Calls.Count);

        _clock.Advance(TimeSpan.FromSeconds(13));
        await h.PumpAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(_clock.Now()).Phase);
        Assert.Equal(1, _port.EnableCalls);

        _clock.Advance(TimeSpan.FromMinutes(3));
        await h.PumpAsync(TimeSpan.FromSeconds(1));

        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(_clock.Now()).Phase);
        Assert.False(_port.Calls[^1]);
    }

    [AvaloniaFact]
    public async Task SkippingRestReleasesHold()
    {
        var engine = StrictEngine();
        using var h = await PumpAppAsync(engine);
        await OfferRestAsync();
        Assert.True(_port.Enabled);

        await TapRestCommandAsync(WorkDayCommand.SkipRest);

        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(_clock.Now()).Phase);
        Assert.False(_port.Calls[^1]);
    }

    [AvaloniaFact]
    public async Task FinishingWorkDayInOfferReleasesHold()
    {
        var engine = StrictEngine();
        using var h = await PumpAppAsync(engine);
        await OfferRestAsync();
        Assert.True(_port.Enabled);

        await h.TapAsync("rest-screen-close");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        await h.PumpAsync(TimeSpan.FromSeconds(1));
        await TapCommandAsync(WorkDayCommand.Finish);

        Assert.Equal(WorkDayPhase.Finished, engine.Snapshot(_clock.Now()).Phase);
        Assert.False(_port.Calls[^1]);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoHoldWithoutActiveStrictMode(bool notificationsDisabled)
    {
        var settings = notificationsDisabled
            ? new RhythmSettings { StrictMode = true, NotificationsEnabled = false }
            : RhythmSettings.Defaults;
        var engine = new WorkDayEngine(settings: settings);
        using var h = await PumpAppAsync(engine);

        await OfferRestAsync();

        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(_clock.Now()).Phase);
        Assert.Empty(_port.Calls.Where(value => value));
        Assert.False(_port.Calls[^1]);
    }

    [AvaloniaFact]
    public async Task FirstFrameDuringStrictOfferEnablesHold()
    {
        var engine = StrictEngine();
        engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(25));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(_clock.Now()).Phase);

        using var h = await PumpAppAsync(engine);

        Assert.Equal([true], _port.Calls);
    }

    [AvaloniaFact]
    public async Task ReturningToAppRecalculatesHold()
    {
        var engine = StrictEngine();
        using var h = await PumpAppAsync(engine);
        await TapCommandAsync(WorkDayCommand.Start);

        await h.HideAppAsync();
        _clock.Advance(TimeSpan.FromMinutes(25));
        await h.PumpAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(_clock.Now()).Phase);
        Assert.True(_port.Enabled);
        var callsBeforeResume = _port.Calls.Count;

        await h.ShowAppAsync();
        await h.PumpAsync();

        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(_clock.Now()).Phase);
        Assert.True(_port.Enabled);
        Assert.Equal(callsBeforeResume, _port.Calls.Count);
    }

    [AvaloniaFact]
    public async Task PlatformErrorDoesNotBreakRestOrThrow()
    {
        _port.Failure = new PlatformException("unavailable");
        var engine = StrictEngine();
        using var h = await PumpAppAsync(engine);

        await OfferRestAsync();
        Assert.True(_port.Enabled);

        await TapRestCommandAsync(WorkDayCommand.StartRest);
        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(_clock.Now()).Phase);

        await TapRestCommandAsync(WorkDayCommand.FinishRest);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(_clock.Now()).Phase);
    }

    [AvaloniaFact]
    public async Task DisposingShellReleasesHold()
    {
        var engine = StrictEngine();
        using var h = await PumpAppAsync(engine);
        await OfferRestAsync();
        Assert.True(_port.Enabled);

        _shell.Dispose();
        await h.PumpAsync();

        Assert.False(_port.Calls[^1]);
    }
}
