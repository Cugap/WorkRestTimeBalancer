using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

/// <summary>
/// Явный тик часов: «продвинуть время и спроецировать» отделено от чистого
/// чтения снапшота, а очередь записи напоминаний awaitable на шве.
/// </summary>
public sealed class WorkDayEngineTickTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    /// <summary>Порт, чьи записи висят на засове до его снятия.</summary>
    private sealed class GatedReminderPort : RestReminderPort
    {
        private readonly TaskCompletionSource _gate = new();

        public List<RestReminder> Planned { get; } = new();

        public void Open() => _gate.SetResult();

        public Task CancelAllAsync(RestReminder? keep = null) => _gate.Task;

        public Task DismissAsync(RestReminder reminder) => _gate.Task;

        public async Task ScheduleAsync(RestReminder reminder)
        {
            await _gate.Task.ConfigureAwait(false);
            Planned.Add(reminder);
        }
    }

    [Fact]
    public async Task RemindersFlushed_WaitsForQueuedWrites()
    {
        var port = new GatedReminderPort();
        var engine = new WorkDayEngine(reminders: port);

        engine.StartWorkDay(At(9));
        var flush = engine.RemindersFlushed();
        Assert.False(flush.IsCompleted);

        port.Open();
        await flush;
        Assert.NotEmpty(port.Planned);
    }

    [Fact]
    public async Task RemindersFlushed_CompletesWhenNothingQueued()
    {
        var engine = new WorkDayEngine();
        await engine.RemindersFlushed();
    }

    [Fact]
    public void PeekSnapshot_DoesNotAdvanceClock()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));

        // Чтение на момент предложения не двигает часы: предложение ещё не
        // материализовано.
        var peeked = engine.PeekSnapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.Running, peeked.Phase);

        // Тот же момент явным тиком — предложение проступает.
        var ticked = engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, ticked.Phase);
    }

    [Fact]
    public async Task PeekSnapshot_DoesNotPushReminderPlan()
    {
        var port = new RecordingReminderPort();
        var engine = new WorkDayEngine(reminderLimit: 6, reminders: port);
        engine.StartWorkDay(At(9));
        await engine.RemindersFlushed();
        var afterStart = port.Planned.ToArray();
        Assert.NotEmpty(afterStart);

        // Чтение на момент предложения не перепланирует напоминания.
        engine.PeekSnapshot(At(9, 25));
        await engine.RemindersFlushed();
        Assert.Equal(afterStart, port.Planned);

        // Тик материализует предложение — раскладка уходит в порт.
        engine.Snapshot(At(9, 25));
        await engine.RemindersFlushed();
        Assert.Empty(port.Planned);
    }
}
