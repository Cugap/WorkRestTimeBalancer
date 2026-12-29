using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

/// <summary>
/// Слои навигации: поверх рабочего дня показывается только один верхний экран,
/// как маршрут Flutter-версии; нижние экраны не просвечивают и не принимают
/// нажатия.
/// </summary>
public sealed class NavigationLayeringTest
{
    private static async Task<(ShellHarness Harness, ShellViewModel Shell, WorkDayEngine Engine, FakeClock Clock)>
        OpenShellAsync()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var engine = new WorkDayEngine();
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(engine),
            clock: clock,
            timers: timers);
        var harness = await ShellHarness.OpenAsync(shell, timers);
        return (harness, shell, engine, clock);
    }

    [AvaloniaFact]
    public async Task SettingsScreenCoversWorkDayAndReturnsToIt()
    {
        var (harness, _, _, _) = await OpenShellAsync();
        using var _ = harness;
        Assert.True(harness.IsVisible("phase-notStarted"));
        Assert.False(harness.IsVisible("settings-work-start"));

        await harness.TapAsync("open-settings-screen");
        Assert.True(harness.IsVisible("settings-work-start"));
        Assert.False(harness.IsVisible("phase-notStarted"));
        Assert.False(harness.IsVisible("open-settings-screen"));
        Assert.False(harness.IsVisible("command-start"));

        await harness.TapAsync("settings-back");
        Assert.True(harness.IsVisible("phase-notStarted"));
        Assert.True(harness.IsVisible("command-start"));
        Assert.False(harness.IsVisible("settings-work-start"));
    }

    [AvaloniaFact]
    public async Task DiagnosticsCoversSettingsAndReturnsToThem()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var engine = new WorkDayEngine();
        var log = new DiagnosticsLog(new FakeDiagnosticsStore(), now: clock.Now);
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(engine),
            clock: clock,
            timers: timers,
            diagnosticsLog: log);
        using var harness = await ShellHarness.OpenAsync(shell, timers);
        await harness.TapAsync("open-settings-screen");
        Assert.True(harness.IsVisible("settings-save"));

        await harness.TapAsync("settings-diagnostics");
        Assert.True(harness.IsVisible("diagnostics-refresh"));
        Assert.False(harness.IsVisible("settings-save"));
        Assert.False(harness.IsVisible("phase-notStarted"));

        await harness.TapAsync("diagnostics-back");
        Assert.True(harness.IsVisible("settings-save"));
        Assert.False(harness.IsVisible("diagnostics-refresh"));
        Assert.NotNull(shell.Settings);
        Assert.Null(shell.Diagnostics);
    }

    [AvaloniaFact]
    public async Task RestScreenCoversWorkDayAndReturnsToIt()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var engine = new WorkDayEngine();
        engine.StartWorkDay(clock.Now());
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(engine),
            clock: clock,
            timers: timers);
        using var harness = await ShellHarness.OpenAsync(shell, timers);
        await harness.PumpAsync();
        Assert.True(harness.IsVisible("command-pause"));

        clock.Advance(TimeSpan.FromMinutes(25));
        await harness.PumpAsync(TimeSpan.FromMinutes(25));
        Assert.True(harness.IsVisible("open-rest-screen"));

        await harness.TapAsync("open-rest-screen");
        Assert.True(harness.IsVisible("rest-screen-kind"));
        Assert.False(harness.IsVisible("phase-restOffered"));
        Assert.False(harness.IsVisible("open-rest-screen"));

        await harness.TapAsync("rest-screen-close");
        Assert.True(harness.IsVisible("phase-restOffered"));
        Assert.False(harness.IsVisible("rest-screen-kind"));
    }

    [AvaloniaFact]
    public async Task RestScreenCoversSettingsAndReturnsToThem()
    {
        var (harness, shell, engine, clock) = await OpenShellAsync();
        using var _ = harness;
        engine.StartWorkDay(clock.Now());
        clock.Advance(TimeSpan.FromMinutes(25));
        await harness.TapAsync("open-settings-screen");
        Assert.True(harness.IsVisible("settings-save"));

        // Напоминание или тик открывает экран отдыха поверх настроек.
        shell.OpenRestScreen(userInitiated: true);
        await harness.PumpAsync();
        Assert.True(harness.IsVisible("rest-screen-kind"));
        Assert.False(harness.IsVisible("settings-save"));

        await harness.TapAsync("rest-screen-close");
        Assert.True(harness.IsVisible("settings-save"));
        Assert.False(harness.IsVisible("rest-screen-kind"));
    }
}
