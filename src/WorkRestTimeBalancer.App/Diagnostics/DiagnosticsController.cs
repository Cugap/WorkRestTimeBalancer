using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Diagnostics;

/// <summary>Снимок для экрана диагностики.</summary>
public sealed record DiagnosticsSnapshot(
    WorkDaySnapshot Day,
    ReminderStatus? Permissions,
    IReadOnlyDictionary<int, DateTime> ScheduledReminders,
    bool? PlannedExactAlarms,
    bool NotificationsReady,
    bool TickerRunning,
    DateTime? LastTickAt,
    IReadOnlyList<DiagnosticsEntry> Entries);

/// <summary>
/// Собирает состояние приложения для встроенной диагностики: что
/// запланировано, что разрешено и не замораживала ли система фоновый тикер.
/// </summary>
public sealed class DiagnosticsController
{
    private readonly IReminderStatusSource? _reminderStatus;

    public DiagnosticsController(
        WorkDayEngine engine,
        IClock clock,
        DiagnosticsLog log,
        RestNotifications? notifications = null,
        IReminderStatusSource? reminderStatus = null,
        Func<bool>? tickerRunning = null,
        Func<DateTime?>? lastTickAt = null)
    {
        Engine = engine;
        Clock = clock;
        Log = log;
        Notifications = notifications;
        _reminderStatus = reminderStatus;
        TickerRunning = tickerRunning ?? (() => false);
        LastTickAt = lastTickAt ?? (() => null);
    }

    public WorkDayEngine Engine { get; }

    public IClock Clock { get; }

    public DiagnosticsLog Log { get; }

    public RestNotifications? Notifications { get; }

    public Func<bool> TickerRunning { get; }

    public Func<DateTime?> LastTickAt { get; }

    public async Task<DiagnosticsSnapshot> SnapshotAsync()
    {
        ReminderStatus? permissions = null;
        var source = _reminderStatus;
        if (source is not null)
        {
            try
            {
                permissions = await source.ReadAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                Log.Record($"не удалось прочитать доступы: {error}");
            }
        }

        var notifications = Notifications;
        return new DiagnosticsSnapshot(
            Day: Engine.Snapshot(Clock.Now()),
            Permissions: permissions,
            ScheduledReminders: notifications?.ScheduledReminders.ToDictionary(pair => pair.Key, pair => pair.Value)
                ?? new Dictionary<int, DateTime>(),
            PlannedExactAlarms: notifications?.PlannedExactAlarms,
            NotificationsReady: notifications?.IsReady ?? false,
            TickerRunning: TickerRunning(),
            LastTickAt: LastTickAt(),
            Entries: Log.Entries);
    }

    /// <summary>Запланировать тестовое уведомление. False — напоминаний в приложении нет.</summary>
    public async Task<bool> ScheduleTestNotificationAsync(TimeSpan delay)
    {
        var notifications = Notifications;
        if (notifications is null)
        {
            return false;
        }

        await notifications.ScheduleTestNotificationAsync(delay).ConfigureAwait(false);
        return true;
    }

    public Task ClearLogAsync() => Log.ClearAsync();
}
