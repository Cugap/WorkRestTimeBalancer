using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.App.Views;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class SmokeViewTest
{
    [AvaloniaFact]
    public async Task WorkDayViewShowsPhaseAndButtons()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var shell = new ShellViewModel(
            App.Session.WorkDaySession.InMemory(new WorkDayEngine()),
            clock: clock,
            timers: timers);
        using var h = await ShellHarness.OpenAsync(shell, timers);

        Assert.True(h.HasText("Рабочий день"));
        Assert.True(h.HasText("Рабочий день не начат"));
        Assert.True(h.IsVisible("phase-notStarted"));
        Assert.True(h.IsVisible("command-start"));
        Assert.True(h.HasText("Настройки"));

        await h.TapAsync("open-settings-screen");
        Assert.NotNull(shell.Settings);
        Assert.True(h.IsVisible("settings-work-start"));
        Assert.Equal("09:00", h.TextBox("settings-work-start").Text);
    }
}
