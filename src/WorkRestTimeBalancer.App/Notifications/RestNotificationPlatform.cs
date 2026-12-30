using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Notifications;

/// <summary>Канал уведомлений одного вида отдыха.</summary>
public sealed record RestNotificationChannel(string Id, string Name, string Description);

public static class RestNotificationChannels
{
    public static readonly RestNotificationChannel ShortRest = new(
        "rest_short",
        "Короткий отдых",
        "Напоминания о коротком отдыхе");

    public static readonly RestNotificationChannel LongRest = new(
        "rest_long",
        "Длинный отдых",
        "Напоминания о длинном отдыхе");

    public static readonly RestNotificationChannel MealRest = new(
        "rest_meal",
        "Обед",
        "Напоминания об обеде");

    public static RestNotificationChannel For(RestKind kind) => kind switch
    {
        RestKind.Short => ShortRest,
        RestKind.Long => LongRest,
        RestKind.Meal => MealRest,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}

public enum NotificationImportance
{
    High,
}

public enum NotificationPriority
{
    High,
}

public enum NotificationVisibility
{
    Public,
}

public enum NotificationCategory
{
    Reminder,
}

public sealed record AndroidNotificationDetails(
    string ChannelId,
    string ChannelName,
    string ChannelDescription)
{
    public NotificationImportance Importance { get; init; } = NotificationImportance.High;

    public NotificationPriority Priority { get; init; } = NotificationPriority.High;

    public NotificationCategory Category { get; init; } = NotificationCategory.Reminder;

    public bool FullScreenIntent { get; init; }

    public NotificationVisibility Visibility { get; init; } = NotificationVisibility.Public;

    public bool PlaySound { get; init; }

    public bool EnableVibration { get; init; }

    public bool Silent { get; init; }

    public bool AutoCancel { get; init; }
}

public sealed record WindowsNotificationAudio(bool IsSilent);

public sealed record WindowsNotificationDetails
{
    public WindowsNotificationAudio? Audio { get; init; }

    public static WindowsNotificationDetails Silent() =>
        new() { Audio = new WindowsNotificationAudio(true) };
}

public sealed record LinuxNotificationDetails
{
    public bool SuppressSound { get; init; }

    public string? Sound { get; init; }
}

public sealed record RestNotificationDetails(
    AndroidNotificationDetails? Android = null,
    WindowsNotificationDetails? Windows = null,
    LinuxNotificationDetails? Linux = null);

/// <summary>
/// Платформенные операции, которые нужны напоминаниям: инициализация плагина,
/// планирование и отмена, разрешения, нажатие на уведомление.
/// </summary>
public interface IRestNotificationPlatform
{
    Task InitializeAsync(Action onOpen);

    Task ClearPreviousRunAsync(int? keepId);

    Task<int?> LaunchedReminderIdAsync();

    Task<bool> LaunchedFromNotificationAsync();

    Task<ReminderStatus> ReadStatusAsync();

    Task<ReminderStatus> RequestPermissionsAsync();

    Task<ReminderStatus> RequestExactAlarmsAsync();

    Task<ReminderStatus> RequestFullScreenIntentAsync();

    Task CancelAllAsync(int? keepId = null);

    Task CancelAsync(int id);

    bool IsReady { get; }

    IReadOnlyDictionary<int, DateTime> ScheduledReminders { get; }

    bool SupportsNativeOffer { get; }

    Task<bool> ShowOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound);

    Task<bool> ScheduleTestOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound,
        TimeSpan delay);

    Task<bool?> ScheduleAsync(
        int id,
        string title,
        string body,
        DateTime at,
        RestNotificationDetails details,
        string payload);
}

/// <summary>Платформа напоминаний, недоступная без настоящего адаптера (заглушка).</summary>
public sealed class UnavailableRestNotificationPlatform : IRestNotificationPlatform
{
    private static readonly ReminderStatus UnknownStatus = new(
        ExactAlarms: true,
        NotificationsAllowed: true);

    public bool IsReady => false;

    public IReadOnlyDictionary<int, DateTime> ScheduledReminders => new Dictionary<int, DateTime>();

    public bool SupportsNativeOffer => false;

    public Task InitializeAsync(Action onOpen) => Task.CompletedTask;

    public Task ClearPreviousRunAsync(int? keepId) => Task.CompletedTask;

    public Task<int?> LaunchedReminderIdAsync() => Task.FromResult<int?>(null);

    public Task<bool> LaunchedFromNotificationAsync() => Task.FromResult(false);

    public Task<ReminderStatus> ReadStatusAsync() => Task.FromResult(UnknownStatus);

    public Task<ReminderStatus> RequestPermissionsAsync() => Task.FromResult(UnknownStatus);

    public Task<ReminderStatus> RequestExactAlarmsAsync() => Task.FromResult(UnknownStatus);

    public Task<ReminderStatus> RequestFullScreenIntentAsync() => Task.FromResult(UnknownStatus);

    public Task CancelAllAsync(int? keepId = null) => Task.CompletedTask;

    public Task CancelAsync(int id) => Task.CompletedTask;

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

    public Task<bool?> ScheduleAsync(
        int id,
        string title,
        string body,
        DateTime at,
        RestNotificationDetails details,
        string payload) => Task.FromResult<bool?>(null);
}

/// <summary>
/// Выбор платформы напоминаний по умолчанию для <see cref="RestNotifications"/>:
/// на Linux и macOS — таймеры в процессе
/// (<see cref="LinuxRestNotificationPlatform"/> и
/// <see cref="MacRestNotificationPlatform"/>), на остальных — платформа из
/// фабрики <c>nativePlatformFactory</c> (её передают голова или тест), иначе
/// запасная <see cref="UnavailableRestNotificationPlatform"/>. Desktop- и
/// Android-головы создают платформы явно и передают их в
/// <see cref="RestNotifications"/>.
/// </summary>
public static class RestNotificationPlatformSelector
{
    public static IRestNotificationPlatform Create(
        PlatformKind platform,
        Func<IRestNotificationPlatform>? nativePlatformFactory = null)
    {
        if (platform == PlatformKind.Linux)
        {
            return new LinuxRestNotificationPlatform();
        }

        if (platform == PlatformKind.MacOS)
        {
            return new MacRestNotificationPlatform();
        }

        return nativePlatformFactory?.Invoke() ?? new UnavailableRestNotificationPlatform();
    }
}
