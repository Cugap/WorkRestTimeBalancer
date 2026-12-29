using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class WorkDayTest
{
    /// <summary>Часы, которые двигаются только по команде теста: реальное время не читается.</summary>
    private sealed class FakeClock
    {
        private DateTime _now;

        public FakeClock(DateTime? start = null) => _now = start ?? At(9);

        public DateTime Now => _now;

        public DateTime Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    private FakeClock _clock = new();
    private readonly WorkDayEngine _engine = new(
        settings: new RhythmSettings(
            shortRestInterval: TimeSpan.FromHours(12),
            longRestInterval: TimeSpan.FromHours(12)));

    private static RejectionReason Rejection(WorkDayCommandResult result) =>
        Assert.IsType<WorkDayCommandRejected>(result).Reason;

    [Fact]
    public void NotStarted_PhaseNotStarted_OnlyStartAvailable_ShowsRemainingWindow()
    {
        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.NotStarted, snapshot.Phase);
        Assert.Equal(new[] { WorkDayCommand.Start }, snapshot.AvailableCommands);
        Assert.Equal(TimeSpan.FromHours(9), snapshot.RemainingInWorkWindow);
        Assert.Empty(snapshot.Events);
    }

    [Fact]
    public void Start_TransitionsToRunning_TimeCounts()
    {
        Assert.IsType<WorkDayCommandAccepted>(_engine.StartWorkDay(_clock.Now));

        _clock.Advance(TimeSpan.FromMinutes(10));
        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            snapshot.AvailableCommands);
        Assert.Equal(new TimeSpan(3, 50, 0), snapshot.UntilNextRest);
        Assert.Equal(new TimeSpan(8, 50, 0), snapshot.RemainingInWorkWindow);
        Assert.Equal(At(9), snapshot.StartedAt);
        Assert.Equal(new[] { WorkDayEvent.Started(At(9)) }, snapshot.Events);
    }

    [Fact]
    public void Start_RepeatedStart_RejectedWithoutStateChange()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromMinutes(10));

        var result = _engine.StartWorkDay(_clock.Now);

        Assert.Equal(RejectionReason.WorkDayAlreadyInProgress, Rejection(result));
        var snapshot = _engine.Snapshot(_clock.Now);
        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(new TimeSpan(3, 50, 0), snapshot.UntilNextRest);
        Assert.Equal(new[] { WorkDayEvent.Started(At(9)) }, snapshot.Events);
    }

    [Fact]
    public void Pause_FreezesCountdownToRest()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromMinutes(10));

        Assert.IsType<WorkDayCommandAccepted>(_engine.Pause(_clock.Now));
        _clock.Advance(TimeSpan.FromMinutes(30));
        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Paused, snapshot.Phase);
        Assert.Equal(
            new[] { WorkDayCommand.Resume, WorkDayCommand.Finish },
            snapshot.AvailableCommands);
        Assert.Equal(new TimeSpan(3, 50, 0), snapshot.UntilNextRest);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.Paused(At(9, 10)),
            },
            snapshot.Events);
    }

    [Fact]
    public void Resume_ContinuesCountdownToRest()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromMinutes(10));
        _engine.Pause(_clock.Now);
        _clock.Advance(TimeSpan.FromMinutes(30));

        Assert.IsType<WorkDayCommandAccepted>(_engine.Resume(_clock.Now));
        _clock.Advance(TimeSpan.FromMinutes(5));
        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(new TimeSpan(3, 15, 0), snapshot.UntilNextRest);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.Paused(At(9, 10)),
                WorkDayEvent.Resumed(At(9, 40)),
            },
            snapshot.Events);
    }

    [Fact]
    public void Pause_BeforeDayStarted_Rejected()
    {
        var result = _engine.Pause(_clock.Now);

        Assert.Equal(RejectionReason.WorkDayNotStarted, Rejection(result));
        Assert.Equal(WorkDayPhase.NotStarted, _engine.Snapshot(_clock.Now).Phase);
    }

    [Fact]
    public void Resume_RunningDay_Rejected()
    {
        _engine.StartWorkDay(_clock.Now);

        var result = _engine.Resume(_clock.Now);

        Assert.Equal(RejectionReason.WorkDayNotPaused, Rejection(result));
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(_clock.Now).Phase);
    }

    [Fact]
    public void WorkWindowEnd_DayFinishesItself_TimeStops()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(10));

        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(At(18), snapshot.FinishedAt);
        Assert.Equal(TimeSpan.Zero, snapshot.RemainingInWorkWindow);
        Assert.Empty(snapshot.AvailableCommands);
        Assert.Equal(
            WorkDayEvent.Finished(At(18), WorkDayFinishReason.WorkWindowEnded),
            snapshot.Events[^1]);
    }

    [Fact]
    public void WorkWindowEnd_AutoFinishWrittenToJournalOnce()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(10));

        _engine.Snapshot(_clock.Now);
        _engine.Snapshot(_clock.Now);

        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.Finished(At(18), WorkDayFinishReason.WorkWindowEnded),
            },
            _engine.Snapshot(_clock.Now).Events);
    }

    [Fact]
    public void WorkWindowEnd_WhilePaused_AlsoFinishesDay()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(1));
        _engine.Pause(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(10));

        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(At(18), snapshot.FinishedAt);
    }

    [Fact]
    public void WorkWindowEnd_CommandAfterEnd_RejectedAsFinishedDay()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(10));

        var result = _engine.Pause(_clock.Now);

        Assert.Equal(RejectionReason.WorkDayAlreadyFinished, Rejection(result));
    }

    [Fact]
    public void WorkWindowEnd_StartAfterEnd_RejectedWithReason()
    {
        _clock.Advance(TimeSpan.FromHours(12));

        var snapshot = _engine.Snapshot(_clock.Now);
        Assert.Empty(snapshot.AvailableCommands);
        Assert.Equal(TimeSpan.Zero, snapshot.RemainingInWorkWindow);

        var result = _engine.StartWorkDay(_clock.Now);
        Assert.Equal(RejectionReason.OutsideWorkWindow, Rejection(result));
        Assert.Equal(WorkDayPhase.NotStarted, _engine.Snapshot(_clock.Now).Phase);
    }

    [Fact]
    public void WorkWindow_StartBeforeWindow_RejectedWithReason()
    {
        _clock = new FakeClock(At(8));

        var result = _engine.StartWorkDay(_clock.Now);

        Assert.Equal(RejectionReason.OutsideWorkWindow, Rejection(result));
    }

    [Fact]
    public void SameDay_AfterManualFinish_DayCanStartAgain()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(1));
        _engine.FinishWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(1));

        Assert.IsType<WorkDayCommandAccepted>(_engine.StartWorkDay(_clock.Now));
        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(TimeSpan.FromHours(7), snapshot.RemainingInWorkWindow);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.Finished(At(10), WorkDayFinishReason.Manual),
                WorkDayEvent.Started(At(11)),
            },
            snapshot.Events);
    }

    [Fact]
    public void NextCalendarDay_RemainingWindowCountedFromNewDay()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(1));
        _engine.FinishWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(23));

        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(TimeSpan.FromHours(9), snapshot.RemainingInWorkWindow);
        Assert.Equal(new[] { WorkDayCommand.Start }, snapshot.AvailableCommands);
    }

    [Fact]
    public void NextCalendarDay_DayClosedByWindowEnd_ShowsNewWindowNextDay()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromHours(24));

        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(TimeSpan.FromHours(9), snapshot.RemainingInWorkWindow);
    }

    [Fact]
    public void ManualFinish_FixesPhaseAndFinishTime()
    {
        _engine.StartWorkDay(_clock.Now);
        _clock.Advance(TimeSpan.FromMinutes(10));
        _engine.Pause(_clock.Now);
        _clock.Advance(TimeSpan.FromMinutes(20));
        _engine.Resume(_clock.Now);
        _clock.Advance(TimeSpan.FromMinutes(5));

        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishWorkDay(_clock.Now));
        _clock.Advance(TimeSpan.FromMinutes(30));
        var snapshot = _engine.Snapshot(_clock.Now);

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(new[] { WorkDayCommand.Start }, snapshot.AvailableCommands);
        Assert.Equal(At(9, 35), snapshot.FinishedAt);
        Assert.Equal(new TimeSpan(7, 55, 0), snapshot.RemainingInWorkWindow);
        Assert.Equal(
            WorkDayEvent.Finished(At(9, 35), WorkDayFinishReason.Manual),
            snapshot.Events[^1]);
    }

    [Fact]
    public void ManualFinish_NotStartedDay_Rejected()
    {
        var result = _engine.FinishWorkDay(_clock.Now);

        Assert.Equal(RejectionReason.WorkDayNotStarted, Rejection(result));
    }

    [Fact]
    public void ManualFinish_RepeatedFinish_Rejected()
    {
        _engine.StartWorkDay(_clock.Now);
        _engine.FinishWorkDay(_clock.Now);

        var result = _engine.FinishWorkDay(_clock.Now);

        Assert.Equal(RejectionReason.WorkDayAlreadyFinished, Rejection(result));
        Assert.Equal(WorkDayPhase.Finished, _engine.Snapshot(_clock.Now).Phase);
    }
}
