using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class DesktopShellTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private readonly WorkDayEngine _engine = new();
    private readonly ManualTimerFactory _timers = new();

    private async Task<ShellHarness> OpenSettingsAsync(FakeDesktopPreferences? desktop)
    {
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(_engine),
            clock: _clock,
            timers: _timers,
            desktopPreferences: desktop);
        var harness = await ShellHarness.OpenAsync(shell, _timers);
        await harness.TapAsync("open-settings-screen");
        await harness.PumpAsync(TimeSpan.FromMilliseconds(400));
        return harness;
    }

    [AvaloniaFact]
    public async Task WithoutDesktopIntegrationsThereAreNoTrayRows()
    {
        using var h = await OpenSettingsAsync(null);

        Assert.False(h.IsVisible("settings-minimize-to-tray"));
        Assert.False(h.IsVisible("settings-launch-at-startup"));
    }

    [AvaloniaFact]
    public async Task TraySwitchAppliesImmediatelyInCoreAndShell()
    {
        var desktop = new FakeDesktopPreferences();
        using var h = await OpenSettingsAsync(desktop);

        Assert.True(h.IsVisible("settings-minimize-to-tray"));
        Assert.False(_engine.Snapshot(_clock.Now()).Settings.MinimizeToTray);

        await h.TapAsync("settings-minimize-to-tray");

        Assert.True(desktop.CloseToTray);
        Assert.True(_engine.Snapshot(_clock.Now()).Settings.MinimizeToTray);
    }

    [AvaloniaFact]
    public async Task AutostartSwitchAppliesImmediately()
    {
        var desktop = new FakeDesktopPreferences();
        using var h = await OpenSettingsAsync(desktop);

        await h.TapAsync("settings-launch-at-startup");

        Assert.True(desktop.LaunchAtStartup);
        Assert.True(_engine.Snapshot(_clock.Now()).Settings.LaunchAtStartup);
    }

    [AvaloniaFact]
    public async Task SavingFormDoesNotResetTrayAndAutostart()
    {
        var desktop = new FakeDesktopPreferences();
        using var h = await OpenSettingsAsync(desktop);

        await h.TapAsync("settings-launch-at-startup");
        await h.EnterTextAsync("settings-short-rest-interval", "30");
        await h.TapAsync("settings-save");

        var saved = _engine.Snapshot(_clock.Now()).Settings;
        Assert.Equal(TimeSpan.FromMinutes(30), saved.ShortRestInterval);
        Assert.True(saved.LaunchAtStartup);
        Assert.False(saved.MinimizeToTray);
    }

    [AvaloniaFact]
    public async Task SystemRefusalVisibleAndSettingUnchanged()
    {
        var desktop = new FakeDesktopPreferences(accepts: false);
        using var h = await OpenSettingsAsync(desktop);

        await h.TapAsync("settings-launch-at-startup");

        Assert.True(h.IsVisible("settings-desktop-error"));
        Assert.False(_engine.Snapshot(_clock.Now()).Settings.LaunchAtStartup);
    }

    [Fact]
    public void MenuHasExitItemAndItClosesApp()
    {
        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(5));
        var shell = new DesktopShell(_engine, _clock, autostart: new FakeAutostart());

        var items = shell.MenuItems();

        Assert.Equal(
            [DesktopShell.OpenItemKey, DesktopShell.FinishItemKey, DesktopShell.ExitItemKey],
            items.Select(item => item.Key));
        Assert.Equal("Выход", items[^1].Label);
        Assert.Equal("Завершить рабочий день", items[1].Label);
    }

    [Fact]
    public void ExitItemGivesDecisionToShell()
    {
        var shell = new DesktopShell(_engine, _clock, autostart: new FakeAutostart());
        var exits = 0;
        shell.OnExitRequested = () => exits++;

        shell.OnTrayMenuItemClick(new TrayMenuItem(DesktopShell.ExitItemKey, ""));

        Assert.Equal(1, exits);
    }

    [Fact]
    public void FinishWorkDayItemFinishesDay()
    {
        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromHours(1));
        var shell = new DesktopShell(_engine, _clock, autostart: new FakeAutostart());

        shell.OnTrayMenuItemClick(new TrayMenuItem(DesktopShell.FinishItemKey, ""));

        Assert.Equal(WorkDayPhase.Finished, _engine.Snapshot(_clock.Now()).Phase);
    }

    [Fact]
    public void FinishedDayLabelSaysNothingToFinish()
    {
        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(30));
        _engine.FinishWorkDay(_clock.Now());
        var shell = new DesktopShell(_engine, _clock, autostart: new FakeAutostart());

        Assert.Equal("Завершить рабочий день (недоступно)", shell.MenuItems()[1].Label);
    }

    [AvaloniaFact]
    public async Task StateChangeRebuildsTrayMenu()
    {
        var trayMenu = new FakeTrayMenu();
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(_engine),
            clock: _clock,
            timers: _timers,
            trayMenu: trayMenu);
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        Assert.Equal(0, trayMenu.Refreshes);

        await h.TapAsync("command-start");
        var afterStart = trayMenu.Refreshes;
        Assert.True(afterStart > 0);

        await h.TapAsync("command-finish");
        Assert.True(trayMenu.Refreshes > afterStart);
    }
}
