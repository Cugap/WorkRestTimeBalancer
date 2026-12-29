using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

/// <summary>
/// Переключатель «Сворачивать в трей»: на macOS скрыт (жизнь приложения держат
/// Dock и значок в строке меню), на Windows и Linux остаётся как был.
/// </summary>
public sealed class SettingsTrayToggleTest
{
    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private readonly WorkDayEngine _engine = new();

    private async Task<ShellHarness> OpenSettingsAsync(IDesktopPreferences desktopPreferences)
    {
        var timers = new ManualTimerFactory();
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(_engine),
            clock: _clock,
            timers: timers,
            desktopPreferences: desktopPreferences);
        var harness = await ShellHarness.OpenAsync(shell, timers);
        await harness.TapAsync("open-settings-screen");
        await harness.PumpAsync();
        return harness;
    }

    /// <summary>macOS: трей поднимается сразу, строгий режим недоступен.</summary>
    private static FakeDesktopPreferences MacOsDesktop() =>
        new(
            supportsStrictMode: false,
            trayAvailable: true,
            showsMinimizeToTrayToggle: false);

    [AvaloniaFact]
    public async Task MacOsHidesMinimizeToTrayToggle()
    {
        using var harness = await OpenSettingsAsync(MacOsDesktop());

        Assert.False(harness.IsVisible("settings-minimize-to-tray"));
        Assert.False(harness.HasTextContaining("Сворачивать в трей"));
    }

    [AvaloniaFact]
    public async Task MacOsKeepsOtherDesktopRows()
    {
        using var harness = await OpenSettingsAsync(MacOsDesktop());

        Assert.True(harness.IsVisible("settings-launch-at-startup"));
        Assert.True(harness.IsVisible("settings-strict-mode"));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WindowsAndLinuxKeepMinimizeToTrayToggle(bool trayAvailable)
    {
        var desktop = new FakeDesktopPreferences(
            supportsStrictMode: true,
            trayAvailable: trayAvailable);

        using var harness = await OpenSettingsAsync(desktop);

        Assert.True(harness.IsVisible("settings-minimize-to-tray"));
    }
}
