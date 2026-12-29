using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Tests.Support;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class MacRestNotificationPlatformTest
{
    private static async Task<(FakeMacNotificationPlugin Plugin, FakeClock Clock, ManualTimerFactory Timers, MacRestNotificationPlatform Platform)> CreatePlatformAsync()
    {
        var plugin = new FakeMacNotificationPlugin();
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var platform = new MacRestNotificationPlatform(
            plugin: plugin,
            now: clock.Now,
            timerFactory: timers,
            log: _ => { });
        await platform.InitializeAsync(() => { });
        return (plugin, clock, timers, platform);
    }

    private static async Task SettleAsync() => await Task.Yield();

    private static RestNotificationDetails Details(bool suppressSound = false) =>
        new(Linux: new LinuxNotificationDetails { SuppressSound = suppressSound });

    [Fact]
    public async Task NotificationIsShownOnTimeWithSameData()
    {
        var (plugin, clock, timers, platform) = await CreatePlatformAsync();
        var at = new DateTime(2026, 3, 4, 9, 25, 0);
        const string title = "Пора отдохнуть";
        const string body = "Короткий отдых · 3 мин";
        var details = Details(suppressSound: true);
        const string payload = "rest:offer";

        var result = await platform.ScheduleAsync(41, title, body, at, details, payload);

        Assert.True(result);
        Assert.Equal(at, platform.ScheduledReminders[41]);
        var timer = timers.Timers.Single();
        Assert.Equal(TimeSpan.FromMinutes(25), timer.Duration);
        Assert.True(timer.IsActive);
        Assert.Empty(plugin.Shown);

        clock.Advance(TimeSpan.FromMinutes(25));
        timer.Fire();
        await SettleAsync();

        Assert.Empty(platform.ScheduledReminders);
        var shown = plugin.Shown.Single();
        Assert.Equal(41, shown.Id);
        Assert.Equal(title, shown.Title);
        Assert.Equal(body, shown.Body);
        Assert.Same(details, shown.Details);
        Assert.Equal(payload, shown.Payload);
    }

    [Fact]
    public async Task PastTimeIsNotScheduled()
    {
        var (plugin, clock, timers, platform) = await CreatePlatformAsync();
        clock.Advance(TimeSpan.FromMinutes(50));
        var result = await platform.ScheduleAsync(
            7,
            "Пора отдохнуть",
            "Короткий отдых · 3 мин",
            new DateTime(2026, 3, 4, 9, 50, 0),
            Details(),
            "rest:offer");

        Assert.Null(result);
        Assert.Empty(platform.ScheduledReminders);
        Assert.Empty(timers.Timers);
        Assert.Empty(plugin.Shown);
    }

    [Fact]
    public async Task PastTimeCancelsPreviousTimerOfSameId()
    {
        var (plugin, clock, timers, platform) = await CreatePlatformAsync();
        await platform.ScheduleAsync(
            7,
            "Пора отдохнуть",
            "первое",
            new DateTime(2026, 3, 4, 9, 25, 0),
            Details(),
            "rest:offer");
        clock.Advance(TimeSpan.FromMinutes(30));

        var result = await platform.ScheduleAsync(
            7,
            "Пора отдохнуть",
            "второе",
            new DateTime(2026, 3, 4, 9, 25, 0),
            Details(),
            "rest:offer");

        Assert.Null(result);
        Assert.Empty(platform.ScheduledReminders);
        Assert.False(timers.Timers.Single().IsActive);
        timers.Timers.Single().Fire();
        await SettleAsync();
        Assert.Empty(plugin.Shown);
    }

    [Fact]
    public async Task NotReadyPlatformCancelsPreviousTimerOfSameId()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        await platform.ScheduleAsync(
            9,
            "Пора отдохнуть",
            "первое",
            new DateTime(2026, 3, 4, 9, 25, 0),
            Details(),
            "rest:offer");
        plugin.InitializeFailure = new Exception("osascript unavailable");
        await platform.InitializeAsync(() => { });
        Assert.False(platform.IsReady);

        var result = await platform.ScheduleAsync(
            9,
            "Пора отдохнуть",
            "второе",
            new DateTime(2026, 3, 4, 9, 30, 0),
            Details(),
            "rest:offer");

        Assert.Null(result);
        Assert.Empty(platform.ScheduledReminders);
        Assert.False(timers.Timers.Single().IsActive);
    }

    [Fact]
    public async Task ReschedulingReplacesTimer()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();

        await platform.ScheduleAsync(
            7, "Пора отдохнуть", "первое",
            new DateTime(2026, 3, 4, 9, 25, 0), Details(), "rest:offer");
        await platform.ScheduleAsync(
            7, "Пора отдохнуть", "второе",
            new DateTime(2026, 3, 4, 9, 30, 0), Details(), "rest:offer");

        Assert.Equal(new DateTime(2026, 3, 4, 9, 30, 0), platform.ScheduledReminders[7]);
        Assert.Equal(2, timers.Timers.Count);
        Assert.False(timers.Timers[0].IsActive);
        Assert.True(timers.Timers[1].IsActive);
        Assert.Equal(TimeSpan.FromMinutes(30), timers.Timers[1].Duration);

        timers.Timers[0].Fire();
        await SettleAsync();
        Assert.Empty(plugin.Shown);

        timers.Timers[1].Fire();
        await SettleAsync();
        Assert.Equal("второе", plugin.Shown.Single().Body);
        Assert.Single(plugin.Shown);
        Assert.Empty(platform.ScheduledReminders);
    }

    [Fact]
    public async Task CancelRemovesTimer()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        await platform.ScheduleAsync(
            5, "Пора отдохнуть", "Короткий отдых · 3 мин",
            new DateTime(2026, 3, 4, 9, 25, 0), Details(), "rest:offer");

        await platform.CancelAsync(5);

        Assert.Empty(platform.ScheduledReminders);
        var timer = timers.Timers.Single();
        Assert.False(timer.IsActive);
        timer.Fire();
        await SettleAsync();
        Assert.Empty(plugin.Shown);
    }

    [Fact]
    public async Task CancelAllKeepsTimerWithKeepId()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        foreach (var id in new[] { 1, 2 })
        {
            await platform.ScheduleAsync(
                id,
                "Пора отдохнуть",
                "Короткий отдых · 3 мин",
                new DateTime(2026, 3, 4, 9, id == 1 ? 25 : 30, 0),
                Details(),
                "rest:offer");
        }

        await platform.CancelAllAsync(keepId: 2);

        Assert.Equal([2], platform.ScheduledReminders.Keys);
        Assert.False(timers.Timers[0].IsActive);
        Assert.True(timers.Timers[1].IsActive);
        Assert.Equal(0, plugin.CancelAllCalls);

        timers.Timers[0].Fire();
        await SettleAsync();
        Assert.Empty(plugin.Shown);

        timers.Timers[1].Fire();
        await SettleAsync();
        Assert.Equal(2, plugin.Shown.Single().Id);
    }

    [Fact]
    public async Task ClearPreviousRunCancelsLeftovers()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        await platform.ScheduleAsync(
            1, "Пора отдохнуть", "Короткий отдых · 3 мин",
            new DateTime(2026, 3, 4, 9, 25, 0), Details(), "rest:offer");

        await platform.ClearPreviousRunAsync(keepId: null);

        Assert.Empty(platform.ScheduledReminders);
        Assert.False(timers.Timers.Single().IsActive);
    }

    [Fact]
    public async Task PluginShowErrorsDoNotBreakOtherTimers()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        plugin.ShowFailure = new Exception("osascript failed");
        foreach (var id in new[] { 1, 2 })
        {
            await platform.ScheduleAsync(
                id, "Пора отдохнуть", "Короткий отдых · 3 мин",
                new DateTime(2026, 3, 4, 9, id == 1 ? 25 : 26, 0), Details(), "rest:offer");
        }

        timers.Timers[0].Fire();
        await SettleAsync();
        Assert.Empty(plugin.Shown);
        Assert.Equal([2], platform.ScheduledReminders.Keys);

        plugin.ShowFailure = null;
        timers.Timers[1].Fire();
        await SettleAsync();
        Assert.Equal(2, plugin.Shown.Single().Id);
        Assert.Empty(platform.ScheduledReminders);
    }

    [Fact]
    public async Task PluginCancelAndClearErrorsAreSwallowed()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        await platform.ScheduleAsync(
            8, "Пора отдохнуть", "Короткий отдых · 3 мин",
            new DateTime(2026, 3, 4, 9, 25, 0), Details(), "rest:offer");

        plugin.CancelFailure = new Exception("osascript failed");
        plugin.CancelAllFailure = new Exception("osascript failed");
        await platform.CancelAsync(8);
        await platform.ClearPreviousRunAsync(keepId: null);

        Assert.Equal(1, plugin.CancelAllCalls);
        Assert.Empty(platform.ScheduledReminders);
        Assert.False(timers.Timers.Single().IsActive);
    }

    [Fact]
    public async Task PluginInitializeErrorDoesNotCrashApp()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var plugin = new FakeMacNotificationPlugin
        {
            InitializeFailure = new Exception("osascript unavailable"),
        };
        var platform = new MacRestNotificationPlatform(
            plugin: plugin,
            now: clock.Now,
            timerFactory: timers,
            log: _ => { });

        await platform.InitializeAsync(() => { });

        Assert.False(platform.IsReady);
        var result = await platform.ScheduleAsync(
            1, "Пора отдохнуть", "Короткий отдых · 3 мин",
            new DateTime(2026, 3, 4, 9, 25, 0), Details(), "rest:offer");
        Assert.Null(result);
        Assert.Empty(platform.ScheduledReminders);
        Assert.Empty(timers.Timers);
    }

    [Fact]
    public async Task ClickDoesNotRaiseWindowOnMac()
    {
        var plugin = new FakeMacNotificationPlugin();
        var platform = new MacRestNotificationPlatform(plugin: plugin, log: _ => { });

        Assert.False(await platform.LaunchedFromNotificationAsync());
        Assert.Null(await platform.LaunchedReminderIdAsync());
    }

    [Fact]
    public async Task MacReportsHonestReminderStatus()
    {
        var plugin = new FakeMacNotificationPlugin();
        var platform = new MacRestNotificationPlatform(plugin: plugin, log: _ => { });
        var status = new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
        {
            OnlyWhileRunning = true,
        };

        Assert.False(platform.SupportsNativeOffer);
        Assert.Equal(status, await platform.ReadStatusAsync());
        Assert.Equal(status, await platform.RequestPermissionsAsync());
        Assert.Equal(status, await platform.RequestExactAlarmsAsync());
        Assert.Equal(status, await platform.RequestFullScreenIntentAsync());
        Assert.False(await platform.ShowOfferNotificationAsync(1, "rest_short", "t", "b", true));
        Assert.False(await platform.ScheduleTestOfferNotificationAsync(1, "rest_short", "t", "b", true, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task DefaultPlatformOnMacIsMacPlatform()
    {
        PlatformContext.Kind = PlatformKind.MacOS;
        try
        {
            Assert.IsType<MacRestNotificationPlatform>(
                RestNotificationPlatformSelector.Create(PlatformKind.MacOS));
            var notifications = new RestNotifications();
            Assert.True((await notifications.ReadAsync()).OnlyWhileRunning);
        }
        finally
        {
            PlatformContext.Kind = PlatformKind.Other;
        }
    }

    [Fact]
    public async Task MacTestNotificationFiresByTimer()
    {
        var plugin = new FakeMacNotificationPlugin();
        var clock = new FakeClock(DateTime.Now);
        var timers = new ManualTimerFactory();
        var platform = new MacRestNotificationPlatform(
            plugin: plugin,
            now: clock.Now,
            timerFactory: timers,
            log: _ => { });
        var notifications = new RestNotifications(platform: platform);

        await notifications.InitializeAsync();
        await notifications.ScheduleTestNotificationAsync(TimeSpan.FromSeconds(10));

        Assert.Empty(plugin.Shown);
        Assert.Contains(RestNotifications.TestNotificationId, notifications.ScheduledReminders.Keys);
        var timer = timers.Timers.Single();
        Assert.True(timer.Duration >= TimeSpan.FromSeconds(9));
        Assert.True(timer.Duration <= TimeSpan.FromSeconds(11));

        timer.Fire();
        await SettleAsync();

        var shown = plugin.Shown.Single();
        Assert.Equal(RestNotifications.TestNotificationId, shown.Id);
        Assert.False(string.IsNullOrEmpty(shown.Title));
        Assert.False(string.IsNullOrEmpty(shown.Body));
        Assert.Equal(RestNotifications.RestReminderPayload, shown.Payload);
        Assert.Empty(notifications.ScheduledReminders);
    }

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

public sealed record ShownMacNotification(
    int Id,
    string? Title,
    string? Body,
    RestNotificationDetails? Details,
    string? Payload);

public sealed class FakeMacNotificationPlugin : IMacNotificationPlugin
{
    public MacInitializationSettings? InitializedSettings { get; private set; }

    public Action? OnResponse { get; private set; }

    public bool? InitializeResult { get; set; } = true;

    public Exception? InitializeFailure { get; set; }

    public Exception? ShowFailure { get; set; }

    public Exception? CancelFailure { get; set; }

    public Exception? CancelAllFailure { get; set; }

    public int InitializeCalls { get; private set; }

    public int CancelAllCalls { get; private set; }

    public List<int> CancelCalls { get; } = new();

    public List<ShownMacNotification> Shown { get; } = new();

    public Task<bool?> InitializeAsync(
        MacInitializationSettings settings,
        Action onDidReceiveNotificationResponse)
    {
        InitializeCalls++;
        InitializedSettings = settings;
        OnResponse = onDidReceiveNotificationResponse;
        if (InitializeFailure is not null)
        {
            throw InitializeFailure;
        }

        return Task.FromResult(InitializeResult);
    }

    public Task ShowAsync(
        int id,
        string? title,
        string? body,
        RestNotificationDetails? notificationDetails,
        string? payload)
    {
        if (ShowFailure is not null)
        {
            throw ShowFailure;
        }

        Shown.Add(new ShownMacNotification(id, title, body, notificationDetails, payload));
        return Task.CompletedTask;
    }

    public Task CancelAsync(int id)
    {
        CancelCalls.Add(id);
        if (CancelFailure is not null)
        {
            throw CancelFailure;
        }

        return Task.CompletedTask;
    }

    public Task CancelAllAsync()
    {
        CancelAllCalls++;
        if (CancelAllFailure is not null)
        {
            throw CancelAllFailure;
        }

        return Task.CompletedTask;
    }
}
