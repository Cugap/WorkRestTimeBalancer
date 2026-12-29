using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class PersistenceWidgetTest
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0);

    private static async Task TapAsync(ShellHarness harness, string key)
    {
        await harness.TapAsync(key);
        await harness.PumpAsync(TimeSpan.FromMilliseconds(400));
        await harness.PumpAsync(TimeSpan.FromSeconds(1));
    }

    private static async Task<ShellHarness> OpenShellAsync(
        WorkDaySession session,
        FakeClock clock,
        ManualTimerFactory timers)
    {
        var shell = new ShellViewModel(session, clock: clock, timers: timers);
        return await ShellHarness.OpenAsync(shell, timers);
    }

    [AvaloniaFact]
    public async Task ScreenCommandPersistsAndSurvivesRestart()
    {
        var store = new FakeDocumentStore();
        var session = await WorkDaySession.RestoreAsync(store);
        var clock = new FakeClock(At(9));
        var timers = new ManualTimerFactory();
        using var h1 = await OpenShellAsync(session, clock, timers);
        await TapAsync(h1, "command-start");

        Assert.NotNull(store.Document);
        Assert.Contains(WorkDayEvent.Started(At(9)), PersistedDocument.FromJsonString(store.Document!).Journal);

        var restarted = await WorkDaySession.RestoreAsync(store);
        var timers2 = new ManualTimerFactory();
        using var h2 = await OpenShellAsync(restarted, new FakeClock(At(10)), timers2);
        await h2.PumpAsync();

        Assert.True(h2.IsVisible("command-pause"));
        Assert.Equal(WorkDayPhase.RestOffered, restarted.Engine.Snapshot(At(10)).Phase);
    }

    [AvaloniaFact]
    public async Task ChangedSettingsSurviveRestart()
    {
        var store = new FakeDocumentStore();
        var session = await WorkDaySession.RestoreAsync(store);
        var clock = new FakeClock(At(9));
        var timers = new ManualTimerFactory();
        using var h = await OpenShellAsync(session, clock, timers);
        await TapAsync(h, "open-settings-screen");
        await h.EnterTextAsync("settings-short-rest-interval", "30");
        await h.PumpAsync();
        await TapAsync(h, "settings-save");

        Assert.False(h.IsVisible("settings-save"));
        Assert.NotNull(store.Document);

        var restarted = await WorkDaySession.RestoreAsync(store);
        Assert.Equal(
            TimeSpan.FromMinutes(30),
            restarted.Engine.Snapshot(At(9)).Settings.ShortRestInterval);
    }

    [AvaloniaFact]
    public async Task RestStartedBeforeRestartContinuesAfterIt()
    {
        var store = new FakeDocumentStore();
        var clock = new FakeClock(At(9));
        var session = await WorkDaySession.RestoreAsync(store);
        var timers = new ManualTimerFactory();
        using var h = await OpenShellAsync(session, clock, timers);
        await TapAsync(h, "command-start");

        clock.Advance(TimeSpan.FromMinutes(25));
        await h.PumpAsync(TimeSpan.FromSeconds(1));
        await TapAsync(h, "command-startRest");
        Assert.NotNull(store.Document);

        var restarted = await WorkDaySession.RestoreAsync(store);
        var timers2 = new ManualTimerFactory();
        using var h2 = await OpenShellAsync(restarted, new FakeClock(At(9, 26)), timers2);
        await h2.PumpAsync();

        var snapshot = restarted.Engine.Snapshot(At(9, 26));
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(TimeSpan.FromMinutes(2), snapshot.RemainingRest);
    }
}
