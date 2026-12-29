using System.Globalization;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Notifications;

/// <summary>
/// Напоминания средствами платформы: адаптер порта ядра
/// <see cref="RestReminderPort"/> и источника разрешений.
/// </summary>
public sealed class RestNotifications : RestReminderPort, IReminderStatusSource
{
    public const string RestReminderPayload = "rest:offer";
    public const int TestNotificationId = 990001;
    private const string OfferTitle = "Пора отдохнуть";

    private static readonly ReminderStatus UnknownStatus = new(
        ExactAlarms: true,
        NotificationsAllowed: true);

    private readonly IRestNotificationPlatform _platform;
    private readonly Action<string>? _log;
    private int? _launchedReminderId;
    private bool? _plannedExactAlarms;

    public RestNotifications(
        IRestNotificationPlatform? platform = null,
        DiagnosticsLog? diagnostics = null,
        Action<string>? log = null,
        Func<IRestNotificationPlatform>? nativePlatformFactory = null)
    {
        _platform = platform ?? RestNotificationPlatformSelector.Create(
            PlatformContext.Kind,
            nativePlatformFactory);
        Diagnostics = diagnostics;
        _log = log;
    }

    public DiagnosticsLog? Diagnostics { get; }

    public bool IsReady => _platform.IsReady;

    public IReadOnlyDictionary<int, DateTime> ScheduledReminders => _platform.ScheduledReminders;

    public bool? PlannedExactAlarms => _plannedExactAlarms;

    public Action? OnOpenRequested { get; set; }

    public async Task InitializeAsync()
    {
        await _platform.InitializeAsync(() => OnOpenRequested?.Invoke()).ConfigureAwait(false);
        var launchedId = await GuardedAsync(
            () => _platform.LaunchedReminderIdAsync(),
            fallback: null).ConfigureAwait(false);
        _launchedReminderId = launchedId;
        Diagnostics?.Record(
            $"напоминания инициализированы, запуск из уведомления: " +
            $"{(launchedId is null ? "нет" : launchedId.Value.ToString(CultureInfo.InvariantCulture))}");
        await _platform.ClearPreviousRunAsync(launchedId).ConfigureAwait(false);
    }

    public Task<bool> LaunchedFromNotificationAsync() =>
        GuardedAsync(() => _platform.LaunchedFromNotificationAsync(), fallback: false);

    public Task<ReminderStatus> RequestPermissionsAsync() =>
        GuardedAsync(() => _platform.RequestPermissionsAsync(), UnknownStatus);

    public Task<ReminderStatus> ReadAsync() =>
        GuardedAsync(() => _platform.ReadStatusAsync(), UnknownStatus);

    public async Task<bool> PlanPrecisionChangedAsync()
    {
        var planned = _plannedExactAlarms;
        if (planned is null)
        {
            return false;
        }

        return (await ReadAsync().ConfigureAwait(false)).ExactAlarms != planned;
    }

    public Task<ReminderStatus> RequestExactAlarmsAsync() =>
        GuardedAsync(() => _platform.RequestExactAlarmsAsync(), UnknownStatus);

    public Task<ReminderStatus> RequestFullScreenIntentAsync() =>
        GuardedAsync(() => _platform.RequestFullScreenIntentAsync(), UnknownStatus);

    private static string OfferBody(RestReminder reminder) =>
        $"{Labels.RestKindLabel(reminder.Kind)} · {Labels.FormatHoursMinutes(reminder.Duration)}";

    public async Task ScheduleAsync(RestReminder reminder)
    {
        var exact = await GuardedAsync(
            () => _platform.ScheduleAsync(
                id: ReminderId(reminder),
                title: OfferTitle,
                body: OfferBody(reminder),
                at: reminder.At,
                details: DetailsFor(reminder),
                payload: RestReminderPayload),
            fallback: null).ConfigureAwait(false);
        if (exact is not null)
        {
            _plannedExactAlarms = exact;
        }

        Diagnostics?.Record(
            $"запланировано {KeyNames.Name(reminder.Kind)} на " +
            $"{Iso8601(reminder.At)} — " +
            $"{(exact == true ? "точное" : exact == false ? "неточное" : "не записано")}");
    }

    /// <summary>Показать предложение через нативный путь с полноэкранным намерением.</summary>
    public async Task ShowOfferAsync(RestReminder reminder)
    {
        if (!_platform.SupportsNativeOffer)
        {
            return;
        }

        var id = ReminderId(reminder);
        var channel = RestNotificationChannels.For(reminder.Kind);
        await IgnoreFailuresAsync(() => _platform.CancelAsync(id)).ConfigureAwait(false);
        var shown = await GuardedAsync(
            () => _platform.ShowOfferNotificationAsync(
                id: id,
                channelId: channel.Id,
                title: OfferTitle,
                body: OfferBody(reminder),
                playSound: reminder.PlaySound),
            fallback: false).ConfigureAwait(false);
        Diagnostics?.Record($"предложение показано нативно: {(shown ? "да" : "нет")}");
    }

