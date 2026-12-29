using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.Window;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class WindowActivationTest
{
    [Fact]
    public async Task OnLinuxActivatesThroughShowWindow()
    {
        var port = new FakeDesktopWindowPort();
        var activator = new DesktopWindowActivator(PlatformKind.Linux, port);

        await activator.ActivateAppWindowAsync();

        Assert.Single(port.Calls);
        Assert.Equal("showWindow", port.Calls[0].Method);
        Assert.Null(port.Calls[0].Argument);
    }

    [Fact]
    public async Task ShowWindowErrorIsOnlyLogged()
    {
        var port = new FakeDesktopWindowPort
        {
            Failure = new PlatformException("cannot show window", code: "unavailable"),
        };
        var logs = new List<string>();
        var activator = new DesktopWindowActivator(PlatformKind.Linux, port, logs.Add);

        await activator.ActivateAppWindowAsync();

        Assert.Single(port.Calls);
        Assert.NotEmpty(logs);
    }

    [Fact]
    public async Task MissingChannelDoesNotCrash()
    {
        var port = new FakeDesktopWindowPort { Failure = new MissingPluginException() };
        var logs = new List<string>();
        var activator = new DesktopWindowActivator(PlatformKind.Linux, port, logs.Add);

        await activator.ActivateAppWindowAsync();

        Assert.NotEmpty(logs);
    }

    [Fact]
    public async Task OnMacOsActivatesThroughShowWindow()
    {
        var port = new FakeDesktopWindowPort();
        var activator = new DesktopWindowActivator(PlatformKind.MacOS, port);

        await activator.ActivateAppWindowAsync();

        Assert.Single(port.Calls);
        Assert.Equal("showWindow", port.Calls[0].Method);
        Assert.Null(port.Calls[0].Argument);
    }

    [Fact]
    public async Task OnAndroidDoesNothing()
    {
        var port = new FakeDesktopWindowPort();
        var activator = new DesktopWindowActivator(PlatformKind.Android, port);

        await activator.ActivateAppWindowAsync();

        Assert.Empty(port.Calls);
    }
}
