using WorkRestTimeBalancer.App.Desktop;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class XdgAutostartTest : IDisposable
{
    private readonly string _tempDir;

    public XdgAutostartTest()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "wrb-xdg-autostart-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private string PathOf(params string[] parts) =>
        string.Join(Path.DirectorySeparatorChar, new[] { _tempDir }.Concat(parts));

    private string AutostartFileUnder(params string[] dirParts) =>
        PathOf(dirParts.Concat([XdgAutostart.FileName]).ToArray());

    [Fact]
    public async Task CreatesAutostartFileWithExpectedContentAndQuotes()
    {
        var autostart = new XdgAutostart(
            executable: "/opt/Work Rest/work_rest_time_balancer",
            environment: new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = _tempDir });

        Assert.False(await autostart.IsEnabledAsync());
        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(await autostart.IsEnabledAsync());

        var file = AutostartFileUnder("autostart");
        Assert.True(File.Exists(file));
        Assert.Equal(
            "[Desktop Entry]\n" +
            "Type=Application\n" +
            "Name=WorkRestTimeBalancer\n" +
            "Exec=\"/opt/Work Rest/work_rest_time_balancer\"\n" +
            "Terminal=false\n" +
            "X-GNOME-Autostart-enabled=true\n",
            await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PathWithSpacesAndSpecialCharactersIsEscaped()
    {
        var autostart = new XdgAutostart(
            executable: "/opt/My \"App\" $HOME/a\\b%c",
            environment: new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = _tempDir });

        Assert.True(await autostart.SetEnabledAsync(true));

        var content = await File.ReadAllTextAsync(
            AutostartFileUnder("autostart"),
            TestContext.Current.CancellationToken);
        Assert.Contains("Exec=\"/opt/My \\\\\"App\\\\\" \\\\$HOME/a\\\\\\\\b%%c\"\n", content);
    }

    [Fact]
    public async Task XdgConfigHomeWinsOverHome()
    {
        var configHome = PathOf("xdg");
        var home = PathOf("home");
        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            environment: new Dictionary<string, string>
            {
                ["XDG_CONFIG_HOME"] = configHome,
                ["HOME"] = home,
            });

        Assert.True(await autostart.SetEnabledAsync(true));

        Assert.True(File.Exists(Path.Combine(configHome, "autostart", XdgAutostart.FileName)));
        Assert.False(File.Exists(Path.Combine(home, ".config", "autostart", XdgAutostart.FileName)));
    }

    [Fact]
    public async Task WithoutXdgConfigHomeWritesToHomeConfig()
    {
        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            environment: new Dictionary<string, string> { ["HOME"] = _tempDir });

        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(await autostart.IsEnabledAsync());
        Assert.True(File.Exists(AutostartFileUnder(".config", "autostart")));
    }

    [Fact]
    public async Task EmptyXdgConfigHomeCountsAsAbsent()
    {
        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            environment: new Dictionary<string, string>
            {
                ["XDG_CONFIG_HOME"] = "",
                ["HOME"] = _tempDir,
            });

        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(File.Exists(AutostartFileUnder(".config", "autostart")));
    }

    [Fact]
    public async Task IsEnabledReflectsExternallyCreatedFile()
    {
        var file = AutostartFileUnder("autostart");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "test", TestContext.Current.CancellationToken);

        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            environment: new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = _tempDir });

        Assert.True(await autostart.IsEnabledAsync());
    }

    [Fact]
    public async Task DisableDeletesFileAndReturnsActualState()
    {
        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            environment: new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = _tempDir });

        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(File.Exists(AutostartFileUnder("autostart")));

        Assert.True(await autostart.SetEnabledAsync(false));
        Assert.False(File.Exists(AutostartFileUnder("autostart")));
        Assert.False(await autostart.IsEnabledAsync());
        Assert.True(await autostart.SetEnabledAsync(false));
    }

    [Fact]
    public async Task WithoutHomeAndXdgConfigHomeReturnsFalse()
    {
        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            environment: new Dictionary<string, string>());

        Assert.False(await autostart.IsEnabledAsync());
        Assert.False(await autostart.SetEnabledAsync(true));
        Assert.False(await autostart.SetEnabledAsync(false));
    }

    [Fact]
    public async Task DirectoryCanBeInjectedDirectly()
    {
        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            directory: PathOf("custom", "autostart"));

        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(File.Exists(PathOf("custom", "autostart", XdgAutostart.FileName)));
    }

    [Fact]
    public async Task ExplicitDirectoryWinsOverEnvironment()
    {
        var autostart = new XdgAutostart(
            executable: "/usr/bin/work_rest_time_balancer",
            environment: new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = PathOf("ignored") },
            directory: PathOf("explicit", "autostart"));

        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(File.Exists(PathOf("explicit", "autostart", XdgAutostart.FileName)));
        Assert.False(File.Exists(PathOf("ignored", "autostart", XdgAutostart.FileName)));
    }
}
