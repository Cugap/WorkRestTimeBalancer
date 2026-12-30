using WorkRestTimeBalancer.App.Notifications;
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
        var scripts = new List<string>();
        var plugin = new MacOsascriptNotificationPlugin(
            run: script =>
            {
                scripts.Add(script);
                return Task.CompletedTask;
            });

        await plugin.ShowAsync(1, "Пора отдохнуть", "Короткий отдых · 3 мин", null, null);

        Assert.Equal(
            "display notification \"Короткий отдых · 3 мин\" with title \"Пора отдохнуть\"",
            scripts.Single());
    }

    [Fact]
    public async Task ShowFailureIsLoggedAndSwallowed()
    {
        var logs = new List<string>();
        var plugin = new MacOsascriptNotificationPlugin(
            log: logs.Add,
            run: _ => Task.FromException(new Exception("osascript unavailable")));

        await plugin.ShowAsync(1, "t", "b", null, null);

        Assert.Contains(
            logs,
            message => message.Contains("rest reminders: show failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CancelAndCancelAllAreNoOps()
    {
        var runs = 0;
        var plugin = new MacOsascriptNotificationPlugin(
            run: _ =>
            {
                runs++;
                return Task.CompletedTask;
            });

        await plugin.CancelAsync(1);
        await plugin.CancelAllAsync();

        Assert.Equal(0, runs);
    }
}
