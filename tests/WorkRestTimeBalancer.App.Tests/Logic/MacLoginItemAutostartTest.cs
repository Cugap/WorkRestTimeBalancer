using WorkRestTimeBalancer.App.Desktop;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class MacLoginItemAutostartTest : IDisposable
{
    private readonly string _tempDir;

    public MacLoginItemAutostartTest()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "wrb-macos-autostart-" + Guid.NewGuid().ToString("N"));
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

    [Fact]
    public async Task EnableCreatesPlistWithExpectedContent()
    {
        var autostart = new MacLoginItemAutostart(
            executable: "/Applications/WorkRestTimeBalancer.app/Contents/MacOS/work_rest_time_balancer",
            directory: PathOf("Library", "LaunchAgents"));

        Assert.False(await autostart.IsEnabledAsync());
        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(await autostart.IsEnabledAsync());

        var file = PathOf("Library", "LaunchAgents", MacLoginItemAutostart.FileName);
        Assert.True(File.Exists(file));
        Assert.Equal(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
            "<plist version=\"1.0\">\n" +
            "<dict>\n" +
            "    <key>Label</key>\n" +
            "    <string>com.cugap.work-rest-time-balancer</string>\n" +
            "    <key>ProgramArguments</key>\n" +
            "    <array>\n" +
            "        <string>/Applications/WorkRestTimeBalancer.app/Contents/MacOS/work_rest_time_balancer</string>\n" +
            "    </array>\n" +
            "    <key>RunAtLoad</key>\n" +
            "    <true/>\n" +
            "</dict>\n" +
            "</plist>\n",
            await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DisableDeletesPlistAndReturnsActualState()
    {
        var autostart = new MacLoginItemAutostart(
            executable: "/Applications/WorkRestTimeBalancer.app/Contents/MacOS/work_rest_time_balancer",
            directory: PathOf("Library", "LaunchAgents"));

        Assert.True(await autostart.SetEnabledAsync(true));
        var file = PathOf("Library", "LaunchAgents", MacLoginItemAutostart.FileName);
        Assert.True(File.Exists(file));

        Assert.True(await autostart.SetEnabledAsync(false));
        Assert.False(File.Exists(file));
        Assert.False(await autostart.IsEnabledAsync());
        Assert.True(await autostart.SetEnabledAsync(false));
    }

    [Fact]
    public async Task DefaultDirectoryIsLibraryLaunchAgentsUnderHome()
    {
        var home = PathOf("home");
        var autostart = new MacLoginItemAutostart(
            executable: "/Applications/WorkRestTimeBalancer.app/Contents/MacOS/work_rest_time_balancer",
            environment: new Dictionary<string, string> { ["HOME"] = home });

        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(await autostart.IsEnabledAsync());
        Assert.True(File.Exists(Path.Combine(home, "Library", "LaunchAgents", MacLoginItemAutostart.FileName)));
    }

    [Fact]
    public async Task WithoutHomeReturnsFalse()
    {
        var autostart = new MacLoginItemAutostart(
            executable: "/Applications/WorkRestTimeBalancer.app/Contents/MacOS/work_rest_time_balancer",
            environment: new Dictionary<string, string>());

        Assert.False(await autostart.IsEnabledAsync());
        Assert.False(await autostart.SetEnabledAsync(true));
        Assert.False(await autostart.SetEnabledAsync(false));
    }

    [Fact]
    public async Task UnwritableDirectoryReturnsFalseAndLeavesSettingDisabled()
    {
        var blocker = PathOf("blocked");
        await File.WriteAllTextAsync(blocker, "not a directory", TestContext.Current.CancellationToken);
        var autostart = new MacLoginItemAutostart(
            executable: "/Applications/WorkRestTimeBalancer.app/Contents/MacOS/work_rest_time_balancer",
            directory: Path.Combine(blocker, "LaunchAgents"));

        Assert.False(await autostart.SetEnabledAsync(true));
        Assert.False(await autostart.IsEnabledAsync());
    }

    [Fact]
    public async Task PathWithSpecialCharactersIsXmlEscaped()
    {
        var autostart = new MacLoginItemAutostart(
            executable: "/Applications/My & <App> \"x\"/Contents/MacOS/work_rest_time_balancer",
            directory: PathOf("Library", "LaunchAgents"));

        Assert.True(await autostart.SetEnabledAsync(true));

        var content = await File.ReadAllTextAsync(
            PathOf("Library", "LaunchAgents", MacLoginItemAutostart.FileName),
            TestContext.Current.CancellationToken);
        Assert.Contains(
            "<string>/Applications/My &amp; &lt;App&gt; &quot;x&quot;/Contents/MacOS/work_rest_time_balancer</string>",
            content);
    }

    [Fact]
    public async Task ReadBackMismatchReportsDisabled()
    {
        var file = PathOf("Library", "LaunchAgents", MacLoginItemAutostart.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(
            file,
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\">\n<dict/>\n</plist>\n",
            TestContext.Current.CancellationToken);

        var autostart = new MacLoginItemAutostart(
            executable: "/Applications/WorkRestTimeBalancer.app/Contents/MacOS/work_rest_time_balancer",
            directory: PathOf("Library", "LaunchAgents"));

        Assert.False(await autostart.IsEnabledAsync());
        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.True(await autostart.IsEnabledAsync());
    }

    [Fact]
    public void DefaultAutostartChoosesMacLoginItemOnMacOs()
    {
        Assert.IsType<MacLoginItemAutostart>(AutostartFactory.DefaultAutostart(PlatformKind.MacOS));
    }
}
