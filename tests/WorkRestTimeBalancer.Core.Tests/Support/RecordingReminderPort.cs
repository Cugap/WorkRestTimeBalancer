using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.Core.Tests;

/// <summary>
/// Порт, который запоминает ровно то, что ядро ему передало: после каждого
/// планирования список равен последней раскладке.
/// </summary>
internal sealed class RecordingReminderPort : RestReminderPort
{
    public List<RestReminder> Planned { get; } = new();

    public List<RestReminder> Dismissed { get; } = new();

    /// <summary>Напоминание, которое последняя отмена попросила сохранить.</summary>
    public RestReminder? LastKept { get; set; }

    public int CancelAllCalls { get; set; }

    public Task CancelAllAsync(RestReminder? keep = null)
    {
        CancelAllCalls++;
        LastKept = keep;
        Planned.Clear();
        return Task.CompletedTask;
    }

    public Task DismissAsync(RestReminder reminder)
    {
        Dismissed.Add(reminder);
        return Task.CompletedTask;
    }

    public Task ScheduleAsync(RestReminder reminder)
    {
        Planned.Add(reminder);
        return Task.CompletedTask;
    }
}
