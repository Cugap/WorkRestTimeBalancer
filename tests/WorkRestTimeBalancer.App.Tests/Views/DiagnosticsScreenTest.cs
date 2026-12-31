using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.App.Views;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class DiagnosticsScreenTest
{
    [AvaloniaFact]
    public async Task DiagnosticsShowsStatePlanAndTestNotification()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var platform = new FakeAndroidRestNotificationPlatform();
        var notifications = new RestNotifications(platform: platform);
        await notifications.InitializeAsync();
        var engine = new WorkDayEngine(reminders: notifications);
        var log = new DiagnosticsLog(new FakeDiagnosticsStore(), now: clock.Now);
        log.Record("старт диагностики");
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
            {
                FullScreenIntent = FullScreenIntentPermission.Granted,
                BatteryOptimizationsIgnored = true,
            });
        var controller = new DiagnosticsController(
            engine,
            clock,
            log,
            notifications: notifications,
            reminderStatus: status,
            tickerRunning: () => true,
            lastTickAt: () => clock.Now().AddSeconds(-3));
        var viewModel = new DiagnosticsViewModel(controller, clipboard: new FakeClipboard(), now: clock.Now);
        var view = new DiagnosticsView { DataContext = viewModel };
        using var h = await UiHarness.OpenAsync(view);
        await h.PumpAsync();

        engine.StartWorkDay(clock.Now());
        await h.TapAsync("diagnostics-refresh");
        await h.PumpAsync();

        Assert.True(h.HasTextContaining("Рабочий день идёт"));
        Assert.True(h.HasText("Тикер: работает"));
        Assert.True(h.HasTextContaining("Запланировано сейчас:"));
        Assert.True(h.HasTextContaining("старт диагностики"));

        await h.TapAsync("diagnostics-test-notification");
        await h.PumpAsync();

        Assert.DoesNotContain(platform.Scheduled, notification => notification.Id == RestNotifications.TestNotificationId);
        var testOffer = platform.ScheduledTestOffers.Single();
        Assert.Equal(RestNotifications.TestNotificationId, testOffer.Offer.Id);
        Assert.Equal(TimeSpan.FromSeconds(10), testOffer.Delay);
        Assert.True(h.IsVisible("diagnostics-test-scheduled"));
    }

    [AvaloniaFact]
    public async Task DiagnosticsHonestlyShowsRemindersOnlyWhileAppRunning()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var engine = new WorkDayEngine();
        var log = new DiagnosticsLog(new FakeDiagnosticsStore(), now: clock.Now);
        var controller = new DiagnosticsController(
            engine,
            clock,
            log,
            reminderStatus: new FakeReminderStatusSource(
                new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
                {
                    OnlyWhileRunning = true,
                }),
            tickerRunning: () => false,
            lastTickAt: () => null);
        var viewModel = new DiagnosticsViewModel(controller);
        var view = new DiagnosticsView { DataContext = viewModel };
        using var h = await UiHarness.OpenAsync(view);
        await h.PumpAsync();

        Assert.True(h.HasText("Напоминания работают только при запущенном приложении"));
        Assert.False(h.HasText("Точные будильники: есть"));
        Assert.False(h.IsVisible("diagnostics-exact-alarms"));
    }

    [AvaloniaFact]
    public async Task DiagnosticsHonestlySaysPermissionsNotApplicableOnDesktop()
    {
        var clock = new FakeClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var engine = new WorkDayEngine();
        var log = new DiagnosticsLog(new FakeDiagnosticsStore(), now: clock.Now);
        var controller = new DiagnosticsController(
            engine,
            clock,
            log,
            reminderStatus: new FakeReminderStatusSource(ReminderStatus.NotApplicable()),
            tickerRunning: () => false,
            lastTickAt: () => null);
        var viewModel = new DiagnosticsViewModel(controller);
        var view = new DiagnosticsView { DataContext = viewModel };
        using var h = await UiHarness.OpenAsync(view);
        await h.PumpAsync();

        Assert.True(h.HasText("Доступы: не применимы на этой платформе"));
        Assert.False(h.IsVisible("diagnostics-notifications"));
        Assert.False(h.IsVisible("diagnostics-exact-alarms"));
        Assert.False(h.IsVisible("diagnostics-full-screen-intent"));
        Assert.False(h.IsVisible("diagnostics-battery"));
    }
}
