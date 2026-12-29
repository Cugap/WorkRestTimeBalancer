using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class PostponeTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    private readonly WorkDayEngine _engine = new();

    private static RejectionReason Rejection(WorkDayCommandResult result) =>
        Assert.IsType<WorkDayCommandRejected>(result).Reason;

    /// <summary>День начат в 9:00, первое предложение отдыха показано в 9:25.</summary>
    private void OfferFirstRest()
    {
        _engine.StartWorkDay(At(9));
        _engine.Snapshot(At(9, 25));
    }

    /// <summary>Предложение отдыха показано, отложено дважды и снова показано в 9:35.</summary>
    private void PostponeTwice()
    {
        OfferFirstRest();
        _engine.PostponeRest(At(9, 25));
        _engine.Snapshot(At(9, 30));
        _engine.PostponeRest(At(9, 30));
        _engine.Snapshot(At(9, 35));
    }

    [Fact]
    public void Postpone_ReturnsOfferInFiveMinutes_WorkContinues()
    {
        _engine.StartWorkDay(At(9));

        var offered = _engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(2, offered.RemainingPostponements);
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

        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(9, 25)));
        var postponed = _engine.Snapshot(At(9, 25));

        Assert.Equal(WorkDayPhase.Running, postponed.Phase);
        Assert.Null(postponed.RestKind);
        Assert.Equal(At(9, 30), postponed.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(5), postponed.UntilNextRest);
        Assert.Equal(1, postponed.RemainingPostponements);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            postponed.AvailableCommands);
        Assert.Equal(
            WorkDayEvent.RestPostponed(
                At(9, 25),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3)),
            postponed.Events[^1]);

        var countdown = _engine.Snapshot(At(9, 29, 59));
        Assert.Equal(WorkDayPhase.Running, countdown.Phase);
        Assert.Equal(TimeSpan.FromSeconds(1), countdown.UntilNextRest);

        var shown = _engine.Snapshot(At(9, 30));
        Assert.Equal(WorkDayPhase.RestOffered, shown.Phase);
        Assert.Equal(TimeSpan.Zero, shown.UntilNextRest);
        Assert.Null(shown.NextRestAt);
        Assert.Equal(1, shown.RemainingPostponements);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.RestOffered(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestOffered(
                    At(9, 30),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
            },
            shown.Events.Where(message => message.Type == WorkDayEventType.RestOffered).ToArray());
    }

    [Fact]
    public void AfterTwoPostponements_OnlyStartAndSkipRemain()
    {
        OfferFirstRest();
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(9, 25)));
        _engine.Snapshot(At(9, 30));
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(9, 30)));

        var postponed = _engine.Snapshot(At(9, 30));
        Assert.Equal(WorkDayPhase.Running, postponed.Phase);
        Assert.Equal(At(9, 35), postponed.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(5), postponed.UntilNextRest);
        Assert.Equal(0, postponed.RemainingPostponements);

        var offered = _engine.Snapshot(At(9, 35));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(0, offered.RemainingPostponements);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.StartRest,
                WorkDayCommand.SkipRest,
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            offered.AvailableCommands);
    }

    [Fact]
    public void ThirdPostponement_RejectedWithoutStateChange()
    {
        PostponeTwice();

        Assert.Equal(
            RejectionReason.PostponeLimitReached,
            Rejection(_engine.PostponeRest(At(9, 36))));
        var after = _engine.Snapshot(At(9, 36));

        Assert.Equal(WorkDayPhase.RestOffered, after.Phase);
        Assert.Null(after.NextRestAt);
        Assert.Equal(TimeSpan.Zero, after.UntilNextRest);
        Assert.Equal(0, after.RemainingPostponements);
        Assert.Equal(
            2,
            after.Events.Count(message => message.Type == WorkDayEventType.RestPostponed));
        Assert.Equal(
            WorkDayEvent.RestOffered(
                At(9, 35),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3)),
            after.Events[^1]);
    }

    [Fact]
    public void Counter_ResetsWhenRestStarted()
    {
        PostponeTwice();

        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(At(9, 35)));
        var started = _engine.Snapshot(At(9, 35));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(2, started.RemainingPostponements);

        var finished = _engine.Snapshot(At(9, 38));

        Assert.Equal(WorkDayPhase.Running, finished.Phase);
        Assert.Equal(2, finished.RemainingPostponements);
        Assert.Equal(At(10, 3), finished.NextRestAt);

        var offeredAgain = _engine.Snapshot(At(10, 3));

        Assert.Equal(WorkDayPhase.RestOffered, offeredAgain.Phase);
        Assert.Equal(2, offeredAgain.RemainingPostponements);
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(10, 3)));
    }

    [Fact]
    public void Counter_ResetsWhenRestSkipped()
    {
        PostponeTwice();

        Assert.IsType<WorkDayCommandAccepted>(_engine.SkipRest(At(9, 35)));
        var skipped = _engine.Snapshot(At(9, 35));

        Assert.Equal(WorkDayPhase.Running, skipped.Phase);
        Assert.Equal(2, skipped.RemainingPostponements);
        Assert.Equal(At(10), skipped.NextRestAt);

        var offered = _engine.Snapshot(At(10));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(2, offered.RemainingPostponements);
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(10)));
        Assert.Equal(1, _engine.Snapshot(At(10)).RemainingPostponements);
    }

    [Fact]
    public void Counter_ResetsOnEarlyRestFinish()
    {
        PostponeTwice();

        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(At(9, 35)));
        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishRest(At(9, 36)));

        var early = _engine.Snapshot(At(9, 36));

        Assert.Equal(WorkDayPhase.Running, early.Phase);
        Assert.Equal(2, early.RemainingPostponements);
        Assert.Equal(At(10, 1), early.NextRestAt);

        var offered = _engine.Snapshot(At(10, 1));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(2, offered.RemainingPostponements);
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(10, 1)));
        Assert.Equal(1, _engine.Snapshot(At(10, 1)).RemainingPostponements);
    }

    [Fact]
    public void Counter_ResetsWhenWorkDayFinished()
    {
        PostponeTwice();

        Assert.IsType<WorkDayCommandAccepted>(_engine.FinishWorkDay(At(9, 36)));
        Assert.Equal(2, _engine.Snapshot(At(9, 36)).RemainingPostponements);

        Assert.IsType<WorkDayCommandAccepted>(_engine.StartWorkDay(At(9, 40)));

        var newDay = _engine.Snapshot(At(10, 5));

        Assert.Equal(WorkDayPhase.RestOffered, newDay.Phase);
        Assert.Equal(2, newDay.RemainingPostponements);
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(10, 5)));
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(10, 10)));
        Assert.Equal(0, _engine.Snapshot(At(10, 15)).RemainingPostponements);
    }

    [Fact]
    public void WhilePaused_PostponeUnavailableAndDoesNotSpendAttempt()
    {
        OfferFirstRest();
        _engine.Pause(At(9, 26));

        Assert.Equal(
            RejectionReason.RestNotOffered,
            Rejection(_engine.PostponeRest(At(9, 27))));
        var paused = _engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.Paused, paused.Phase);
        Assert.Equal(RestKind.Short, paused.RestKind);
        Assert.Equal(2, paused.RemainingPostponements);
        Assert.Equal(
            new[] { WorkDayCommand.Resume, WorkDayCommand.Finish },
            paused.AvailableCommands);

        Assert.IsType<WorkDayCommandAccepted>(_engine.Resume(At(9, 40)));
        var resumed = _engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.RestOffered, resumed.Phase);
        Assert.Equal(2, resumed.RemainingPostponements);
        Assert.Contains(WorkDayCommand.PostponeRest, resumed.AvailableCommands);

        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(9, 40)));
        var postponed = _engine.Snapshot(At(9, 40));

        Assert.Equal(At(9, 45), postponed.NextRestAt);
        Assert.Equal(1, postponed.RemainingPostponements);
    }

    [Fact]
    public void Pause_ShiftsPostponedOfferAlongWithRhythm()
    {
        OfferFirstRest();
        _engine.PostponeRest(At(9, 25));
        _engine.Pause(At(9, 26));

        var paused = _engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.Paused, paused.Phase);
        Assert.Equal(At(9, 30), paused.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(4), paused.UntilNextRest);

        Assert.IsType<WorkDayCommandAccepted>(_engine.Resume(At(9, 40)));
        var resumed = _engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.Running, resumed.Phase);
        Assert.Equal(At(9, 44), resumed.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(4), resumed.UntilNextRest);
        Assert.Equal(1, resumed.RemainingPostponements);

        Assert.Equal(WorkDayPhase.RestOffered, _engine.Snapshot(At(9, 44)).Phase);
    }

    [Fact]
    public void PostponedOfferBeyondWindowEnd_NotOffered()
    {
        _engine.StartWorkDay(At(17, 30));

        Assert.Equal(WorkDayPhase.RestOffered, _engine.Snapshot(At(17, 55)).Phase);
        Assert.IsType<WorkDayCommandAccepted>(_engine.PostponeRest(At(17, 55)));
        var postponed = _engine.Snapshot(At(17, 55));

        Assert.Equal(WorkDayPhase.Running, postponed.Phase);
        Assert.Null(postponed.NextRestAt);
        Assert.Null(postponed.UntilNextRest);
        Assert.Equal(1, postponed.RemainingPostponements);

        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(At(17, 59)).Phase);

        var closed = _engine.Snapshot(At(18));

        Assert.Equal(WorkDayPhase.Finished, closed.Phase);
        Assert.Equal(At(18), closed.FinishedAt);
        Assert.Null(closed.RestKind);
        Assert.Equal(2, closed.RemainingPostponements);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(17, 30)),
                WorkDayEvent.RestOffered(
                    At(17, 55),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestPostponed(
                    At(17, 55),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.Finished(At(18), WorkDayFinishReason.WorkWindowEnded),
            },
            closed.Events);
        Assert.Equal(
            RejectionReason.RestNotOffered,
            Rejection(_engine.PostponeRest(At(18))));
    }

    [Fact]
    public void WithoutOffer_PostponeRejected()
    {
        Assert.Equal(
            RejectionReason.RestNotOffered,
            Rejection(_engine.PostponeRest(At(9))));

        _engine.StartWorkDay(At(9));

        Assert.Equal(
            RejectionReason.RestNotOffered,
            Rejection(_engine.PostponeRest(At(9, 10))));
        var after = _engine.Snapshot(At(9, 10));

        Assert.Equal(WorkDayPhase.Running, after.Phase);
        Assert.Equal(2, after.RemainingPostponements);
        Assert.Equal(At(9, 25), after.NextRestAt);
    }

    [Fact]
    public void DuringRest_PostponeRejected()
    {
        OfferFirstRest();
        _engine.StartRest(At(9, 25));

        Assert.Equal(
            RejectionReason.RestInProgress,
            Rejection(_engine.PostponeRest(At(9, 26))));
        var duringRest = _engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Resting, duringRest.Phase);
        Assert.Equal(2, duringRest.RemainingPostponements);
        Assert.Equal(TimeSpan.FromMinutes(2), duringRest.RemainingRest);
    }
}