    public async Task ScheduleTestNotificationAsync(TimeSpan delay)
    {
        var at = DateTime.Now.Add(delay);
        const string title = "Проверка напоминания";
        const string body =
            "Заблокируйте телефон: экран должен загореться и открыть " +
            "приложение.";
        var channel = RestNotificationChannels.ShortRest;
        if (_platform.SupportsNativeOffer)
        {
            var scheduled = await GuardedAsync(
                () => _platform.ScheduleTestOfferNotificationAsync(
                    id: TestNotificationId,
                    channelId: channel.Id,
                    title: title,
                    body: body,
                    playSound: true,
                    delay: delay),
                fallback: false).ConfigureAwait(false);
            Diagnostics?.Record(
                $"тестовое уведомление " +
                $"{(scheduled ? "запланировано нативно" : "не запланировано")} на " +
                $"{Iso8601(at)}");
            return;
        }

        Diagnostics?.Record($"тестовое уведомление запланировано на {Iso8601(at)}");
        await GuardedAsync<bool?>(
            () => _platform.ScheduleAsync(
                id: TestNotificationId,
                title: title,
                body: body,
                at: at,
                details: DetailsFor(new RestReminder(at, RestKind.Short, TimeSpan.FromMinutes(3))),
                payload: RestReminderPayload),
            fallback: null).ConfigureAwait(false);
    }

    public async Task CancelAllAsync(RestReminder? keep = null)
    {
        _plannedExactAlarms = null;
        var keepId = keep is null ? (int?)null : ReminderId(keep);
        Diagnostics?.Record(
            $"раскладка отменена{(keepId is null ? string.Empty : $", сохранено {keepId.Value}")}");
        await IgnoreFailuresAsync(() => _platform.CancelAllAsync(keepId)).ConfigureAwait(false);
    }

    public async Task DismissAsync(RestReminder reminder)
    {
        var offeredId = ReminderId(reminder);
        Diagnostics?.Record($"снято напоминание {offeredId}");
        await IgnoreFailuresAsync(() => _platform.CancelAsync(offeredId)).ConfigureAwait(false);
        var launchedId = _launchedReminderId;
        _launchedReminderId = null;
        if (launchedId is not null && launchedId != offeredId)
        {
            await IgnoreFailuresAsync(() => _platform.CancelAsync(launchedId.Value)).ConfigureAwait(false);
        }
    }

    public RestNotificationDetails DetailsFor(RestReminder reminder)
    {
        var channel = RestNotificationChannels.For(reminder.Kind);
        return new RestNotificationDetails(
            Android: new AndroidNotificationDetails(
                ChannelId: channel.Id,
                ChannelName: channel.Name,
                ChannelDescription: channel.Description)
            {
                Importance = NotificationImportance.High,
                Priority = NotificationPriority.High,
                Category = NotificationCategory.Reminder,
                FullScreenIntent = true,
                Visibility = NotificationVisibility.Public,
                PlaySound = reminder.PlaySound,
                EnableVibration = reminder.PlaySound,
                Silent = !reminder.PlaySound,
                AutoCancel = true,
            },
            Windows: reminder.PlaySound ? new WindowsNotificationDetails() : WindowsNotificationDetails.Silent(),
            Linux: new LinuxNotificationDetails { SuppressSound = !reminder.PlaySound });
    }

    private static int ReminderId(RestReminder reminder) =>
        ((reminder.At.Hour * 60) + reminder.At.Minute) * 10 + (int)reminder.Kind;

    private static string Iso8601(DateTime at) =>
        at.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture);

    private async Task<T> GuardedAsync<T>(Func<Task<T>> body, T fallback)
    {
        try
        {
            return await body().ConfigureAwait(false);
        }
        catch (PlatformException)
        {
            return fallback;
        }
        catch (NotImplementedException)
        {
            return fallback;
        }
    }

    private async Task IgnoreFailuresAsync(Func<Task> body)
    {
        try
        {
            await body().ConfigureAwait(false);
        }
        catch (PlatformException error)
        {
            _log?.Invoke($"rest reminders: platform error: {error.Message}");
        }
        catch (NotImplementedException error)
        {
            _log?.Invoke($"rest reminders: not implemented: {error.Message}");
        }
    }
}
