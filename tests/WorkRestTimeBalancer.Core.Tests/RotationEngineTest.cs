using WorkRestTimeBalancer.Core;
using Xunit;
using static WorkRestTimeBalancer.Core.Tests.RotationPlanSupport;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class RotationEngineTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    /// <summary>
    /// Движок с коротким отдыхом заданной длительности и редкими другими
    /// отдыхами: проще считать, какое упражнение показать следующим.
    /// </summary>
    private static WorkDayEngine ShortEngine(TimeSpan? shortRestDuration = null) =>
        new(settings: new RhythmSettings(
            shortRestInterval: TimeSpan.FromMinutes(1),
            shortRestDuration: shortRestDuration ?? TimeSpan.FromSeconds(90),
            longRestInterval: TimeSpan.FromHours(12)));

    /// <summary>Движок, в котором повторяющиеся отдыхи не мешают проверять обед.</summary>
    private static WorkDayEngine MealOnlyEngine() =>
        new(settings: new RhythmSettings(
            shortRestInterval: TimeSpan.FromHours(12),
            longRestInterval: TimeSpan.FromHours(12)));

    /// <summary>Начать день в 9:00 и дождаться короткого отдыха в 9:01.</summary>
    private static DateTime OfferAndStartRest(WorkDayEngine engine)
    {
        var start = At(9);
        engine.StartWorkDay(start);
        engine.Snapshot(At(9, 1));
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(9, 1)));
        return At(9, 1);
    }

    [Fact]
    public void Cursor_EarlyFinishLeavesCursorAtFirstUnshown()
    {
        var engine = ShortEngine();
        OfferAndStartRest(engine);

        // Через 40 секунд начались два первых упражнения по 30 секунд; третье
        // зритель ещё не видел.
        Assert.IsType<WorkDayCommandAccepted>(engine.FinishRest(At(9, 1, 40)));

        engine.Snapshot(At(9, 2, 40));
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(9, 2, 40)));

        var next = engine.Snapshot(At(9, 2, 40));
        Assert.Equal(ExerciseCatalog.All[2], next.CurrentExercise);
    }

    [Fact]
    public void Cursor_EarlyFinishRightAfterStart_DoesNotMoveCursor()
    {
        var engine = ShortEngine();
        OfferAndStartRest(engine);

        // Ни одно упражнение ещё не началось: первым же и продолжим.
        Assert.IsType<WorkDayCommandAccepted>(engine.FinishRest(At(9, 1)));

        engine.Snapshot(At(9, 2));
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(9, 2)));

        Assert.Equal(ExerciseCatalog.All[0], engine.Snapshot(At(9, 2)).CurrentExercise);
    }

    [Fact]
    public void Cursor_NaturalFinishMovesCursorPastWholePlan()
    {
        var engine = ShortEngine();
        OfferAndStartRest(engine);

        var afterRest = engine.Snapshot(At(9, 2, 30));
        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);

        engine.Snapshot(At(9, 3, 30));
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(9, 3, 30)));

        // План 90 секунд — ровно первые три упражнения.
        Assert.Equal(ExerciseCatalog.All[3], engine.Snapshot(At(9, 3, 30)).CurrentExercise);
    }

    [Fact]
    public void Cursor_WorkDayFinishDuringRest_RewindsCursor()
    {
        var engine = ShortEngine();
        OfferAndStartRest(engine);

        Assert.IsType<WorkDayCommandAccepted>(engine.FinishWorkDay(At(9, 1, 40)));

        var day = engine.Document().Day!;
        Assert.Equal(WorkDayPhase.Finished, day.Phase);
        Assert.Null(day.RestExerciseStartIndex);
        Assert.Equal(2, day.NextExerciseIndex);
    }

    [Fact]
    public void Cursor_WindowEndDuringRest_MovesCursorPastPlan()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                workStart: new ClockTime(9, 0),
                workEnd: new ClockTime(9, 10),
                shortRestInterval: TimeSpan.FromMinutes(5),
                shortRestDuration: TimeSpan.FromMinutes(10),
                longRestInterval: TimeSpan.FromHours(12)));
        engine.StartWorkDay(At(9));

        engine.Snapshot(At(9, 5));
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(9, 5)));
        var planLength = engine.Snapshot(At(9, 5)).Exercises.Count;

        var afterWindow = engine.Snapshot(At(9, 15));

        Assert.Equal(WorkDayPhase.Finished, afterWindow.Phase);
        Assert.Equal(At(9, 10), afterWindow.FinishedAt);
        var day = engine.Document().Day!;
        Assert.Equal(planLength, day.NextExerciseIndex);
        Assert.Null(day.RestExerciseStartIndex);
    }

    [Fact]
    public void Cursor_OldDocumentWithoutRestExerciseStartIndex_DoesNotRewindCursor()
    {
        var engine = ShortEngine();
        OfferAndStartRest(engine);
        Assert.Equal(0, engine.Document().Day!.RestExerciseStartIndex);

        var json = engine.Document().ToJson();
        var day = json["day"]!.AsObject();
        day.Remove("restExerciseStartIndex");
        day["nextExerciseIndex"] = 7;

        var restored = WorkDayEngine.Restore(
            PersistedDocument.FromJsonString(json.ToJsonString()));
        var duringRest = restored.Snapshot(At(9, 1, 40));

        // План сохранён, поэтому ротация показывает упражнение по времени.
        Assert.Equal(WorkDayPhase.Resting, duringRest.Phase);
        Assert.Equal(ExerciseCatalog.All[1], duringRest.CurrentExercise);
        Assert.Null(restored.Document().Day!.RestExerciseStartIndex);

        Assert.IsType<WorkDayCommandAccepted>(restored.FinishRest(At(9, 1, 40)));

        Assert.Equal(7, restored.Document().Day!.NextExerciseIndex);
    }

    [Fact]
    public void Plan_IsFixedAtStart_SettingsChangeDoesNotRewriteRunningRotation()
    {
        var engine = ShortEngine();
        OfferAndStartRest(engine);
        var plan = engine.Snapshot(At(9, 1)).Exercises;

        Assert.IsType<WorkDayCommandAccepted>(engine.UpdateSettings(
            At(9, 1, 30),
            RhythmSettings.Defaults with { ShortRestDuration = TimeSpan.FromMinutes(5) }));

        var duringRest = engine.Snapshot(At(9, 1, 30));
        Assert.Equal(plan, duringRest.Exercises);
        Assert.Equal(TimeSpan.FromMinutes(1), duringRest.RemainingRest);
        Assert.Equal(ExerciseCatalog.All[1], duringRest.CurrentExercise);

        // Отдых доигрывает прежние 90 секунд, несмотря на новые настройки.
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(9, 2, 30)).Phase);
    }

    [Fact]
    public void MealAndRotation_AfterFiveMinutesRotationEnds_MealContinues()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        Assert.IsType<WorkDayCommandAccepted>(engine.StartMeal(At(9, 10)));

        var plan = engine.Snapshot(At(9, 10)).Exercises;
        Assert.NotEmpty(plan);
        Assert.True(CoveredDuration(plan) >= RestKindProfile.MealRotationDuration);

        var beforeEnd = engine.Snapshot(At(9, 14, 59));
        Assert.NotNull(beforeEnd.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(1), beforeEnd.RemainingExercise);

        var afterEnd = engine.Snapshot(At(9, 15));
        Assert.Equal(WorkDayPhase.Resting, afterEnd.Phase);
        Assert.Null(afterEnd.CurrentExercise);
        Assert.Null(afterEnd.RemainingExercise);
        Assert.Null(afterEnd.NextExercise);
        Assert.Equal(TimeSpan.FromMinutes(55), afterEnd.RemainingRest);
        Assert.Equal(plan, afterEnd.Exercises);
    }

    [Fact]
    public void ProductionCatalog_MaxLongRestHasNoRepeatsAndAlternatesCategories()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromHours(12),
                longRestDuration: TimeSpan.FromMinutes(15)));
        engine.StartWorkDay(At(9));

        engine.Snapshot(At(10, 30));
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(10, 30)));
        var exercises = engine.Snapshot(At(10, 30)).Exercises;

        ExpectRotationPlan(exercises, TimeSpan.FromMinutes(15));
        Assert.True(exercises.Count <= 45);
    }

    [Fact]
    public void ProductionCatalog_MealFirstFiveMinutesHasNoRepeatsAndAlternatesCategories()
    {
        var engine = MealOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.StartMeal(At(9, 10));
        var exercises = engine.Snapshot(At(9, 10)).Exercises;

        ExpectRotationPlan(exercises, RestKindProfile.MealRotationDuration);
    }
}
