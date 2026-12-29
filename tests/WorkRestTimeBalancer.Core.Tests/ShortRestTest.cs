using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class ShortRestTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    private readonly WorkDayEngine _engine = new();

    private static RejectionReason Rejection(WorkDayCommandResult result) =>
        Assert.IsType<WorkDayCommandRejected>(result).Reason;

    [Fact]
    public void RestOffer_AtRestMoment_OffersShortRest()
    {
        _engine.StartWorkDay(At(9));

        var before = _engine.Snapshot(At(9, 24, 59));
        Assert.Equal(WorkDayPhase.Running, before.Phase);
        Assert.Equal(TimeSpan.FromSeconds(1), before.UntilNextRest);
        Assert.Null(before.RestKind);

        var offered = _engine.Snapshot(At(9, 25));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Short, offered.RestKind);
        Assert.Equal(TimeSpan.Zero, offered.UntilNextRest);
        Assert.Null(offered.NextRestAt);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.StartRest,
                WorkDayCommand.SkipRest,
                WorkDayCommand.PostponeRest,
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            offered.AvailableCommands);
        Assert.Equal(
            WorkDayEvent.RestOffered(
                At(9, 25),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3)),
            offered.Events[^1]);
    }

    [Fact]
    public void RestOffer_WhileOffered_UntilNextRestIsZero()
    {
        _engine.StartWorkDay(At(9));

        var snapshot = _engine.Snapshot(At(9, 30));

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(TimeSpan.Zero, snapshot.UntilNextRest);
    }

    [Fact]
    public void RestOffer_WrittenToJournalOnce()
    {
        _engine.StartWorkDay(At(9));

        _engine.Snapshot(At(9, 25));
        _engine.Snapshot(At(9, 26));
        var events = _engine.Snapshot(At(9, 27)).Events;

        Assert.Single(events, message => message.Type == WorkDayEventType.RestOffered);
    }

    [Fact]
    public void RestOffer_LongTickGap_DoesNotQueueRests()
    {
        _engine.StartWorkDay(At(9));

        var snapshot = _engine.Snapshot(At(10));

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Single(
            snapshot.Events,
            message => message.Type == WorkDayEventType.RestOffered);
    }

    [Fact]
    public void StartRest_StartsRestTimerAndFreezesWorkTime()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 27));

        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(At(9, 27)));
        var started = _engine.Snapshot(At(9, 27));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Short, started.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(3), started.RemainingRest);
        Assert.Null(started.UntilNextRest);
        Assert.Null(started.NextRestAt);
        Assert.Null(started.WorkIntervalStartedAt);
        Assert.Equal(
            new[] { WorkDayCommand.FinishRest, WorkDayCommand.Finish },
            started.AvailableCommands);
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(9, 27),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3)),
            started.Events[^1]);

        var oneMinuteLater = _engine.Snapshot(At(9, 28));

        Assert.Equal(TimeSpan.FromMinutes(2), oneMinuteLater.RemainingRest);
    }

    [Fact]
    public void RestEndsByItself_NewWorkIntervalStarts()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));

        var afterRest = _engine.Snapshot(At(9, 28));

        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Null(afterRest.RestKind);
        Assert.Null(afterRest.RemainingRest);
        Assert.Equal(TimeSpan.FromMinutes(25), afterRest.UntilNextRest);
        Assert.Equal(At(9, 53), afterRest.NextRestAt);
        Assert.Equal(At(9, 28), afterRest.WorkIntervalStartedAt);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.RestOffered(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestStarted(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestFinished(
                    At(9, 28),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3),
                    actualDuration: TimeSpan.FromMinutes(3)),
            },
            afterRest.Events);
    }

    [Fact]
    public void RestInterval_CountedFromRestEnd_NotFromTick()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));

        var snapshot = _engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(At(9, 53), snapshot.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(13), snapshot.UntilNextRest);
    }

    [Fact]
    public void FinishWorkDay_DuringRest_InterruptsRest()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));

        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishWorkDay(At(9, 26)));
        var snapshot = _engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Null(snapshot.RemainingRest);
        Assert.Null(snapshot.RestKind);
    }

    [Fact]
    public void FinishRestNow_StartsNewWorkIntervalImmediately()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));

        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishRest(At(9, 26)));
        var snapshot = _engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Null(snapshot.RestKind);
        Assert.Null(snapshot.RemainingRest);
        Assert.Empty(snapshot.Exercises);
        Assert.Equal(At(9, 26), snapshot.WorkIntervalStartedAt);
        Assert.Equal(At(9, 51), snapshot.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(25), snapshot.UntilNextRest);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            snapshot.AvailableCommands);
    }

    [Fact]
    public void FinishRestEarly_WrittenToJournalWithReasonAndDuration()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));
        _engine.FinishRest(At(9, 26));

        var snapshot = _engine.Snapshot(At(9, 26));
        var expected = WorkDayEvent.RestFinished(
            At(9, 26),
            RestKind.Short,
            restFinishReason: RestFinishReason.Early,
            plannedDuration: TimeSpan.FromMinutes(3),
            actualDuration: TimeSpan.FromMinutes(1));

        Assert.Equal(expected, snapshot.LastRestFinished);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.RestOffered(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestStarted(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                expected,
            },
            snapshot.Events);
    }

    [Fact]
    public void NaturalRestFinish_MarksPlannedAndActualDuration()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));

        var lastRest = _engine.Snapshot(At(9, 28)).LastRestFinished!;

        Assert.Equal(RestFinishReason.Natural, lastRest.RestFinishReason);
        Assert.Equal(TimeSpan.FromMinutes(3), lastRest.PlannedDuration);
        Assert.Equal(TimeSpan.FromMinutes(3), lastRest.ActualDuration);
    }

    [Fact]
    public void AfterEarlyRestFinish_NextRestComesByRhythm()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));
        _engine.FinishRest(At(9, 26));

        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(At(9, 50, 59)).Phase);
        Assert.Equal(WorkDayPhase.RestOffered, _engine.Snapshot(At(9, 51)).Phase);
    }

    [Fact]
    public void FinishRest_WhenNotResting_Rejected()
    {
        _engine.StartWorkDay(At(9));

        Assert.Equal(
            RejectionReason.RestNotInProgress,
            Rejection(_engine.FinishRest(At(9, 10))));
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(At(9, 10)).Phase);

        _engine.Snapshot(At(9, 25));

        Assert.Equal(
            RejectionReason.RestNotInProgress,
            Rejection(_engine.FinishRest(At(9, 26))));
        Assert.Equal(WorkDayPhase.RestOffered, _engine.Snapshot(At(9, 26)).Phase);
    }

    [Fact]
    public void FinishRest_EarlyAfterWindowEnd_ClosesDay()
    {
        _engine.StartWorkDay(At(17, 30));
        _engine.Snapshot(At(17, 55));
        _engine.StartRest(At(17, 58));

        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishRest(At(18, 0, 30)));
        var snapshot = _engine.Snapshot(At(18, 0, 30));

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(At(18), snapshot.FinishedAt);
        Assert.Null(snapshot.RemainingRest);
        Assert.Equal(
            WorkDayEvent.RestFinished(
                At(18, 0, 30),
                RestKind.Short,
                restFinishReason: RestFinishReason.Early,
                plannedDuration: TimeSpan.FromMinutes(3),
                actualDuration: new TimeSpan(0, 2, 30)),
            snapshot.LastRestFinished);
    }

    [Fact]
    public void FinishWorkDay_DuringRest_WritesRestEnd()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));
        _engine.FinishWorkDay(At(9, 26));

        var snapshot = _engine.Snapshot(At(9, 26));
        var expected = WorkDayEvent.RestFinished(
            At(9, 26),
            RestKind.Short,
            restFinishReason: RestFinishReason.WorkDayEnded,
            plannedDuration: TimeSpan.FromMinutes(3),
            actualDuration: TimeSpan.FromMinutes(1));

        Assert.Equal(expected, snapshot.LastRestFinished);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.RestOffered(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestStarted(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                expected,
                WorkDayEvent.Finished(At(9, 26), WorkDayFinishReason.Manual),
            },
            snapshot.Events);
    }

    [Fact]
    public void SkipRest_StartsNewWorkIntervalImmediately()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));

        Assert.IsType<WorkDayCommandAccepted>(_engine.SkipRest(At(9, 26)));
        var snapshot = _engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Null(snapshot.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(25), snapshot.UntilNextRest);
        Assert.Equal(At(9, 51), snapshot.NextRestAt);
        Assert.Equal(At(9, 26), snapshot.WorkIntervalStartedAt);
        Assert.Equal(
            WorkDayEvent.RestSkipped(
                At(9, 26),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3)),
            snapshot.Events[^1]);
    }

    [Fact]
    public void SkippedRest_NotOfferedAgain_NoDebtAccumulates()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.SkipRest(At(9, 25));

        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(At(9, 30)).Phase);
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(At(9, 49, 59)).Phase);
        Assert.Equal(WorkDayPhase.RestOffered, _engine.Snapshot(At(9, 50)).Phase);
    }

    [Fact]
    public void RestCommands_StartAndSkipWithoutOffer_Rejected()
    {
        _engine.StartWorkDay(At(9));

        Assert.Equal(RejectionReason.RestNotOffered, Rejection(_engine.StartRest(At(9, 10))));
        Assert.Equal(RejectionReason.RestNotOffered, Rejection(_engine.SkipRest(At(9, 10))));
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(At(9, 10)).Phase);
    }

    [Fact]
    public void DuringRest_PauseAndRepeatedStart_Rejected()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));

        Assert.Equal(RejectionReason.RestInProgress, Rejection(_engine.Pause(At(9, 26))));
        Assert.Equal(RejectionReason.RestInProgress, Rejection(_engine.StartRest(At(9, 26))));
        var snapshot = _engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(TimeSpan.FromMinutes(2), snapshot.RemainingRest);
    }

    [Fact]
    public void StartNewWorkDay_DuringRest_Rejected()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.StartRest(At(9, 25));

        Assert.Equal(
            RejectionReason.WorkDayAlreadyInProgress,
            Rejection(_engine.StartWorkDay(At(9, 26))));
    }

    [Fact]
    public void Pause_ShiftsNextRestByItsDuration()
    {
        _engine.StartWorkDay(At(9));
        _engine.Pause(At(9, 10));
        _engine.Resume(At(9, 30));

        var snapshot = _engine.Snapshot(At(9, 30));

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(At(9, 45), snapshot.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(15), snapshot.UntilNextRest);
        Assert.Equal(At(9), snapshot.WorkIntervalStartedAt);
    }

    [Fact]
    public void Paused_CountdownToRestIsFrozen()
    {
        _engine.StartWorkDay(At(9));
        _engine.Pause(At(9, 10));

        var early = _engine.Snapshot(At(9, 12));
        var late = _engine.Snapshot(At(9, 40));

        Assert.Equal(TimeSpan.FromMinutes(15), early.UntilNextRest);
        Assert.Equal(TimeSpan.FromMinutes(15), late.UntilNextRest);
        Assert.Equal(WorkDayPhase.Paused, late.Phase);
        Assert.Null(late.RestKind);
    }

    [Fact]
    public void OfferedRest_WhilePaused_WaitsForResume()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
        _engine.Pause(At(9, 26));

        var paused = _engine.Snapshot(At(9, 30));

        Assert.Equal(WorkDayPhase.Paused, paused.Phase);
        Assert.Equal(RestKind.Short, paused.RestKind);
        Assert.Equal(TimeSpan.Zero, paused.UntilNextRest);

        Assert.IsType<WorkDayCommandAccepted>(_engine.Resume(At(9, 40)));
        var resumed = _engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.RestOffered, resumed.Phase);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.StartRest,
                WorkDayCommand.SkipRest,
                WorkDayCommand.PostponeRest,
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            resumed.AvailableCommands);
        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(At(9, 41)));
        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(At(9, 41)).Phase);
    }

    [Fact]
    public void RestBeyondWindowEnd_NotOffered()
    {
        _engine.StartWorkDay(At(17, 40));

        var snapshot = _engine.Snapshot(At(17, 40));

        Assert.Null(snapshot.NextRestAt);
        Assert.Null(snapshot.UntilNextRest);

        var atWindowEnd = _engine.Snapshot(At(18));

        Assert.Equal(WorkDayPhase.Finished, atWindowEnd.Phase);
        Assert.Null(atWindowEnd.RestKind);
    }

    [Fact]
    public void Pause_CanShiftRestBeyondWindowEnd()
    {
        _engine.StartWorkDay(At(17));
        _engine.Pause(At(17, 10));
        _engine.Resume(At(17, 50));

        Assert.Null(_engine.Snapshot(At(17, 50)).UntilNextRest);
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(At(17, 59)).Phase);
        Assert.Equal(WorkDayPhase.Finished, _engine.Snapshot(At(18)).Phase);
    }

    [Fact]
    public void RestPlaysOutBeyondWindowEnd_DayClosesByWindow()
    {
        _engine.StartWorkDay(At(17, 30));
        _engine.Snapshot(At(17, 55));
        _engine.StartRest(At(17, 58));

        var duringRest = _engine.Snapshot(At(18));
        Assert.Equal(WorkDayPhase.Resting, duringRest.Phase);
        Assert.Equal(TimeSpan.FromMinutes(1), duringRest.RemainingRest);

        var afterRest = _engine.Snapshot(At(18, 1));

        Assert.Equal(WorkDayPhase.Finished, afterRest.Phase);
        Assert.Equal(At(18), afterRest.FinishedAt);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(17, 30)),
                WorkDayEvent.RestOffered(
                    At(17, 55),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestStarted(
                    At(17, 58),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.Finished(At(18), WorkDayFinishReason.WorkWindowEnded),
                WorkDayEvent.RestFinished(
                    At(18, 1),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3),
                    actualDuration: TimeSpan.FromMinutes(3)),
            },
            afterRest.Events);
    }

    [Fact]
    public void ShortRestMoment_CountedFromWorkDayStart()
    {
        _engine.StartWorkDay(At(9));

        var snapshot = _engine.Snapshot(At(9));

        Assert.Equal(TimeSpan.FromMinutes(25), snapshot.UntilNextRest);
        Assert.Equal(At(9, 25), snapshot.NextRestAt);
        Assert.Null(snapshot.RestKind);
    }

    [Fact]
    public void ShortRestMoment_CountedFromActualStart_NotWindowStart()
    {
        _engine.StartWorkDay(At(9, 7));

        var snapshot = _engine.Snapshot(At(9, 20));

        Assert.Equal(TimeSpan.FromMinutes(12), snapshot.UntilNextRest);
        Assert.Equal(At(9, 32), snapshot.NextRestAt);
    }

    [Fact]
    public void BeforeStartAndAfterFinish_RestNotScheduled()
    {
        Assert.Null(_engine.Snapshot(At(9)).UntilNextRest);
        Assert.Null(_engine.Snapshot(At(9)).NextRestAt);

        _engine.StartWorkDay(At(9));
        _engine.FinishWorkDay(At(9, 10));
        var snapshot = _engine.Snapshot(At(9, 10));

        Assert.Null(snapshot.UntilNextRest);
        Assert.Null(snapshot.NextRestAt);
        Assert.Null(snapshot.RestKind);
    }
}
