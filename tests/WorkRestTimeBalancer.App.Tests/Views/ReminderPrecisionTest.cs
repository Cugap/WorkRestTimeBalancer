using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class ReminderPrecisionTest
{
    [AvaloniaFact]
    public async Task GrantedExactAlarmPermissionRewritesPlan()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var platform = new FakeRestNotificationPlatform
        {
            Status = new ReminderStatus(ExactAlarms: false, NotificationsAllowed: true),
        };
        var notifications = new RestNotifications(platform: platform);
        var engine = new WorkDayEngine(reminders: notifications);
        engine.StartWorkDay(clock.Now());

        await notifications.InitializeAsync();
        var timers = new ManualTimerFactory();
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(engine),
            clock: clock,
            timers: timers,
            notifications: notifications);
        using var h = await ShellHarness.OpenAsync(shell, timers);
        await h.PumpAsync();
        await h.PumpAsync();
        Assert.False(await notifications.PlanPrecisionChangedAsync());
        var cancelsBefore = platform.CancelAllCalls;

        platform.Status = new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true);
        await h.ShowAppAsync();
        await h.PumpAsync();
        await h.PumpAsync();

        Assert.True(platform.CancelAllCalls > cancelsBefore);
        Assert.NotEmpty(platform.Scheduled);
        Assert.False(await notifications.PlanPrecisionChangedAsync());

        var stableWrites = platform.CancelAllCalls;
        await h.ShowAppAsync();
        await h.PumpAsync();
        await h.PumpAsync();
        Assert.Equal(stableWrites, platform.CancelAllCalls);
    }
}
