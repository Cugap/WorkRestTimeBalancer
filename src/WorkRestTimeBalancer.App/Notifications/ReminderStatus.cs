using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Notifications;

/// <summary>Разрешение на полноэкранные уведомления (Android 14+).</summary>
public enum FullScreenIntentPermission
{
    Unknown,
    Granted,
    Denied,
}

public static class FullScreenIntentPermissions
{
    public static string Label(this FullScreenIntentPermission permission) => permission switch
    {
        FullScreenIntentPermission.Unknown => "неизвестно",
        FullScreenIntentPermission.Granted => "разрешены",
        FullScreenIntentPermission.Denied => "запрещены",
        _ => throw new ArgumentOutOfRangeException(nameof(permission)),
    };

    public static bool IsKnown(this FullScreenIntentPermission permission) =>
        permission != FullScreenIntentPermission.Unknown;

    public static bool IsGranted(this FullScreenIntentPermission permission) =>
        permission == FullScreenIntentPermission.Granted;

    public static bool IsDenied(this FullScreenIntentPermission permission) =>
        permission == FullScreenIntentPermission.Denied;

    public static string? Explanation(this FullScreenIntentPermission permission) => permission switch
    {
        FullScreenIntentPermission.Unknown => null,
        FullScreenIntentPermission.Granted =>
            "Строгий режим сможет разбудить заблокированный экран: " +
            "разрешение на полноэкранные уведомления выдано",
        FullScreenIntentPermission.Denied =>
            "Строгий режим не сможет разбудить заблокированный экран: " +
            "нет разрешения на полноэкранные уведомления",
        _ => throw new ArgumentOutOfRangeException(nameof(permission)),
    };
}

/// <summary>
/// Разрешения, от которых зависят напоминания. Значение null у разрешения
/// означает «не применимо на этой платформе»: экраны разрешений и диагностики
/// рендерят из самих значений, выдуманные granted-заполнители не нужны.
/// </summary>
public sealed record ReminderStatus(
    bool? ExactAlarms,
    bool? NotificationsAllowed)
{
    public FullScreenIntentPermission FullScreenIntent { get; init; } = FullScreenIntentPermission.Unknown;

    public bool? BatteryOptimizationsIgnored { get; init; }

    public bool OnlyWhileRunning { get; init; }

    public bool OemBackgroundHint { get; init; }

    /// <summary>
    /// Честный статус платформы без Android-разрешений (точные будильники,
    /// полноэкранные уведомления, оптимизация батареи): значения — null,
    /// а не выдуманные granted.
    /// </summary>
    public static ReminderStatus NotApplicable(bool onlyWhileRunning = false) =>
        new(ExactAlarms: null, NotificationsAllowed: null)
        {
            OnlyWhileRunning = onlyWhileRunning,
        };
}

/// <summary>Источник состояния разрешений напоминаний.</summary>
public interface IReminderStatusSource
{
    Task<ReminderStatus> ReadAsync();

    Task<ReminderStatus> RequestExactAlarmsAsync();

    Task<ReminderStatus> RequestFullScreenIntentAsync();
}

/// <summary>Доступ, которого не хватает действующему строгому режиму.</summary>
public sealed class CapabilityProblem
{
    public CapabilityProblem(
        string id,
        string title,
        string consequence,
        Func<Task<ReminderStatus>>? request = null)
    {
        Id = id;
        Title = title;
        Consequence = consequence;
        Request = request;
    }

    public string Id { get; }

    public string Title { get; }

    public string Consequence { get; }

    /// <summary>Запрос разрешения у системы; null — исправляется вручную.</summary>
    public Func<Task<ReminderStatus>>? Request { get; }
}

public static class ReminderStatusCapabilities
{
    /// <summary>
    /// Доступы, которых не хватает строгому режиму: проблема только там, где
    /// разрешение применимо и явно запрещено; null-значения неприменимой
    /// платформы проблемами не считаются.
    /// </summary>
    public static IReadOnlyList<CapabilityProblem> CapabilityProblems(
        this ReminderStatus status,
        IReminderStatusSource source)
    {
        var problems = new List<CapabilityProblem>();
        if (status.NotificationsAllowed == false)
        {
            problems.Add(new CapabilityProblem(
                id: "notifications",
                title: "Уведомления запрещены",
                consequence:
                    "Напоминания не приходят, поэтому строгий режим не сможет " +
                    "предложить отдых. Разрешите уведомления в настройках Android."));
        }

        if (status.ExactAlarms == false)
        {
            problems.Add(new CapabilityProblem(
                id: "exactAlarms",
                title: "Нет точных будильников",
                consequence:
                    "Система может задержать напоминание, и отдых начнётся не вовремя.",
                request: source.RequestExactAlarmsAsync));
        }

        if (status.FullScreenIntent.IsDenied())
        {
            problems.Add(new CapabilityProblem(
                id: "fullScreenIntent",
                title: "Нет полноэкранных уведомлений",
                consequence:
                    "Строгий режим не разбудит заблокированный экран: останется " +
                    "только обычное уведомление.",
                request: source.RequestFullScreenIntentAsync));
        }

        if (status.BatteryOptimizationsIgnored == false)
        {
            problems.Add(new CapabilityProblem(
                id: "battery",
                title: "Включена оптимизация батареи",
                consequence:
                    "Система может заморозить приложение в фоне, и отдых не начнётся " +
                    "сам. Отключите оптимизацию для приложения в настройках батареи."));
        }

        return problems;
    }
}
