using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.Core;
using WorkRestTimeBalancer.Desktop.Platform;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class MacAppleScriptTest
{
    [Fact]
    public void NotificationScriptBuildsExpectedOascriptArgument()
    {
        var script = MacAppleScript.NotificationScript("Пора отдохнуть", "Короткий отдых · 3 мин");

        Assert.Equal(
            "display notification \"Короткий отдых · 3 мин\" with title \"Пора отдохнуть\"",
            script);
    }

    [Fact]
    public void NotificationScriptEscapesQuotesAndBackslashes()
    {
        var script = MacAppleScript.NotificationScript("a\"b\\c", "x\"y");

        Assert.Equal(
            "display notification \"x\\\"y\" with title \"a\\\"b\\\\c\"",
            script);
    }

    [Fact]
    public void NotificationScriptEscapesNewlines()
    {
        var script = MacAppleScript.NotificationScript("t", "line1\nline2\rline3");

        Assert.Equal(
            "display notification \"line1\\nline2\\rline3\" with title \"t\"",
            script);
    }

    [Fact]
    public void NotificationScriptCannotBreakOutOfAppleString()
    {
        // Злоумышленник пытается закрыть строку и вписать свою команду AppleScript.
        var evil = "x\" with title \"y\" with sound \"z";
        var script = MacAppleScript.NotificationScript(evil, evil);

        // Все кавычки внутри литералов экранированы: остаются только 4 парные
        // ограничительные кавычки (по паре на body и title).
        var unescapedQuotes = 0;
        for (var i = 0; i < script.Length; i++)
        {
            if (script[i] == '"' && (i == 0 || script[i - 1] != '\\'))
            {
                unescapedQuotes++;
            }
        }

        Assert.Equal(4, unescapedQuotes);
    }
}

public sealed class MacOsascriptNotificationPluginTest
{
    private static RestNotificationIntent Intent(bool playSound) =>
        new(
            RestKind.Short,
            "Пора отдохнуть",
            "Короткий отдых · 3 мин",
            new DateTime(2026, 3, 4, 9, 25, 0),
            playSound);

    private static (MacOsascriptNotificationPlugin Plugin, List<(string Program, IReadOnlyList<string> Args)> Commands)
        CreatePlugin(Action<string>? log = null, Func<string, IReadOnlyList<string>, Task>? run = null)
    {
        var commands = new List<(string Program, IReadOnlyList<string> Args)>();
        Func<string, IReadOnlyList<string>, Task> record = (program, args) =>
        {
            commands.Add((program, args));
            return Task.CompletedTask;
        };
        var plugin = new MacOsascriptNotificationPlugin(log: log, run: run ?? record);
        return (plugin, commands);
    }

    [Fact]
    public async Task InitializeReportsReadyWithoutClickSupport()
    {
        var plugin = new MacOsascriptNotificationPlugin();

        var ready = await plugin.InitializeAsync(
            new NotificationInitializationSettings("Открыть"),
            () => { });

        Assert.True(ready);
    }

    [Fact]
    public async Task ShowRunsEscapedOsascriptScript()
    {
        var (plugin, commands) = CreatePlugin();

        await plugin.ShowAsync(1, Intent(playSound: false), null);

        var (program, args) = Assert.Single(commands);
        Assert.Equal("osascript", program);
        Assert.Equal(
            [
                "-e",
                "display notification \"Короткий отдых · 3 мин\" with title \"Пора отдохнуть\"",
            ],
            args);
    }

    [Fact]
    public async Task ShowWithoutSoundRunsNoAfplay()
    {
        var (plugin, commands) = CreatePlugin();

        await plugin.ShowAsync(1, Intent(playSound: false), null);

        Assert.DoesNotContain(commands, command => command.Program == "afplay");
    }

    [Fact]
    public async Task ShowWithSoundPlaysSystemSoundViaAfplay()
    {
        var (plugin, commands) = CreatePlugin();

        await plugin.ShowAsync(1, Intent(playSound: true), null);

        Assert.Equal(["osascript", "afplay"], commands.Select(command => command.Program));
        var afplay = commands.Single(command => command.Program == "afplay");
        Assert.Equal(["/System/Library/Sounds/Glass.aiff"], afplay.Args);
    }

    [Fact]
    public async Task ShowFailureIsLoggedAndSwallowed()
    {
        var logs = new List<string>();
        var (plugin, _) = CreatePlugin(
            log: logs.Add,
            run: (_, _) => Task.FromException(new Exception("osascript unavailable")));

        await plugin.ShowAsync(1, Intent(playSound: false), null);

        Assert.Contains(
            logs,
            message => message.Contains("rest reminders: show failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SoundFailureIsLoggedAndSwallowed()
    {
        var logs = new List<string>();
        var (plugin, _) = CreatePlugin(
            log: logs.Add,
            run: (program, _) => program == "afplay"
                ? Task.FromException(new Exception("afplay unavailable"))
                : Task.CompletedTask);

        await plugin.ShowAsync(1, Intent(playSound: true), null);

        Assert.Contains(
            logs,
            message => message.Contains("rest reminders: sound failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CancelAndCancelAllAreNoOps()
    {
        var (plugin, commands) = CreatePlugin();

        await plugin.CancelAsync(1);
        await plugin.CancelAllAsync();

        Assert.Empty(commands);
    }
}
