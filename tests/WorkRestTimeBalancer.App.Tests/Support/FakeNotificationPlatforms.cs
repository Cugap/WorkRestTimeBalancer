using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.App.Tests.Support;

public sealed record SentNotification(
    int Id,
    string Title,
    string Body,
    DateTime At,
    RestNotificationDetails Details,
    string Payload);

public sealed record ShownOffer(
    int Id,
    string ChannelId,
    string Title,
    string Body,
    bool PlaySound);

public sealed record ScheduledTestOffer(ShownOffer Offer, TimeSpan Delay);

public sealed class FakeRestNotificationPlatform : IRestNotificationPlatform
{
    public Action? OnOpen { get; set; }

    public bool Launched { get; set; }

    public ReminderStatus Status { get; set; } = new(ExactAlarms: true, NotificationsAllowed: true);

    public int PermissionRequests { get; private set; }

    public int ExactAlarmRequests { get; private set; }

    public int FullScreenIntentRequests { get; private set; }

    public int CancelAllCalls { get; private set; }

    public int? LastKeepId { get; private set; }

    public int? LastCancelAllKeepId { get; private set; }

    public int? LaunchedId { get; set; } = 5650;

    public List<int> Cancelled { get; } = new();

    public List<SentNotification> Scheduled { get; } = new();

    public Exception? ScheduleFailure { get; set; }

    public Exception? StatusFailure { get; set; }

    public bool IsReady => true;

    public IReadOnlyDictionary<int, DateTime> ScheduledReminders =>
        Scheduled.ToDictionary(notification => notification.Id, notification => notification.At);

    public bool SupportsNativeOffer { get; set; } = true;

    public List<ShownOffer> ShownOffers { get; } = new();

    public List<ScheduledTestOffer> ScheduledTestOffers { get; } = new();

    public void Tap() => OnOpen?.Invoke();

    public Task InitializeAsync(Action onOpen)
    {
        OnOpen = onOpen;
        return Task.CompletedTask;
    }

    public Task ClearPreviousRunAsync(int? keepId)
    {
        LastKeepId = keepId;
        return Task.CompletedTask;
    }

    public Task<bool> LaunchedFromNotificationAsync() => Task.FromResult(Launched);

    public Task<int?> LaunchedReminderIdAsync() => Task.FromResult(Launched ? LaunchedId : null);

    public Task<ReminderStatus> ReadStatusAsync()
    {
        if (StatusFailure is not null)
        {
            throw StatusFailure;
        }

        return Task.FromResult(Status);
    }

    public Task<ReminderStatus> RequestPermissionsAsync()
    {
        PermissionRequests++;
        return ReadStatusAsync();
    }

    public Task<ReminderStatus> RequestExactAlarmsAsync()
    {
        ExactAlarmRequests++;
        return ReadStatusAsync();
    }

    public Task<ReminderStatus> RequestFullScreenIntentAsync()
    {
        FullScreenIntentRequests++;
        Status = Status with { FullScreenIntent = FullScreenIntentPermission.Granted };
        return ReadStatusAsync();
    }

    public Task CancelAllAsync(int? keepId = null)
    {
        CancelAllCalls++;
        LastCancelAllKeepId = keepId;
        Scheduled.RemoveAll(notification => notification.Id != keepId);
        return Task.CompletedTask;
    }

    public Task CancelAsync(int id)
    {
        Cancelled.Add(id);
        Scheduled.RemoveAll(notification => notification.Id == id);
        return Task.CompletedTask;
    }

    public Task<bool?> ScheduleAsync(
        int id,
        string title,
        string body,
        DateTime at,
        RestNotificationDetails details,
        string payload)
    {
        if (ScheduleFailure is not null)
        {
            throw ScheduleFailure;
        }

        Scheduled.Add(new SentNotification(id, title, body, at, details, payload));
        return Task.FromResult<bool?>(Status.ExactAlarms);
    }

    public Task<bool> ShowOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound)
    {
        ShownOffers.Add(new ShownOffer(id, channelId, title, body, playSound));
        return Task.FromResult(true);
    }

    public Task<bool> ScheduleTestOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound,
        TimeSpan delay)
    {
        ScheduledTestOffers.Add(new ScheduledTestOffer(
            new ShownOffer(id, channelId, title, body, playSound),
            delay));
        return Task.FromResult(true);
    }
}

public sealed record ShownLinuxNotification(
    int Id,
    string? Title,
    string? Body,
    RestNotificationDetails? Details,
    string? Payload);

public sealed class FakeLinuxNotificationPlugin : ILinuxNotificationPlugin
{
    public LinuxInitializationSettings? InitializedSettings { get; private set; }

    public Action? OnResponse { get; private set; }

    public bool? InitializeResult { get; set; } = true;

    public Exception? InitializeFailure { get; set; }

    public Exception? ShowFailure { get; set; }

    public Exception? CancelFailure { get; set; }

    public Exception? CancelAllFailure { get; set; }

    public int InitializeCalls { get; private set; }

    public int CancelAllCalls { get; private set; }

    public List<int> CancelCalls { get; } = new();

    public List<ShownLinuxNotification> Shown { get; } = new();

    public void Tap() => OnResponse?.Invoke();

    public Task<bool?> InitializeAsync(
        LinuxInitializationSettings settings,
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

        Shown.Add(new ShownLinuxNotification(id, title, body, notificationDetails, payload));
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
