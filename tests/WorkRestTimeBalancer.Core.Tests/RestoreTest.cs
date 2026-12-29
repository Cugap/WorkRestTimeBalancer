using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class RestoreTest
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Настройки без длинных отдыхов и с коротким отдыхом каждые 25 минут:
    /// прошедшие точки легко перечислить в ожиданиях.
    /// </summary>
    private static readonly RhythmSettings ShortRhythm = new(
        shortRestInterval: TimeSpan.FromMinutes(25),
        longRestInterval: TimeSpan.FromHours(12));

    /// <summary>
    /// Настройки, в которых отдых не предлагается вовсе: проверяется только ход
    /// рабочего дня.
    /// </summary>
    private static readonly RhythmSettings NoRests = new(
        shortRestInterval: TimeSpan.FromHours(12),
        longRestInterval: TimeSpan.FromHours(12));

    /// <summary>Тот же документ, что отдал бы перезапуск: запись и чтение через JSON.</summary>
    private static PersistedDocument RoundTrip(PersistedDocument document) =>
        PersistedDocument.FromJsonString(document.ToJsonString());

    private static WorkDayEngine Restore(PersistedDocument document) =>
        WorkDayEngine.Restore(RoundTrip(document));

    private static RejectionReason Rejection(WorkDayCommandResult result) =>
        Assert.IsType<WorkDayCommandRejected>(result).Reason;

    [Fact]
    public void WorkDay_RunningDayContinuesWithRemainingWindowAndSameRestCountdown()
    {
        var engine = new WorkDayEngine(settings: NoRests);
        engine.StartWorkDay(At(9));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(10));

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(TimeSpan.FromHours(3), snapshot.UntilNextRest);
        Assert.Equal(TimeSpan.FromHours(8), snapshot.RemainingInWorkWindow);
        Assert.Equal(At(9), snapshot.StartedAt);
        Assert.Equal(At(18), snapshot.WorkWindowEndsAt);
        Assert.Equal(new[] { WorkDayEvent.Started(At(9)) }, snapshot.Events);
    }

    [Fact]
    public void WorkDay_PausedDayRemainsPausedAndDoesNotCountTime()
    {
        var engine = new WorkDayEngine(settings: NoRests);
        engine.StartWorkDay(At(9));
        engine.Pause(At(9, 40));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(11));

        Assert.Equal(WorkDayPhase.Paused, snapshot.Phase);
        Assert.Equal(new TimeSpan(3, 20, 0), snapshot.UntilNextRest);
        Assert.Equal(
            new[] { WorkDayCommand.Resume, WorkDayCommand.Finish },
            snapshot.AvailableCommands);
    }

    [Fact]
    public void WorkDay_FinishedDayRestoresFinishedWithoutRepeats()
    {
        var engine = new WorkDayEngine(settings: NoRests);
        engine.StartWorkDay(At(9));
        engine.FinishWorkDay(At(12));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(13));

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(At(12), snapshot.FinishedAt);
        Assert.Single(
            snapshot.Events,
            message => message.Type == WorkDayEventType.WorkDayFinished);
    }

    [Fact]
    public void WorkDay_SettingsSurviveRestart()
    {
        var engine = new WorkDayEngine(settings: NoRests);
        engine.UpdateSettings(
            At(9),
            RhythmSettings.Defaults with
            {
                WorkStart = new ClockTime(8, 0),
                WorkEnd = new ClockTime(17, 0),
                SoundEnabled = false,
            });

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(9, 5));

        Assert.Equal(new ClockTime(8, 0), snapshot.Settings.WorkStart);
        Assert.Equal(new ClockTime(17, 0), snapshot.Settings.WorkEnd);
        Assert.False(snapshot.Settings.SoundEnabled);
        Assert.Equal(WorkDayPhase.NotStarted, snapshot.Phase);
        Assert.Equal(new[] { WorkDayEvent.SettingsChanged(At(9)) }, snapshot.Events);
    }

    [Fact]
    public void Rest_RunningRestContinuesToPlannedEnd()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(At(9, 25)).Phase);
        engine.StartRest(At(9, 25));

        var before = engine.Snapshot(At(9, 26));
        var restored = Restore(engine.Document());
        var duringRest = restored.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Resting, duringRest.Phase);
        Assert.Equal(RestKind.Short, duringRest.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(2), duringRest.RemainingRest);
        // План ротации сохранён в документе: 3 минуты отдыха покрываются
        // несколькими упражнениями, и после перезапуска идёт то же упражнение с
        // тем же остатком.
        Assert.NotEmpty(duringRest.Exercises);
        Assert.Equal(before.CurrentExercise, duringRest.CurrentExercise);
        Assert.Equal(before.RemainingExercise, duringRest.RemainingExercise);

        var afterRest = restored.Snapshot(At(9, 28));

        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Equal(TimeSpan.FromMinutes(25), afterRest.UntilNextRest);
        Assert.Equal(
            WorkDayEvent.RestFinished(
                At(9, 28),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3),
                actualDuration: TimeSpan.FromMinutes(3)),
            afterRest.Events[^1]);
    }

    [Fact]
    public void Rest_OfferedRestRemainsOfferedAfterRestart()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(RestKind.Short, snapshot.RestKind);
        Assert.Equal(2, snapshot.RemainingPostponements);
        Assert.Single(snapshot.Events, message => message.Type == WorkDayEventType.RestOffered);
    }

    [Fact]
    public void Rest_PostponedOfferReturnsAfterRestartWithSpentPostponeLimit()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.PostponeRest(At(9, 25));
        engine.Snapshot(At(9, 30));
        engine.PostponeRest(At(9, 30));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(9, 35));

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(RestKind.Short, snapshot.RestKind);
        Assert.Equal(0, snapshot.RemainingPostponements);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.StartRest,
                WorkDayCommand.SkipRest,
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            snapshot.AvailableCommands);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.RestOffered(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestPostponed(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestOffered(
                    At(9, 30),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestPostponed(
                    At(9, 30),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestOffered(
                    At(9, 35),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
            },
            snapshot.Events);
        Assert.Equal(
            RejectionReason.PostponeLimitReached,
            Rejection(restored.PostponeRest(At(9, 36))));
    }

    [Fact]
    public void Rest_PostponedOfferWaitsWhenAppOpenedMuchLater()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.PostponeRest(At(9, 25));
        engine.Snapshot(At(9, 30));
        engine.PostponeRest(At(9, 30));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(10, 30));

        // Отложенный отдых не считается пропущенным: он ждёт человека, а
        // счётчик отложений остаётся израсходованным.
        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(0, snapshot.RemainingPostponements);
        Assert.DoesNotContain(
            snapshot.Events,
            message => message.Type == WorkDayEventType.RestSkipped);
        Assert.Equal(At(9, 35), snapshot.Events[^1].At);
    }

    [Fact]
    public void Rest_MissedRestPointsWrittenAsSkips_OneRestOffered()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(10));

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(RestKind.Short, snapshot.RestKind);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.RestSkipped(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestSkipped(
                    At(9, 50),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestOffered(
                    At(10),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
            },
            snapshot.Events);
    }

    [Fact]
    public void Rest_RestoringSameDocumentTwiceDoesNotDuplicateJournal()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        var saved = engine.Document();

        var first = Restore(saved);
        var firstSnapshot = first.Snapshot(At(10));
        var second = Restore(saved);
        var secondSnapshot = second.Snapshot(At(10));

        Assert.Equal(firstSnapshot.Events, secondSnapshot.Events);
        Assert.Equal(firstSnapshot.Phase, secondSnapshot.Phase);

        var afterSave = Restore(first.Document());
        Assert.Equal(firstSnapshot.Events, afterSave.Snapshot(At(10)).Events);
        Assert.Equal(firstSnapshot.Events, afterSave.Snapshot(At(10, 30)).Events);
    }

    [Fact]
    public void Rest_RestPlayedOutWhileClosedFinishesByItself()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.StartRest(At(9, 25));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(10));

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
                WorkDayEvent.RestSkipped(
                    At(9, 53),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestOffered(
                    At(10),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
            },
            snapshot.Events);
        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.IsType<WorkDayCommandAccepted>(restored.StartRest(At(10, 1)));
        Assert.Equal(WorkDayPhase.Resting, restored.Snapshot(At(10, 1)).Phase);
    }

    [Fact]
    public void Rest_SkippedMealWhileClosedNotOfferedAgain()
    {
        var engine = new WorkDayEngine(
            settings: ShortRhythm with
            {
                ShortRestInterval = TimeSpan.FromHours(5),
            });
        engine.StartWorkDay(At(9));

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(14));

        Assert.Contains(
            WorkDayEvent.RestSkipped(
                At(13),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60)),
            snapshot.Events);
        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(RestKind.Short, snapshot.RestKind);
        Assert.Single(
            snapshot.Events,
            message => message.Type == WorkDayEventType.RestSkipped &&
                message.RestKind == RestKind.Meal);
    }

    private static PersistedDocument SavedLateDay()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(17, 30));
        return engine.Document();
    }

    [Fact]
    public void ClosedDay_RestoresFinishedAtWindowEnd()
    {
        var restored = Restore(SavedLateDay());
        var snapshot = restored.Snapshot(At(19));

        Assert.Equal(WorkDayPhase.Finished, snapshot.Phase);
        Assert.Equal(At(18), snapshot.FinishedAt);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Started(At(17, 30)),
                WorkDayEvent.RestSkipped(
                    At(17, 55),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.Finished(At(18), WorkDayFinishReason.WorkWindowEnded),
            },
            snapshot.Events);
    }

    [Fact]
    public void ClosedDay_RepeatedRestartDoesNotAddSecondDayFinish()
    {
        var saved = SavedLateDay();
        var first = Restore(saved);
        var firstSnapshot = first.Snapshot(At(19));

        var second = Restore(first.Document());
        var secondSnapshot = second.Snapshot(At(20));

        Assert.Equal(firstSnapshot.Events, secondSnapshot.Events);
        Assert.Single(
            secondSnapshot.Events,
            message => message.Type == WorkDayEventType.WorkDayFinished);
    }

    [Fact]
    public void ClockBack_DoesNotRepeatRestOfferOrRewindWork()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        var offered = engine.Snapshot(At(9, 25));

        var backwards = engine.Snapshot(At(9, 5));

        Assert.Equal(WorkDayPhase.RestOffered, backwards.Phase);
        // Наступившее предложение не отматывается в будущее: отсчёт до отдыха
        // остаётся нулевым, а не возвращается к положительному остатку.
        Assert.Equal(TimeSpan.Zero, backwards.UntilNextRest);
        Assert.Equal(offered.Events, backwards.Events);
        Assert.Single(
            backwards.Events,
            message => message.Type == WorkDayEventType.RestOffered);
    }

    [Fact]
    public void ClockBack_AfterRestartDoesNotRewindDay()
    {
        var engine = new WorkDayEngine(settings: NoRests);
        engine.StartWorkDay(At(9));
        var saved = engine.Snapshot(At(10)).Events;
        var document = engine.Document();

        var restored = Restore(document);
        var snapshot = restored.Snapshot(At(8));

        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(TimeSpan.FromHours(3), snapshot.UntilNextRest);
        Assert.Equal(saved, snapshot.Events);
    }

    [Fact]
    public void ClockBack_AfterRestartDoesNotOfferRestAgain()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        var saved = engine.Document();

        var restored = Restore(saved);
        var snapshot = restored.Snapshot(At(9, 10));

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Single(
            snapshot.Events,
            message => message.Type == WorkDayEventType.RestOffered);
        Assert.DoesNotContain(
            snapshot.Events,
            message => message.Type == WorkDayEventType.RestSkipped);
    }

    [Fact]
    public void ClockBack_RestoreWithClockBackDoesNotCreateSkips()
    {
        var engine = new WorkDayEngine(settings: ShortRhythm);
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 50));
        var saved = engine.Snapshot(At(9, 50)).Events;

        var restored = Restore(engine.Document());
        var snapshot = restored.Snapshot(At(9, 10));

        Assert.Equal(saved, snapshot.Events);
        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
    }
}
