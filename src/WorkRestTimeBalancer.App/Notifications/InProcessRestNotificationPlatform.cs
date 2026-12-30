using WorkRestTimeBalancer.App.Timing;

namespace WorkRestTimeBalancer.App.Notifications;

/// <summary>Настройки инициализации плагина уведомлений (единые для Linux и macOS).</summary>
public sealed record NotificationInitializationSettings(string DefaultActionName);

/// <summary>
/// Операции плагина уведомлений, нужные in-process платформе. Отдельный шов: в
/// тестах его подменяет фейк, а настоящий адаптер подключается головой —
/// D-Bus-плагин <c>LinuxNotificationPlugin</c> для Linux и osascript-адаптер
/// <c>MacOsascriptNotificationPlugin</c> для macOS
/// (оба в <c>WorkRestTimeBalancer.Desktop/Platform</c>).
/// </summary>
public interface INotificationPlugin
{
    Task<bool?> InitializeAsync(
        NotificationInitializationSettings settings,
        Action onDidReceiveNotificationResponse);

    Task ShowAsync(
        int id,
        string? title,
        string? body,
        RestNotificationDetails? notificationDetails,
        string? payload);

    Task CancelAsync(int id);

    Task CancelAllAsync();
}

/// <summary>Заглушка плагина без D-Bus и osascript: ничего не показывает.</summary>
public sealed class NullNotificationPlugin : INotificationPlugin
{
    public Task<bool?> InitializeAsync(
        NotificationInitializationSettings settings,
        Action onDidReceiveNotificationResponse) => Task.FromResult<bool?>(false);

    public Task ShowAsync(
        int id,
        string? title,
        string? body,
        RestNotificationDetails? notificationDetails,
        string? payload) => Task.CompletedTask;

    public Task CancelAsync(int id) => Task.CompletedTask;

    public Task CancelAllAsync() => Task.CompletedTask;
}

/// <summary>
/// In-process платформа напоминаний Linux и macOS: планировщика нет, поэтому
/// таймеры живут в процессе, пока приложение запущено, а плагин показывает
/// уведомление в срок (D-Bus или <c>osascript</c>). Клик по уведомлению macOS
/// окно не поднимает — это записанное ограничение подхода; macOS-плагин также
/// не отменяет показанное (no-op <c>CancelAsync</c> osascript-адаптера).
/// </summary>
public sealed class InProcessRestNotificationPlatform : IRestNotificationPlatform
{
    private readonly INotificationPlugin _plugin;
    private readonly Func<DateTime> _now;
    private readonly IAppTimerFactory _timerFactory;
    private readonly Action<string>? _log;
    private readonly Dictionary<int, ScheduledNotification> _scheduled = new();
    private bool _ready;

    public InProcessRestNotificationPlatform(
        INotificationPlugin? plugin = null,
        Func<DateTime>? now = null,
        IAppTimerFactory? timerFactory = null,
        Action<string>? log = null)
    {
        _plugin = plugin ?? new NullNotificationPlugin();
        _now = now ?? (() => DateTime.Now);
        _timerFactory = timerFactory ?? new AvaloniaTimerFactory();
        _log = log;
    }

    public bool IsReady => _ready;

    public IReadOnlyDictionary<int, DateTime> ScheduledReminders =>
        _scheduled.ToDictionary(pair => pair.Key, pair => pair.Value.At);

    public bool SupportsNativeOffer => false;

    public Task<bool> ShowOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound) => Task.FromResult(false);

    public Task<bool> ScheduleTestOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound,
        TimeSpan delay) => Task.FromResult(false);

    public async Task InitializeAsync(Action onOpen)
    {
        try
        {
            // onOpen сохраняется, но osascript-уведомления (macOS) не кликабельны:
            // callback не вызывается, окно поднимается из трея и по single instance.
            var initialized = await _plugin.InitializeAsync(
                new NotificationInitializationSettings("Открыть"),
                () => onOpen()).ConfigureAwait(false);
            _ready = initialized ?? false;
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: initialize failed: {error}");
            _ready = false;
        }

        if (!_ready)
        {
            _log?.Invoke("rest reminders: platform did not initialize");
        }
    }

    public Task<bool?> ScheduleAsync(
        int id,
        string title,
        string body,
        DateTime at,
        RestNotificationDetails details,
        string payload)
    {
        if (_scheduled.Remove(id, out var previous))
        {
            previous.Timer.Cancel();
        }

        if (!_ready)
        {
            return Task.FromResult<bool?>(null);
        }

        var now = _now();
        if (at <= now)
        {
            return Task.FromResult<bool?>(null);
        }

        var scheduled = new ScheduledNotification(at, title, body, details, payload);
        scheduled.Timer = _timerFactory.CreateOneShot(at - now, () => _ = ShowAsync(id));
        _scheduled[id] = scheduled;
        return Task.FromResult<bool?>(true);
    }

    private async Task ShowAsync(int id)
    {
        if (!_scheduled.Remove(id, out var scheduled))
        {
            return;
        }

        await IgnorePlatformErrorsAsync(
            "show",
            () => _plugin.ShowAsync(
                id,
                scheduled.Title,
                scheduled.Body,
                scheduled.Details,
                scheduled.Payload)).ConfigureAwait(false);
    }

    public async Task ClearPreviousRunAsync(int? keepId)
    {
        _cancelTimers(keepId);
        await IgnorePlatformErrorsAsync("clear", _plugin.CancelAllAsync).ConfigureAwait(false);
    }

    public Task<int?> LaunchedReminderIdAsync() => Task.FromResult<int?>(null);

    public Task<bool> LaunchedFromNotificationAsync() => Task.FromResult(false);

    public Task<ReminderStatus> ReadStatusAsync() => Task.FromResult(Status);

    public Task<ReminderStatus> RequestPermissionsAsync() => ReadStatusAsync();

    public Task<ReminderStatus> RequestExactAlarmsAsync() => ReadStatusAsync();

    public Task<ReminderStatus> RequestFullScreenIntentAsync() => ReadStatusAsync();

    public Task CancelAllAsync(int? keepId = null)
    {
        _cancelTimers(keepId);
        return Task.CompletedTask;
    }

    public async Task CancelAsync(int id)
    {
        if (_scheduled.Remove(id, out var scheduled))
        {
            scheduled.Timer.Cancel();
        }

        await IgnorePlatformErrorsAsync("cancel", () => _plugin.CancelAsync(id)).ConfigureAwait(false);
    }

    private static ReminderStatus Status => new(
        ExactAlarms: true,
        NotificationsAllowed: true)
    {
        OnlyWhileRunning = true,
    };

    private void _cancelTimers(int? exceptId)
    {
        var ids = _scheduled.Keys.Where(id => id != exceptId).ToList();
        foreach (var id in ids)
        {
            if (_scheduled.Remove(id, out var scheduled))
            {
                scheduled.Timer.Cancel();
            }
        }
    }

    private async Task IgnorePlatformErrorsAsync(string action, Func<Task> body)
    {
        try
        {
            await body().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: {action} failed: {error}");
        }
    }

    private sealed class ScheduledNotification
    {
        public ScheduledNotification(
            DateTime at,
            string title,
            string body,
            RestNotificationDetails details,
            string payload)
        {
            At = at;
            Title = title;
            Body = body;
            Details = details;
            Payload = payload;
        }

        public DateTime At { get; }

        public string Title { get; }

        public string Body { get; }

        public RestNotificationDetails Details { get; }

        public string Payload { get; }

        public IAppTimer Timer { get; set; } = null!;
    }
}
