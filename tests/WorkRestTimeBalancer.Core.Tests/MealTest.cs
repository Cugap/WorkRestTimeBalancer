using WorkRestTimeBalancer.Core;
using Xunit;
using static WorkRestTimeBalancer.Core.Tests.RotationPlanSupport;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class MealTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    /// <summary>Движок, в котором повторяющиеся отдыхи не мешают проверять обед.</summary>
    private static WorkDayEngine MealOnlyEngine(
        ClockTime? mealStart = null,
        WorkWindow? window = null)
    {
        var workWindow = window ?? WorkWindow.Standard;
        return new WorkDayEngine(
            settings: new RhythmSettings(
                workStart: workWindow.Start,
                workEnd: workWindow.End,
                mealStart: mealStart ?? new ClockTime(13, 0),
                shortRestInterval: TimeSpan.FromHours(12),
                longRestInterval: TimeSpan.FromHours(12)));
    }

    private static RejectionReason Rejection(WorkDayCommandResult result) =>
        Assert.IsType<WorkDayCommandRejected>(result).Reason;

    [Fact]
    public void RestOffer_AtThirteenOffersMealForSixtyMinutes()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));

        var before = engine.Snapshot(At(12, 59, 59));
        Assert.Equal(WorkDayPhase.Running, before.Phase);
        Assert.Null(before.RestKind);
        Assert.Equal(TimeSpan.FromSeconds(1), before.UntilNextRest);

        var offered = engine.Snapshot(At(13));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(60), offered.RestDuration);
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
            },
            offered.AvailableCommands);
        Assert.Equal(
            WorkDayEvent.RestOffered(
                At(13),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60)),
            offered.Events[^1]);
    }

    [Fact]
    public void Meal_IsNotLongRest_InSnapshotOrJournal()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(13));

        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(13)));
        var started = engine.Snapshot(At(13));
        Assert.Equal(RestKind.Meal, started.RestKind);
        Assert.NotEqual(RestKind.Long, started.RestKind);

        var afterRest = engine.Snapshot(At(14));
        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Equal(
            WorkDayEvent.RestFinished(
                At(14),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60),
                actualDuration: TimeSpan.FromMinutes(60)),
            afterRest.LastRestFinished);
        Assert.Equal(
            RestKind.Meal,
            Assert.Single(afterRest.Events, message => message.Type == WorkDayEventType.RestFinished).RestKind);
    }

    [Fact]
    public void Meal_RotatesFirstFiveMinutesWithoutRepeatsAndAlternatesCategories()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(13));
        engine.StartRest(At(13));

        var exercises = engine.Snapshot(At(13)).Exercises;

        Assert.True(exercises.Count > 3);
        ExpectRotationPlan(exercises, RestKindProfile.MealRotationDuration);
        Assert.Equal(
            Enum.GetValues<ExerciseCategory>().OrderBy(category => category),
            exercises.Select(exercise => exercise.Category).Distinct().OrderBy(category => category));
    }

    [Fact]
    public void Meal_ExerciseSelectionIsDeterministic()
    {
        string[] FirstRun()
        {
            var engine = MealOnlyEngine();
            engine.StartWorkDay(At(9));
            engine.Snapshot(At(13));
            engine.StartRest(At(13));
            return engine.Snapshot(At(13)).Exercises.Select(exercise => exercise.Id).ToArray();
        }

        Assert.Equal(FirstRun(), FirstRun());
    }

    [Fact]
    public void Meal_DoesNotRepeatPreviousRestExercise()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromHours(12)));
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.StartRest(At(9, 25));
        var previous = engine.Snapshot(At(9, 25)).CurrentExercise!;
        engine.FinishRest(At(9, 26));

        Assert.IsType<WorkDayCommandAccepted>(engine.StartMeal(At(9, 30)));
        var exercises = engine.Snapshot(At(9, 30)).Exercises;

        Assert.True(exercises.Count > 3);
        Assert.True(CoveredDuration(exercises) >= RestKindProfile.MealRotationDuration);
        Assert.DoesNotContain(previous, exercises);
        Assert.Equal(
            Enum.GetValues<ExerciseCategory>().OrderBy(category => category),
            exercises.Select(exercise => exercise.Category).Distinct().OrderBy(category => category));
    }

    [Fact]
    public void Meal_CoincidingWithShortRest_Wins()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromHours(4),
                longRestInterval: TimeSpan.FromHours(12)));
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(13));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.RestOffered(
                    At(13),
                    RestKind.Meal,
                    plannedDuration: TimeSpan.FromMinutes(60)),
            },
            offered.Events.Where(message => message.Type == WorkDayEventType.RestOffered).ToArray());

        engine.StartRest(At(13));
        var afterMeal = engine.Snapshot(At(14));

        Assert.Equal(WorkDayPhase.Running, afterMeal.Phase);
        Assert.Null(afterMeal.RestKind);
        // Оба счётчика начались заново от конца обеда: короткий в 18:00 уже не
        // предлагается.
        Assert.Null(afterMeal.NextRestAt);
    }

    [Fact]
    public void Meal_CoincidingWithLongRest_Wins()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromHours(12),
                longRestInterval: TimeSpan.FromHours(4)));
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(13));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);

        engine.StartRest(At(13));
        var afterMeal = engine.Snapshot(At(14));

        Assert.Equal(WorkDayPhase.Running, afterMeal.Phase);
        Assert.Null(afterMeal.RestKind);
        Assert.Null(afterMeal.NextRestAt);
    }

    [Fact]
    public void Meal_BeyondWindowEnd_NotOffered()
    {
        var engine = MealOnlyEngine(
            mealStart: new ClockTime(13, 0),
            window: new WorkWindow(new ClockTime(9, 0), new ClockTime(12, 0)));
        engine.StartWorkDay(At(9));

        var beforeEnd = engine.Snapshot(At(11, 59));
        Assert.Equal(WorkDayPhase.Running, beforeEnd.Phase);
        Assert.Null(beforeEnd.NextRestAt);

        var finished = engine.Snapshot(At(12));
        Assert.Equal(WorkDayPhase.Finished, finished.Phase);
        Assert.DoesNotContain(finished.Events, message => message.Type == WorkDayEventType.RestOffered);
    }

    [Fact]
    public void Meal_ExactlyAtWindowEnd_NotOffered()
    {
        var engine = MealOnlyEngine(
            mealStart: new ClockTime(12, 0),
            window: new WorkWindow(new ClockTime(9, 0), new ClockTime(12, 0)));
        engine.StartWorkDay(At(9));

        Assert.Null(engine.Snapshot(At(11, 59)).NextRestAt);
        Assert.Equal(WorkDayPhase.Finished, engine.Snapshot(At(12)).Phase);
    }

    [Fact]
    public void MealOffer_ComesOncePerWorkDay()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));

        engine.Snapshot(At(13));
        engine.SkipRest(At(13));

        var later = engine.Snapshot(At(17));
        Assert.Equal(WorkDayPhase.Running, later.Phase);
        Assert.Null(later.RestKind);
        Assert.Single(
            later.Events,
            message => message.Type == WorkDayEventType.RestOffered && message.RestKind == RestKind.Meal);
    }

    [Fact]
    public void NewWorkDay_MakesMealAvailableAgain()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.StartMeal(At(10));
        engine.FinishRest(At(10, 30));
        engine.FinishWorkDay(At(10, 40));

        Assert.IsType<WorkDayCommandAccepted>(engine.StartWorkDay(At(12, 30)));
        var offered = engine.Snapshot(At(13));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);
        Assert.Contains(WorkDayCommand.StartRest, offered.AvailableCommands);
    }

    [Fact]
    public void Meal_TimePassedBeforeDayStart_AwaitsManualStart()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(14));

        var snapshot = engine.Snapshot(At(14));
        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Null(snapshot.RestKind);
        Assert.Contains(WorkDayCommand.StartMeal, snapshot.AvailableCommands);

        Assert.IsType<WorkDayCommandAccepted>(engine.StartMeal(At(14, 5)));
        Assert.Equal(RestKind.Meal, engine.Snapshot(At(14, 5)).RestKind);
    }

    [Fact]
    public void ManualMeal_CanStartBeforeThirteenAndCountsAsTaken()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));

        Assert.Equal(
            new[]
            {
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
                WorkDayCommand.StartMeal,
            },
            engine.Snapshot(At(10)).AvailableCommands);

        Assert.IsType<WorkDayCommandAccepted>(engine.StartMeal(At(10)));
        var started = engine.Snapshot(At(10));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Meal, started.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(60), started.RestDuration);
        Assert.Equal(TimeSpan.FromMinutes(60), started.RemainingRest);
        Assert.NotNull(started.CurrentExercise);
        Assert.True(CoveredDuration(started.Exercises) >= RestKindProfile.MealRotationDuration);
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(10),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60)),
            started.Events[^1]);

        engine.FinishRest(At(10, 30));
        var atMealTime = engine.Snapshot(At(13));

        Assert.Equal(WorkDayPhase.Running, atMealTime.Phase);
        Assert.Null(atMealTime.RestKind);
        Assert.DoesNotContain(atMealTime.Events, message => message.Type == WorkDayEventType.RestOffered);
        Assert.DoesNotContain(WorkDayCommand.StartMeal, atMealTime.AvailableCommands);
    }

    [Fact]
    public void ManualMeal_ResetsShortAndLongCounters()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromMinutes(45)));
        engine.StartWorkDay(At(9));

        engine.StartMeal(At(10));
        engine.FinishRest(At(10, 30));

        var afterMeal = engine.Snapshot(At(10, 30));
        Assert.Equal(At(10, 55), afterMeal.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(25), afterMeal.UntilNextRest);

        engine.Snapshot(At(10, 55));
        engine.SkipRest(At(10, 55));

        var longOffered = engine.Snapshot(At(11, 15));
        Assert.Equal(WorkDayPhase.RestOffered, longOffered.Phase);
        Assert.Equal(RestKind.Long, longOffered.RestKind);
    }

    [Fact]
    public void Meal_DisplacesOfferedShortRest()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromHours(12)));
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));

        Assert.IsType<WorkDayCommandAccepted>(engine.StartMeal(At(9, 26)));
        var started = engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Meal, started.RestKind);

        engine.FinishRest(At(10));
        var afterMeal = engine.Snapshot(At(10));

        Assert.Equal(WorkDayPhase.Running, afterMeal.Phase);
        Assert.Equal(At(10, 25), afterMeal.NextRestAt);
    }

    [Fact]
    public void LunchCanStartFromMealOffer()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(13));

        Assert.IsType<WorkDayCommandAccepted>(engine.StartMeal(At(13)));

        var started = engine.Snapshot(At(13));
        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Meal, started.RestKind);
    }

    [Fact]
    public void ManualMeal_RejectedWithReasonWithoutStateChange()
    {
        var engine = MealOnlyEngine();

        Assert.Equal(RejectionReason.WorkDayNotStarted, Rejection(engine.StartMeal(At(9))));

        engine.StartWorkDay(At(9));
        engine.Pause(At(9, 10));
        Assert.Equal(RejectionReason.WorkDayAlreadyPaused, Rejection(engine.StartMeal(At(9, 20))));
        engine.Resume(At(9, 20));

        engine.StartMeal(At(9, 30));
        var duringMeal = engine.Snapshot(At(9, 30));
        Assert.Equal(RejectionReason.RestInProgress, Rejection(engine.StartMeal(At(9, 31))));
        Assert.Equal(duringMeal.Events, engine.Snapshot(At(9, 31)).Events);

        engine.FinishRest(At(9, 40));
        var afterMeal = engine.Snapshot(At(9, 40));
        Assert.Equal(RejectionReason.MealAlreadyTaken, Rejection(engine.StartMeal(At(9, 41))));
        Assert.Equal(afterMeal.Events, engine.Snapshot(At(9, 41)).Events);

        engine.FinishWorkDay(At(9, 50));
        var finished = engine.Snapshot(At(9, 50));
        Assert.Equal(RejectionReason.WorkDayAlreadyFinished, Rejection(engine.StartMeal(At(9, 55))));
        Assert.Equal(finished.Events, engine.Snapshot(At(9, 55)).Events);
    }

    [Fact]
    public void Meal_CanBePostponedTwice_ThirdRejected()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(13));

        Assert.IsType<WorkDayCommandAccepted>(engine.PostponeRest(At(13)));
        var first = engine.Snapshot(At(13));
        Assert.Equal(WorkDayPhase.Running, first.Phase);
        Assert.Equal(At(13, 5), first.NextRestAt);
        Assert.Equal(1, first.RemainingPostponements);
        Assert.Equal(
            WorkDayEvent.RestPostponed(
                At(13),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60)),
            first.Events[^1]);

        engine.Snapshot(At(13, 5));
        Assert.IsType<WorkDayCommandAccepted>(engine.PostponeRest(At(13, 5)));
        var second = engine.Snapshot(At(13, 5));
        Assert.Equal(At(13, 10), second.NextRestAt);
        Assert.Equal(0, second.RemainingPostponements);

        var offered = engine.Snapshot(At(13, 10));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);
        Assert.Equal(
            new[]
            {
                WorkDayCommand.StartRest,
                WorkDayCommand.SkipRest,
                WorkDayCommand.Pause,
                WorkDayCommand.Finish,
            },
            offered.AvailableCommands);

        var before = offered.Events;
        Assert.Equal(RejectionReason.PostponeLimitReached, Rejection(engine.PostponeRest(At(13, 11))));
        Assert.Equal(before, engine.Snapshot(At(13, 11)).Events);

        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(13, 11)));
        Assert.Equal(RestKind.Meal, engine.Snapshot(At(13, 11)).RestKind);
    }

    [Fact]
    public void SkippedMeal_ShiftsLongRestFromSameMoment()
    {
        // Обед выигрывает совпадение с длинным отдыхом в 13:00. Если длинную
        // точку не сдвинуть при пропуске, следующий же снимок предложил бы
        // длинный отдых сразу после пропущенного обеда.
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromHours(12),
                longRestInterval: TimeSpan.FromMinutes(90)));
        engine.StartWorkDay(At(11, 30));

        var offered = engine.Snapshot(At(13));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);

        Assert.IsType<WorkDayCommandAccepted>(engine.SkipRest(At(13, 1)));
        var skipped = engine.Snapshot(At(13, 1));

        Assert.Equal(WorkDayPhase.Running, skipped.Phase);
        Assert.Equal(At(14, 31), skipped.NextRestAt);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(14, 30)).Phase);
        var longOffered = engine.Snapshot(At(14, 31));
        Assert.Equal(RestKind.Long, longOffered.RestKind);
    }

    [Fact]
    public void SkippedMeal_TransfersNothingAndDoesNotResetLongCounter()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromHours(12),
                longRestInterval: TimeSpan.FromMinutes(90)));
        engine.StartWorkDay(At(9));

        engine.Snapshot(At(10, 30));
        engine.SkipRest(At(10, 30));
        engine.Snapshot(At(12));
        engine.SkipRest(At(12));

        var offered = engine.Snapshot(At(13));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);

        Assert.IsType<WorkDayCommandAccepted>(engine.SkipRest(At(13, 1)));
        var skipped = engine.Snapshot(At(13, 1));

        Assert.Equal(WorkDayPhase.Running, skipped.Phase);
        Assert.Null(skipped.RestKind);
        Assert.Equal(At(13, 30), skipped.NextRestAt);
        Assert.Equal(
            WorkDayEvent.RestSkipped(
                At(13, 1),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60)),
            skipped.Events[^1]);

        var longOffered = engine.Snapshot(At(13, 30));
        Assert.Equal(WorkDayPhase.RestOffered, longOffered.Phase);
        Assert.Equal(RestKind.Long, longOffered.RestKind);
    }

    [Fact]
    public void PostponedMeal_NotLostWhileAnotherRestOffered()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromHours(12),
                mealStart: new ClockTime(9, 30)));
        engine.StartWorkDay(At(9));

        // Короткий отдых наступает раньше обеда и занимает единственное
        // предложение; обед ждёт своей очереди.
        var shortOffered = engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, shortOffered.Phase);
        Assert.Equal(RestKind.Short, shortOffered.RestKind);

        engine.SkipRest(At(9, 26));
        var mealOffered = engine.Snapshot(At(9, 30));

        Assert.Equal(WorkDayPhase.RestOffered, mealOffered.Phase);
        Assert.Equal(RestKind.Meal, mealOffered.RestKind);
        Assert.Equal(
            WorkDayEvent.RestOffered(
                At(9, 30),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60)),
            mealOffered.Events.Last(message => message.Type == WorkDayEventType.RestOffered));
    }

    [Fact]
    public void Meal_PlaysToEndAndWritesPlannedAndActualToJournal()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(13));
        engine.StartRest(At(13));

        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(At(13, 59)).Phase);
        Assert.Equal(TimeSpan.FromMinutes(1), engine.Snapshot(At(13, 59)).RemainingRest);

        var finished = engine.Snapshot(At(14));

        Assert.Equal(WorkDayPhase.Running, finished.Phase);
        Assert.Null(finished.RemainingRest);
        Assert.Equal(
            WorkDayEvent.RestFinished(
                At(14),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60),
                actualDuration: TimeSpan.FromMinutes(60)),
            finished.LastRestFinished);
    }

    [Fact]
    public void EarlyMealFinish_ResetsBothCounters()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromMinutes(90)));
        engine.StartWorkDay(At(9));
        engine.StartMeal(At(10));

        engine.FinishRest(At(10, 20));
        var finished = engine.Snapshot(At(10, 20));

        Assert.Equal(WorkDayPhase.Running, finished.Phase);
        Assert.Equal(At(10, 45), finished.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(25), finished.UntilNextRest);
        Assert.Equal(
            WorkDayEvent.RestFinished(
                At(10, 20),
                RestKind.Meal,
                restFinishReason: RestFinishReason.Early,
                plannedDuration: TimeSpan.FromMinutes(60),
                actualDuration: TimeSpan.FromMinutes(20)),
            finished.LastRestFinished);
    }

    [Fact]
    public void Meal_DueDuringPause_WaitsForResume()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Pause(At(12));

        var paused = engine.Snapshot(At(13));
        Assert.Equal(WorkDayPhase.Paused, paused.Phase);
        Assert.Null(paused.RestKind);

        engine.Resume(At(13, 10));
        var resumed = engine.Snapshot(At(13, 10));

        Assert.Equal(WorkDayPhase.RestOffered, resumed.Phase);
        Assert.Equal(RestKind.Meal, resumed.RestKind);
        Assert.Null(resumed.NextRestAt);
    }
}
