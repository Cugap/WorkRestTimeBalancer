using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class RestNotificationsTest
{
    private readonly FakeRestNotificationPlatform _platform;
    private readonly RestNotifications _notifications;

    public RestNotificationsTest()
    {
        _platform = new FakeRestNotificationPlatform();
        _notifications = new RestNotifications(platform: _platform);
    }

    private static DateTime At(int hour, int minute) => new(2026, 3, 4, hour, minute, 0);

    private static RestReminder Short(DateTime at, bool playSound = true) =>
        new(at, RestKind.Short, TimeSpan.FromMinutes(3), playSound);

    [Fact]
    public async Task NotificationTapReachesShell()
    {
        var opened = 0;
        _notifications.OnOpenRequested = () => opened++;
        await _notifications.InitializeAsync();

        _platform.Tap();

        Assert.Equal(1, opened);
    }

    [Fact]
    public async Task ColdLaunchByNotificationIsVisibleToShell()
    {
        _platform.Launched = true;
        Assert.True(await _notifications.LaunchedFromNotificationAsync());
    }

    [Fact]
    public async Task LaunchFromReminderKeepsShownNotification()
    {
        _platform.Launched = true;
        _platform.LaunchedId = 5650;

        await _notifications.InitializeAsync();

        Assert.Equal(5650, _platform.LastKeepId);
    }

    [Fact]
    public async Task NormalLaunchClearsInheritedPlan()
    {
        await _notifications.InitializeAsync();
        Assert.Null(_platform.LastKeepId);
    }

    [Fact]
    public async Task AnswerCancelsLaunchedNotificationToo()
    {
        _platform.Launched = true;
        _platform.LaunchedId = 5650;
        await _notifications.InitializeAsync();

        await _notifications.DismissAsync(Short(At(9, 31)));

        Assert.Contains(5710, _platform.Cancelled);
        Assert.Contains(5650, _platform.Cancelled);
    }

    [Fact]
    public async Task MatchingIdIsCancelledOnce()
    {
        _platform.Launched = true;
        _platform.LaunchedId = 5650;
        await _notifications.InitializeAsync();

        await _notifications.DismissAsync(Short(At(9, 25)));

        Assert.Equal([5650], _platform.Cancelled);
    }

    [Fact]
    public async Task ReminderTextIsKindAndDuration()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));

        var sent = _platform.Scheduled.Single();
        Assert.NotEmpty(sent.Title);
        Assert.Contains(Labels.RestKindLabel(RestKind.Short), sent.Body);
        Assert.Contains(Labels.FormatHoursMinutes(TimeSpan.FromMinutes(3)), sent.Body);
        Assert.Equal(RestNotifications.RestReminderPayload, sent.Payload);
        Assert.Equal(At(9, 25), sent.At);
    }

    [Fact]
    public async Task SoundEnabledLeavesDefaultWindowsSound()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));

        var details = _platform.Scheduled.Single().Details;
        Assert.Null(details.Windows?.Audio);
        Assert.True(details.Android?.PlaySound);
        Assert.False(details.Android?.Silent);
    }

    [Fact]
    public async Task SoundDisabledMakesWindowsToastSilent()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25), playSound: false));

        var details = _platform.Scheduled.Single().Details;
        Assert.NotNull(details.Windows?.Audio);
        Assert.True(details.Windows!.Audio!.IsSilent);
        Assert.True(details.Android?.Silent);
    }

    [Fact]
    public async Task LinuxDetailsKeepSystemSoundWhenSoundEnabled()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));

        var details = _platform.Scheduled.Single().Details;
        Assert.NotNull(details.Linux);
        Assert.False(details.Linux!.SuppressSound);
        Assert.Null(details.Linux.Sound);
    }

    [Fact]
    public async Task SoundDisabledSuppressesLinuxSound()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25), playSound: false));

        var details = _platform.Scheduled.Single().Details;
        Assert.NotNull(details.Linux);
        Assert.True(details.Linux!.SuppressSound);
    }

    [Fact]
    public async Task ReschedulingSamePointKeepsId()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));
        await _notifications.ScheduleAsync(Short(At(9, 25)));

        Assert.Equal(2, _platform.Scheduled.Count);
        Assert.Equal(_platform.Scheduled[0].Id, _platform.Scheduled[1].Id);
    }

    [Fact]
    public async Task CancelAllCancelsShownAndScheduled()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));
        await _notifications.CancelAllAsync();

        Assert.Equal(1, _platform.CancelAllCalls);
        Assert.Null(_platform.LastCancelAllKeepId);
        Assert.Empty(_platform.Scheduled);
    }

    [Fact]
    public async Task OfferIsShownNativelyInsteadOfScheduled()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));
        var sent = _platform.Scheduled.Single();

        await _notifications.ShowOfferAsync(Short(At(9, 25)));

        Assert.Equal([sent.Id], _platform.Cancelled);
        var shown = _platform.ShownOffers.Single();
        Assert.Equal(sent.Id, shown.Id);
        Assert.Equal(RestNotificationChannels.ShortRest.Id, shown.ChannelId);
        Assert.NotEmpty(shown.Title);
        Assert.Contains(Labels.RestKindLabel(RestKind.Short), shown.Body);
        Assert.True(shown.PlaySound);
    }

    [Fact]
    public async Task PlanKeepsOfferedReminder()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));
        await _notifications.ScheduleAsync(Short(At(9, 53)));
        var offered = _platform.Scheduled[0];

        await _notifications.CancelAllAsync(keep: Short(At(9, 25)));

        Assert.Equal(offered.Id, _platform.LastCancelAllKeepId);
        Assert.Equal([offered.Id], _platform.Scheduled.Select(notification => notification.Id));
    }

    [Fact]
    public async Task PlatformSchedulingFailureDoesNotBreakRhythm()
    {
        _platform.ScheduleFailure = new PlatformException("unavailable");

        await _notifications.ScheduleAsync(Short(At(9, 25)));

        Assert.Empty(_platform.Scheduled);
    }

    [Fact]
    public async Task DismissCancelsByIdAndLeavesNeighbours()
    {
        await _notifications.ScheduleAsync(Short(At(9, 25)));
        await _notifications.ScheduleAsync(Short(At(9, 53)));
        var dismissedId = _platform.Scheduled[0].Id;

        await _notifications.DismissAsync(Short(At(9, 25)));

        Assert.Equal([dismissedId], _platform.Cancelled);
        Assert.Equal(At(9, 53), _platform.Scheduled.Single().At);
    }

    [Fact]
    public async Task PermissionChangeIsVisibleFromActualPlan()
    {
        _platform.Status = new ReminderStatus(ExactAlarms: false, NotificationsAllowed: true);
        Assert.False(await _notifications.PlanPrecisionChangedAsync());

        await _notifications.ScheduleAsync(Short(At(9, 25)));
        Assert.False(await _notifications.PlanPrecisionChangedAsync());

        _platform.Status = new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true);
        Assert.True(await _notifications.PlanPrecisionChangedAsync());
    }

    [Fact]
    public async Task PermissionsAreRequestedAndReturnedBySamePlatform()
    {
        _platform.Status = new ReminderStatus(ExactAlarms: true, NotificationsAllowed: false);

        var status = await _notifications.RequestPermissionsAsync();

        Assert.Equal(1, _platform.PermissionRequests);
        Assert.Equal(_platform.Status, status);
    }

    [Fact]
    public async Task StatusReadFailureDoesNotScareSettings()
    {
        _platform.StatusFailure = new PlatformException("unavailable");

        Assert.Equal(
            new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true),
            await _notifications.ReadAsync());
    }

    [Fact]
    public async Task ExactAlarmPermissionIsRequestedThroughPlatform()
    {
        await _notifications.RequestExactAlarmsAsync();
        Assert.Equal(1, _platform.ExactAlarmRequests);
    }

    [Fact]
    public async Task FullScreenIntentStateComesFromPlatform()
    {
        _platform.Status = new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
        {
            FullScreenIntent = FullScreenIntentPermission.Denied,
        };

        Assert.Equal(
            FullScreenIntentPermission.Denied,
            (await _notifications.ReadAsync()).FullScreenIntent);
    }

    [Fact]
    public async Task FullScreenIntentPermissionIsRequestedThroughPlatform()
    {
        _platform.Status = new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
        {
            FullScreenIntent = FullScreenIntentPermission.Denied,
        };

        var status = await _notifications.RequestFullScreenIntentAsync();

        Assert.Equal(1, _platform.FullScreenIntentRequests);
        Assert.Equal(FullScreenIntentPermission.Granted, status.FullScreenIntent);
    }
}
