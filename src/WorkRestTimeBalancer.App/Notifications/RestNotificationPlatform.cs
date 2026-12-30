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

/// <summary>
/// Намерение напоминания: какой отдых предложить, какой текст показать, в какой
/// момент и со звуком ли. Каждый адаптер платформы строит из намерения свои
/// детали — вызывающий код платформенные формы не собирает.
/// </summary>
public sealed record RestNotificationIntent(
    RestKind Kind,
    string Title,
    string Body,
    DateTime At,
    bool PlaySound);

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

    Task CancelAllAsync(int? keepId = null);

    Task CancelAsync(int id);

    bool IsReady { get; }

    IReadOnlyDictionary<int, DateTime> ScheduledReminders { get; }

    /// <summary>
    /// Записать напоминание на момент из намерения. Точность: true — точное,
    /// false — неточное (бывает только на Android), null — не записано.
    /// </summary>
    Task<bool?> ScheduleAsync(int id, RestNotificationIntent intent, string payload);
}

/// <summary>
/// Android-специфичные возможности платформы напоминаний: нативное предложение
/// с полноэкранным намерением, тестовое предложение и запросы Android-
/// разрешений. Реализует их только Android-адаптер; обращаются к ним только
/// когда они есть.
/// </summary>
public interface IAndroidRestNotificationPlatform
{
    bool SupportsNativeOffer { get; }

    Task<ReminderStatus> RequestExactAlarmsAsync();

    Task<ReminderStatus> RequestFullScreenIntentAsync();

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
}

/// <summary>Платформа напоминаний, недоступная без настоящего адаптера (заглушка).</summary>
public sealed class UnavailableRestNotificationPlatform : IRestNotificationPlatform
{
    private static readonly ReminderStatus UnknownStatus = ReminderStatus.NotApplicable();

    public bool IsReady => false;

    public IReadOnlyDictionary<int, DateTime> ScheduledReminders => new Dictionary<int, DateTime>();

    public Task InitializeAsync(Action onOpen) => Task.CompletedTask;

    public Task ClearPreviousRunAsync(int? keepId) => Task.CompletedTask;

    public Task<int?> LaunchedReminderIdAsync() => Task.FromResult<int?>(null);

    public Task<bool> LaunchedFromNotificationAsync() => Task.FromResult(false);

    public Task<ReminderStatus> ReadStatusAsync() => Task.FromResult(UnknownStatus);

    public Task<ReminderStatus> RequestPermissionsAsync() => Task.FromResult(UnknownStatus);

    public Task CancelAllAsync(int? keepId = null) => Task.CompletedTask;

    public Task CancelAsync(int id) => Task.CompletedTask;

    public Task<bool?> ScheduleAsync(int id, RestNotificationIntent intent, string payload) =>
        Task.FromResult<bool?>(null);
}

/// <summary>
/// Выбор платформы напоминаний по умолчанию для <see cref="RestNotifications"/>:
/// на Linux и macOS — таймеры в процессе
/// (<see cref="InProcessRestNotificationPlatform"/>), на остальных — платформа
/// из фабрики <c>nativePlatformFactory</c> (её передают голова или тест), иначе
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
        if (platform is PlatformKind.Linux or PlatformKind.MacOS)
        {
            return new InProcessRestNotificationPlatform();
        }

        return nativePlatformFactory?.Invoke() ?? new UnavailableRestNotificationPlatform();
    }
}
