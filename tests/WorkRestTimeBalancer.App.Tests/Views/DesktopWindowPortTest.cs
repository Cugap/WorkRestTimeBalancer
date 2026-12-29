using Avalonia.Controls;
using AvaloniaWindow = Avalonia.Controls.Window;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.Desktop.Platform;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class DesktopWindowPortTest
{
    private static AvaloniaWindow NewWindow()
    {
        var window = new AvaloniaWindow
        {
            Width = 640,
            Height = 480,
            WindowDecorations = WindowDecorations.Full,
            CanResize = true,
            Topmost = false,
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public async Task CloseToTrayInterceptsCloseAndHidesWindow()
    {
        var window = NewWindow();
        using var port = new DesktopWindowPort(PlatformKind.Other);
        port.Attach(window);
        await port.SetCloseToTrayAsync(true);

        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.False(window.IsVisible);
        Assert.True(port.UserOpened == false);
    }

    [AvaloniaFact]
    public async Task NormalCloseIsAllowedAndInvokesCleanup()
    {
        var window = NewWindow();
        using var port = new DesktopWindowPort(PlatformKind.Other);
        port.Attach(window);
        var cleaned = 0;
        port.OnNormalClose = () => cleaned++;
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.True(closed);
        Assert.Equal(1, cleaned);
    }

    [AvaloniaFact]
    public async Task StrictHoldInterceptsCloseAndRestoresWindowState()
    {
        var window = NewWindow();
        using var port = new DesktopWindowPort(PlatformKind.Other);
        port.Attach(window);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        await port.SetStrictHoldAsync(true);
        Dispatcher.UIThread.RunJobs();

        Assert.True(port.HoldActive);
        Assert.True(window.Topmost);
        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
        Assert.False(window.CanResize);

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(closed);

        await port.SetStrictHoldAsync(false);
        Dispatcher.UIThread.RunJobs();

        Assert.False(port.HoldActive);
        Assert.False(window.Topmost);
        Assert.Equal(WindowDecorations.Full, window.WindowDecorations);
        Assert.True(window.CanResize);
        Assert.False(closed);
    }

    [AvaloniaFact]
    public async Task WindowHiddenInTrayBeforeHoldReturnsToTrayAfterHold()
    {
        var window = NewWindow();
        using var port = new DesktopWindowPort(PlatformKind.Other);
        port.Attach(window);
        await port.SetCloseToTrayAsync(true);
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible);

        await port.SetStrictHoldAsync(true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsVisible);

        await port.SetStrictHoldAsync(false);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible);
    }

    [AvaloniaFact]
    public async Task UserOpenedDuringHoldKeepsWindowVisibleAfterHold()
    {
        var window = NewWindow();
        using var port = new DesktopWindowPort(PlatformKind.Other);
        port.Attach(window);
        await port.SetCloseToTrayAsync(true);
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible);

        await port.SetStrictHoldAsync(true);
        Dispatcher.UIThread.RunJobs();
        await port.MarkUserOpenedAsync();
        await port.SetStrictHoldAsync(false);
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.IsVisible);
        Assert.True(port.UserOpened);
    }

    [AvaloniaFact]
    public async Task MinimizeToTrayHidesWindowWhenCloseToTrayEnabled()
    {
        var window = NewWindow();
        using var port = new DesktopWindowPort(PlatformKind.Other);
        port.Attach(window);
        await port.SetCloseToTrayAsync(true);

        window.WindowState = WindowState.Minimized;
        Dispatcher.UIThread.RunJobs();

        Assert.False(window.IsVisible);

        await port.ShowWindowAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsVisible);
    }

    [AvaloniaFact]
    public async Task WindowLifecycleCallbacksFireForHiddenAndResumed()
    {
        var window = NewWindow();
        using var port = new DesktopWindowPort(PlatformKind.Other);
        port.Attach(window);
        var hidden = 0;
        var resumed = 0;
        port.OnAppHidden = () => hidden++;
        port.OnAppResumed = () => resumed++;
        await port.SetCloseToTrayAsync(true);

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, hidden);
        Assert.Equal(0, resumed);

        await port.ShowWindowAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, resumed);
    }

    [AvaloniaFact]
    public async Task TrayIconPortWithoutIconThrowsErrorsForShell()
    {
        var tray = new TrayIconPort();
        await Assert.ThrowsAsync<InvalidOperationException>(() => tray.SetToolTipAsync("tooltip"));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => tray.SetContextMenuAsync(new TrayMenu([])));
        await tray.DestroyAsync();
    }
}
