using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

/// <summary>
/// Чистый модуль возможностей платформы: выводимая доступность, согласование
/// настроек с возможностями и платформенный wording.
/// </summary>
public sealed class PlatformCapabilitiesTest
{
    [Fact]
    public void WindowsSupportsStrictModeWithoutTrayHostRequirement()
    {
        var withTray = new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: true);
        var withoutTray = new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: false);

        Assert.True(withTray.IsSupported);
        Assert.True(withTray.SupportsStrictMode);
        Assert.False(withTray.TrayNeedsStatusNotifierHost);
        Assert.True(withTray.StrictModeAvailable);
        Assert.True(withoutTray.StrictModeAvailable);
        Assert.True(withTray.ShowsMinimizeToTrayToggle);
        Assert.False(withTray.TrayLivesInMenuBar);
    }

    [Fact]
    public void LinuxStrictModeNeedsTrayHostAndFollowsProbeResult()
    {
        var withHost = new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: true);
        var withoutHost = new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: false);

        Assert.True(withHost.IsSupported);
        Assert.True(withHost.SupportsStrictMode);
        Assert.True(withHost.TrayNeedsStatusNotifierHost);
        Assert.True(withHost.StrictModeAvailable);
        Assert.False(withoutHost.StrictModeAvailable);
        Assert.True(withoutHost.ShowsMinimizeToTrayToggle);
        Assert.False(withoutHost.TrayLivesInMenuBar);
    }

    [Fact]
    public void MacOsHasNoStrictModeAndTrayLivesInMenuBar()
    {
        var withTray = new PlatformCapabilities(PlatformKind.MacOS, TrayAvailable: true);
        var withoutTray = new PlatformCapabilities(PlatformKind.MacOS, TrayAvailable: false);

        Assert.True(withTray.IsSupported);
        Assert.False(withTray.SupportsStrictMode);
        Assert.False(withTray.TrayNeedsStatusNotifierHost);
        Assert.False(withTray.StrictModeAvailable);
        Assert.False(withoutTray.StrictModeAvailable);
        Assert.False(withTray.ShowsMinimizeToTrayToggle);
        Assert.True(withTray.TrayLivesInMenuBar);
    }

    [Theory]
    [InlineData(PlatformKind.Android)]
    [InlineData(PlatformKind.Other)]
    public void UnsupportedPlatformsHaveNoStrictMode(PlatformKind platform)
    {
        var capabilities = new PlatformCapabilities(platform, TrayAvailable: false);

        Assert.False(capabilities.IsSupported);
        Assert.False(capabilities.SupportsStrictMode);
        Assert.False(capabilities.StrictModeAvailable);
        Assert.False(capabilities.TrayNeedsStatusNotifierHost);
    }

    [Fact]
    public void LinuxWithoutTrayHostTurnsOffStrictAndMinimizeWithWarnings()
    {
        var capabilities = new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: false);
        var desired = RhythmSettings.Defaults with { StrictMode = true, MinimizeToTray = true };

        var result = capabilities.Reconcile(desired);

        Assert.False(result.Settings.StrictMode);
        Assert.False(result.Settings.MinimizeToTray);
        Assert.Equal(2, result.Warnings.Count);
        Assert.Equal(
            "Строгий режим недоступен: нужен хост StatusNotifierItem " +
            "(расширение AppIndicator, например в GNOME), поэтому он выключен",
            result.Warnings[0]);
        Assert.Equal(
            "Трей недоступен: нужен хост StatusNotifierItem " +
            "(расширение AppIndicator, например в GNOME), " +
            "поэтому сворачивание в трей выключено",
            result.Warnings[1]);
    }

    [Fact]
    public void MacTurnsOffStrictAndKeepsMinimizeWithMacWarning()
    {
        var capabilities = new PlatformCapabilities(PlatformKind.MacOS, TrayAvailable: true);
        var desired = RhythmSettings.Defaults with { StrictMode = true, MinimizeToTray = true };

        var result = capabilities.Reconcile(desired);

        Assert.False(result.Settings.StrictMode);
        Assert.True(result.Settings.MinimizeToTray);
        Assert.Equal(
            ["На macOS строгий режим пока недоступен, поэтому он выключен"],
            result.Warnings);
    }

    [Fact]
    public void UnsupportedDesktopExplainsStrictWithoutPlatformNames()
    {
        var capabilities = new PlatformCapabilities(PlatformKind.Other, TrayAvailable: true);
        var desired = RhythmSettings.Defaults with { StrictMode = true };

        var result = capabilities.Reconcile(desired);

        Assert.False(result.Settings.StrictMode);
        Assert.Equal(
            ["Строгий режим на этой платформе пока недоступен, поэтому он выключен"],
            result.Warnings);
    }

    [Fact]
    public void AvailableCapabilitiesKeepDesiredSettingsWithoutWarnings()
    {
        var desired = RhythmSettings.Defaults with { StrictMode = true, MinimizeToTray = true };

        var windows = new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: true).Reconcile(desired);
        Assert.Equal(desired, windows.Settings);
        Assert.Empty(windows.Warnings);

        var linux = new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: true).Reconcile(desired);
        Assert.Equal(desired, linux.Settings);
        Assert.Empty(linux.Warnings);
    }

    [Fact]
    public void SettingsAlreadyOffProduceNoWarnings()
    {
        var capabilities = new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: false);
        var desired = RhythmSettings.Defaults with { StrictMode = false, MinimizeToTray = false };

        var result = capabilities.Reconcile(desired);

        Assert.Equal(desired, result.Settings);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void StrictOffStillWarnsAboutDisabledMinimize()
    {
        var capabilities = new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: false);
        var desired = RhythmSettings.Defaults with { StrictMode = true, MinimizeToTray = true };

        var result = capabilities.Reconcile(desired);

        Assert.True(result.Settings.StrictMode);
        Assert.False(result.Settings.MinimizeToTray);
        Assert.Equal(
            ["Трей недоступен, поэтому сворачивание в трей выключено"],
            result.Warnings);
    }

    [Fact]
    public void StrictModeActiveNeedsAvailabilityModeAndNotifications()
    {
        var windows = new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: true);
        Assert.True(windows.StrictModeActive(strictMode: true, notificationsEnabled: true));
        Assert.False(windows.StrictModeActive(strictMode: true, notificationsEnabled: false));
        Assert.False(windows.StrictModeActive(strictMode: false, notificationsEnabled: true));

        var linuxWithoutHost = new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: false);
        Assert.False(linuxWithoutHost.StrictModeActive(strictMode: true, notificationsEnabled: true));

        var linuxWithHost = new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: true);
        Assert.True(linuxWithHost.StrictModeActive(strictMode: true, notificationsEnabled: true));

        var mac = new PlatformCapabilities(PlatformKind.MacOS, TrayAvailable: true);
        Assert.False(mac.StrictModeActive(strictMode: true, notificationsEnabled: true));
    }

    [Fact]
    public void StrictModeSubtitleExplainsAvailabilityPerPlatform()
    {
        Assert.Equal(
            "Через 15 секунд предложенный отдых начнётся сам: окно выйдет на весь " +
            "экран и удержит внимание в пределах возможностей рабочего окружения; " +
            "на Wayland композитор может не дать удержать окно поверх других",
            new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: true).StrictModeSubtitle);
        Assert.Equal(
            "Через 15 секунд предложенный отдых начнётся сам: " +
            "приложение выйдет на передний план и удержит внимание " +
            "на отдыхе в пределах возможностей системы",
            new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: true).StrictModeSubtitle);
        Assert.Equal(
            "Строгий режим недоступен: нужен хост StatusNotifierItem " +
            "(расширение AppIndicator, например в GNOME)",
            new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: false).StrictModeSubtitle);
        Assert.Equal(
            "На macOS строгий режим пока недоступен",
            new PlatformCapabilities(PlatformKind.MacOS, TrayAvailable: true).StrictModeSubtitle);
        Assert.Equal(
            "Строгий режим на этой платформе пока недоступен",
            new PlatformCapabilities(PlatformKind.Other, TrayAvailable: true).StrictModeSubtitle);
    }

    [Fact]
    public void TraySubtitleFollowsAvailabilityAndStrictInterlock()
    {
        Assert.Equal(
            "Трей недоступен: нужен хост StatusNotifierItem " +
            "(расширение AppIndicator, например в GNOME). " +
            "Пока его нет, окно закрывается как обычно",
            new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: false).TraySubtitle(strictModeActive: false));
        Assert.Equal(
            "Трей недоступен: пока его нет, окно закрывается как обычно",
            new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: false).TraySubtitle(strictModeActive: false));
        Assert.Equal(
            "Строгому режиму нужен запущенный процесс, " +
            "поэтому окно сворачивается в трей. Чтобы " +
            "изменить, выключите строгий режим",
            new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: true).TraySubtitle(strictModeActive: true));
        Assert.Equal(
            "Выключено: крестик закрывает приложение. " +
            "Включено: свёрнутое или закрытое окно прячется в трей, " +
            "ритм и напоминания продолжаются, а значок живёт в области " +
            "уведомлений",
            new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: true).TraySubtitle(strictModeActive: false));
        Assert.Equal(
            "Выключено: крестик закрывает приложение. " +
            "Включено: свёрнутое или закрытое окно " +
            "прячется в трей, ритм и напоминания " +
            "продолжаются, а значок живёт в области " +
            "уведомлений — если его не видно, откройте " +
            "«Показать скрытые значки» на панели задач",
            new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: true).TraySubtitle(strictModeActive: false));
    }

    [Fact]
    public void LaunchAtStartupSubtitleMentionsStrictOnlyWhenItIsAvailable()
    {
        Assert.Equal(
            "Приложение стартует автоматически при входе в систему. Без автозапуска " +
            "после перезагрузки строгий режим не работает, пока приложение не " +
            "запустят вручную",
            new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: true).LaunchAtStartupSubtitle);
        Assert.Equal(
            "Приложение стартует автоматически при входе в Windows. " +
            "Без автозапуска после перезагрузки строгий режим не " +
            "работает, пока приложение не запустят вручную",
            new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: true).LaunchAtStartupSubtitle);
        Assert.Equal(
            "Приложение стартует автоматически при входе в систему. Без автозапуска " +
            "после перезагрузки оно не запустится, пока его не откроют вручную",
            new PlatformCapabilities(PlatformKind.MacOS, TrayAvailable: true).LaunchAtStartupSubtitle);
    }

    [Fact]
    public void TrayFailureReasonNamesStatusNotifierHostOnlyOnLinux()
    {
        Assert.Equal(
            "Трей недоступен: нужен хост StatusNotifierItem " +
            "(расширение AppIndicator, например в GNOME)",
            new PlatformCapabilities(PlatformKind.Linux, TrayAvailable: false).TrayFailureReason);
        Assert.Equal(
            "Система не разрешила свернуть окно в трей",
            new PlatformCapabilities(PlatformKind.Windows, TrayAvailable: false).TrayFailureReason);
    }
}
