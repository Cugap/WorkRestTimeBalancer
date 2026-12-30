using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class InProcessRestNotificationPlatformTest
{
    private static async Task<(FakeNotificationPlugin Plugin, FakeClock Clock, ManualTimerFactory Timers, InProcessRestNotificationPlatform Platform)> CreatePlatformAsync()
    {
        var plugin = new FakeNotificationPlugin();
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var platform = new InProcessRestNotificationPlatform(
            plugin: plugin,
            now: clock.Now,
            timerFactory: timers,
            log: _ => { });
        await platform.InitializeAsync(() => { });
        return (plugin, clock, timers, platform);
    }

    private static async Task SettleAsync() => await Task.Yield();

    private static RestNotificationIntent Intent(
        DateTime at,
        string body = "Короткий отдых · 3 мин",
        bool playSound = true) =>
        new(RestKind.Short, "Пора отдохнуть", body, at, playSound);

    [Fact]
    public async Task InitializePassesSettingsAndOpensOnTap()
    {
        var plugin = new FakeNotificationPlugin();
        var platform = new InProcessRestNotificationPlatform(plugin: plugin, log: _ => { });
        var opened = 0;

        await platform.InitializeAsync(() => opened++);

        Assert.True(platform.IsReady);
        Assert.NotNull(plugin.InitializedSettings);
        Assert.Equal("Открыть", plugin.InitializedSettings!.DefaultActionName);

        plugin.Tap();
        Assert.Equal(1, opened);
    }

    [Fact]
    public async Task NotificationIsShownOnTimeWithSameData()
    {
        var (plugin, clock, timers, platform) = await CreatePlatformAsync();
        var at = new DateTime(2026, 3, 4, 9, 25, 0);
        var intent = Intent(at, playSound: false);
        const string payload = "rest:offer";

        var result = await platform.ScheduleAsync(41, intent, payload);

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
        Assert.Same(intent, shown.Intent);
        Assert.Equal("Пора отдохнуть", shown.Intent.Title);
        Assert.Equal("Короткий отдых · 3 мин", shown.Intent.Body);
        Assert.False(shown.Intent.PlaySound);
        Assert.Equal(payload, shown.Payload);
    }

    [Fact]
    public async Task PastTimeIsNotScheduled()
    {
        var (plugin, clock, timers, platform) = await CreatePlatformAsync();
        clock.Advance(TimeSpan.FromMinutes(50));
        var result = await platform.ScheduleAsync(
            7,
            Intent(new DateTime(2026, 3, 4, 9, 50, 0)),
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
            Intent(new DateTime(2026, 3, 4, 9, 25, 0), body: "первое"),
            "rest:offer");
        clock.Advance(TimeSpan.FromMinutes(30));

        var result = await platform.ScheduleAsync(
            7,
            Intent(new DateTime(2026, 3, 4, 9, 25, 0), body: "второе"),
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
            Intent(new DateTime(2026, 3, 4, 9, 25, 0), body: "первое"),
            "rest:offer");
        plugin.InitializeFailure = new Exception("plugin unavailable");
        await platform.InitializeAsync(() => { });
        Assert.False(platform.IsReady);

        var result = await platform.ScheduleAsync(
            9,
            Intent(new DateTime(2026, 3, 4, 9, 30, 0), body: "второе"),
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
            7, Intent(new DateTime(2026, 3, 4, 9, 25, 0), body: "первое"), "rest:offer");
        await platform.ScheduleAsync(
            7, Intent(new DateTime(2026, 3, 4, 9, 30, 0), body: "второе"), "rest:offer");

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
        Assert.Equal("второе", plugin.Shown.Single().Intent.Body);
        Assert.Single(plugin.Shown);
        Assert.Empty(platform.ScheduledReminders);
    }

    [Fact]
    public async Task CancelRemovesTimerAndShownNotification()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        await platform.ScheduleAsync(
            5, Intent(new DateTime(2026, 3, 4, 9, 25, 0)), "rest:offer");

        await platform.CancelAsync(5);

        Assert.Empty(platform.ScheduledReminders);
        Assert.Equal([5], plugin.CancelCalls);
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
                Intent(new DateTime(2026, 3, 4, 9, id == 1 ? 25 : 30, 0)),
                "rest:offer");
        }

        await platform.CancelAllAsync(keepId: 2);

        Assert.Equal([2], platform.ScheduledReminders.Keys);
        Assert.False(timers.Timers[0].IsActive);
        Assert.True(timers.Timers[1].IsActive);
        Assert.Empty(plugin.CancelCalls);
        Assert.Equal(0, plugin.CancelAllCalls);

        timers.Timers[0].Fire();
        await SettleAsync();
        Assert.Empty(plugin.Shown);

        timers.Timers[1].Fire();
        await SettleAsync();
        Assert.Equal(2, plugin.Shown.Single().Id);
    }

    [Fact]
    public async Task CancelAllDoesNotTouchAlreadyShownNotifications()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        foreach (var id in new[] { 3, 4 })
        {
            await platform.ScheduleAsync(
                id,
                Intent(new DateTime(2026, 3, 4, 9, id == 3 ? 25 : 40, 0), body: id == 3 ? "первое" : "второе"),
                "rest:offer");
        }

        timers.Timers[0].Fire();
        await SettleAsync();
        Assert.Single(plugin.Shown);

        await platform.CancelAllAsync();

        Assert.False(timers.Timers[1].IsActive);
        Assert.Empty(plugin.CancelCalls);
        Assert.Equal(0, plugin.CancelAllCalls);
        Assert.Single(plugin.Shown);
        Assert.Empty(platform.ScheduledReminders);
        timers.Timers[1].Fire();
        await SettleAsync();
        Assert.Single(plugin.Shown);
    }

    [Fact]
    public async Task ClearPreviousRunCancelsLeftovers()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        await platform.ScheduleAsync(
            1, Intent(new DateTime(2026, 3, 4, 9, 25, 0)), "rest:offer");

        await platform.ClearPreviousRunAsync(keepId: null);

        Assert.Empty(platform.ScheduledReminders);
        Assert.False(timers.Timers.Single().IsActive);
        Assert.Equal(1, plugin.CancelAllCalls);
    }

    [Fact]
    public async Task PluginShowErrorsDoNotBreakOtherTimers()
    {
        var (plugin, _, timers, platform) = await CreatePlatformAsync();
        plugin.ShowFailure = new Exception("plugin unavailable");
        foreach (var id in new[] { 1, 2 })
        {
            await platform.ScheduleAsync(
                id,
                Intent(new DateTime(2026, 3, 4, 9, id == 1 ? 25 : 26, 0)),
                "rest:offer");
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
            8, Intent(new DateTime(2026, 3, 4, 9, 25, 0)), "rest:offer");

        plugin.CancelFailure = new Exception("plugin unavailable");
        plugin.CancelAllFailure = new Exception("no notification server");
        await platform.CancelAsync(8);
        await platform.ClearPreviousRunAsync(keepId: null);

        Assert.Equal([8], plugin.CancelCalls);
        Assert.Equal(1, plugin.CancelAllCalls);
        Assert.Empty(platform.ScheduledReminders);
        Assert.False(timers.Timers.Single().IsActive);
    }

    [Fact]
    public async Task PluginInitializeErrorDoesNotCrashApp()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var plugin = new FakeNotificationPlugin
        {
            InitializeFailure = new Exception("plugin unavailable"),
        };
        var platform = new InProcessRestNotificationPlatform(
            plugin: plugin,
            now: clock.Now,
            timerFactory: timers,
            log: _ => { });

        await platform.InitializeAsync(() => { });

        Assert.False(platform.IsReady);
        var result = await platform.ScheduleAsync(
            1, Intent(new DateTime(2026, 3, 4, 9, 25, 0)), "rest:offer");
        Assert.Null(result);
        Assert.Empty(platform.ScheduledReminders);
        Assert.Empty(timers.Timers);
    }

    [Fact]
    public async Task LaunchFromNotificationIsNotSupported()
    {
        var plugin = new FakeNotificationPlugin();
        var platform = new InProcessRestNotificationPlatform(plugin: plugin, log: _ => { });

        Assert.False(await platform.LaunchedFromNotificationAsync());
        Assert.Null(await platform.LaunchedReminderIdAsync());
        Assert.Equal(0, plugin.InitializeCalls);
    }

    [Fact]
    public async Task ReportsHonestReminderStatusWithOnlyWhileRunning()
    {
        var plugin = new FakeNotificationPlugin();
        var platform = new InProcessRestNotificationPlatform(plugin: plugin, log: _ => { });
        var status = ReminderStatus.NotApplicable(onlyWhileRunning: true);

        Assert.Equal(status, await platform.ReadStatusAsync());
        Assert.Equal(status, await platform.RequestPermissionsAsync());
        Assert.Equal(0, plugin.CancelAllCalls);
        Assert.Empty(plugin.Shown);
    }

    [Theory]
    [InlineData(PlatformKind.Linux)]
    [InlineData(PlatformKind.MacOS)]
    public async Task DefaultPlatformOnLinuxAndMacIsInProcessPlatform(PlatformKind kind)
    {
        PlatformContext.Kind = kind;
        try
        {
            Assert.IsType<InProcessRestNotificationPlatform>(
                RestNotificationPlatformSelector.Create(kind));
            var notifications = new RestNotifications();
            Assert.True((await notifications.ReadAsync()).OnlyWhileRunning);
        }
        finally
        {
            PlatformContext.Kind = PlatformKind.Other;
        }
    }

    [Fact]
    public void OnAndroidAndWindowsNativePlatformIsChosen()
    {
        var native = new FakeRestNotificationPlatform();
        foreach (var platform in new[] { PlatformKind.Android, PlatformKind.Windows })
        {
            Assert.Same(
                native,
                RestNotificationPlatformSelector.Create(platform, () => native));
        }
    }

    [Fact]
    public async Task NotificationTapReachesShell()
    {
        var plugin = new FakeNotificationPlugin();
        var platform = new InProcessRestNotificationPlatform(plugin: plugin, log: _ => { });
        var notifications = new RestNotifications(platform: platform);
        var opened = 0;
        notifications.OnOpenRequested = () => opened++;

        await notifications.InitializeAsync();
        plugin.Tap();

        Assert.Equal(1, opened);
        Assert.Equal(1, plugin.CancelAllCalls);
    }

    [Fact]
    public async Task TestNotificationFiresByTimer()
    {
        var plugin = new FakeNotificationPlugin();
        var clock = new FakeClock(DateTime.Now);
        var timers = new ManualTimerFactory();
        var platform = new InProcessRestNotificationPlatform(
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
        Assert.False(string.IsNullOrEmpty(shown.Intent.Title));
        Assert.False(string.IsNullOrEmpty(shown.Intent.Body));
        Assert.Equal(RestNotifications.RestReminderPayload, shown.Payload);
        Assert.True(shown.Intent.PlaySound);
        Assert.Empty(notifications.ScheduledReminders);
    }
}
