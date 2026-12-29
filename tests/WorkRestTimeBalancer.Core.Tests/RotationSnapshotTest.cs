using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class RotationSnapshotTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    /// <summary>
    /// Набор с известными длительностями: цикл из трёх упражнений занимает 2
    /// минуты, поэтому план длинного отдыха детерминирован.
    /// </summary>
    private static readonly Exercise[] Catalog =
    [
        new Exercise(
            id: "eyes-one",
            name: "eyes-one",
            description: "eyes-one",
            duration: TimeSpan.FromSeconds(30),
            category: ExerciseCategory.Eyes),
        new Exercise(
            id: "hands-one",
            name: "hands-one",
            description: "hands-one",
            duration: TimeSpan.FromSeconds(40),
            category: ExerciseCategory.Hands),
        new Exercise(
            id: "body-one",
            name: "body-one",
            description: "body-one",
            duration: TimeSpan.FromSeconds(50),
            category: ExerciseCategory.Body),
    ];

    /// <summary>Движок, в котором короткие отдыхи не мешают проверять длинный.</summary>
    private static WorkDayEngine LongOnlyEngine() =>
        new(
            settings: new RhythmSettings(shortRestInterval: TimeSpan.FromHours(12)),
            catalog: Catalog);

    /// <summary>
    /// Движок с коротким отдыхом на 90 секунд: план из трёх упражнений (120 с)
    /// обрезается концом отдыха.
    /// </summary>
    private static WorkDayEngine ShortOnlyEngine() =>
        new(
            settings: new RhythmSettings(
                longRestInterval: TimeSpan.FromHours(12),
                shortRestDuration: TimeSpan.FromSeconds(90)),
            catalog: Catalog);

    [Fact]
    public void RotationSnapshot_AtLongRestStart_CurrentIsFirstPlanExercise()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));
        engine.StartRest(At(10, 30));

        var snapshot = engine.Snapshot(At(10, 30));

        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        // 10 минут при цикле набора в 2 минуты — пять полных кругов.
        Assert.Equal(15, snapshot.Exercises.Count);
        Assert.Equal(Catalog, snapshot.Exercises.Take(3).ToArray());
        Assert.Equal(Catalog[0], snapshot.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(30), snapshot.RemainingExercise);
        Assert.Equal(Catalog[1], snapshot.NextExercise);
    }

    [Fact]
    public void RotationSnapshot_AfterFirstDuration_CurrentBecomesSecond()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));
        engine.StartRest(At(10, 30));

        var snapshot = engine.Snapshot(At(10, 30, 30));

        Assert.Equal(Catalog[1], snapshot.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(40), snapshot.RemainingExercise);
        Assert.Equal(Catalog[2], snapshot.NextExercise);
    }

    [Fact]
    public void RotationSnapshot_AfterLastExercise_RotationEndedPlanPreserved()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));
        engine.StartRest(At(10, 30));

        var lastSecond = engine.Snapshot(At(10, 39, 59));

        Assert.Equal(WorkDayPhase.Resting, lastSecond.Phase);
        Assert.Equal(Catalog[2], lastSecond.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(1), lastSecond.RemainingExercise);
        Assert.Null(lastSecond.NextExercise);
        Assert.Equal(15, lastSecond.Exercises.Count);

        var afterRest = engine.Snapshot(At(10, 40));

        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Null(afterRest.CurrentExercise);
        Assert.Null(afterRest.RemainingExercise);
        Assert.Null(afterRest.NextExercise);
        Assert.Empty(afterRest.Exercises);
    }

    [Fact]
    public void RotationSnapshot_OutsideRest_AllRotationFieldsNullAndNoExercises()
    {
        var engine = LongOnlyEngine();

        var notStarted = engine.Snapshot(At(9));
        Assert.Null(notStarted.CurrentExercise);
        Assert.Null(notStarted.RemainingExercise);
        Assert.Null(notStarted.NextExercise);
        Assert.Empty(notStarted.Exercises);

        engine.StartWorkDay(At(9));
        var running = engine.Snapshot(At(9, 30));
        Assert.Equal(WorkDayPhase.Running, running.Phase);
        Assert.Null(running.CurrentExercise);
        Assert.Null(running.RemainingExercise);
        Assert.Null(running.NextExercise);
        Assert.Empty(running.Exercises);

        var offered = engine.Snapshot(At(10, 30));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Null(offered.CurrentExercise);
        Assert.Null(offered.RemainingExercise);
        Assert.Null(offered.NextExercise);

        engine.StartRest(At(10, 30));
        engine.FinishRest(At(10, 31));
        var afterRest = engine.Snapshot(At(10, 31));
        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Null(afterRest.CurrentExercise);
        Assert.Null(afterRest.RemainingExercise);
        Assert.Null(afterRest.NextExercise);
        Assert.Empty(afterRest.Exercises);
    }

    [Fact]
    public void RotationSnapshot_AfterRestoreInMiddleOfRest_CurrentExerciseIsSame()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));
        engine.StartRest(At(10, 30));
        var before = engine.Snapshot(At(10, 30, 45));

        var document = PersistedDocument.FromJsonString(
            engine.Document().ToJsonString());
        var restored = WorkDayEngine.Restore(document, catalog: Catalog);
        var after = restored.Snapshot(At(10, 30, 45));

        Assert.Equal(Catalog[1], before.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(25), before.RemainingExercise);
        Assert.Equal(WorkDayPhase.Resting, after.Phase);
        Assert.Equal(before.CurrentExercise, after.CurrentExercise);
        Assert.Equal(before.RemainingExercise, after.RemainingExercise);
        Assert.Equal(before.NextExercise, after.NextExercise);

        var later = restored.Snapshot(At(10, 31));
        Assert.Equal(Catalog[1], later.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(10), later.RemainingExercise);
    }

    [Fact]
    public void RotationSnapshot_ShortRest_LastExerciseCutByRestEnd()
    {
        var engine = ShortOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.StartRest(At(9, 25));

        var started = engine.Snapshot(At(9, 25));
        Assert.Equal(3, started.Exercises.Count);
        Assert.Equal(Catalog[0], started.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(30), started.RemainingExercise);
        Assert.Equal(Catalog[1], started.NextExercise);

        // Отдых длится 90 секунд: третье упражнение начинается на 70-й секунде
        // и обрезается концом ротации на 90-й, а не идёт все свои 50 секунд.
        var lastSlot = engine.Snapshot(At(9, 26, 20));
        Assert.Equal(WorkDayPhase.Resting, lastSlot.Phase);
        Assert.Equal(Catalog[2], lastSlot.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(10), lastSlot.RemainingExercise);
        Assert.Null(lastSlot.NextExercise);
        Assert.Equal(TimeSpan.FromSeconds(10), lastSlot.RemainingRest);

        var afterRest = engine.Snapshot(At(9, 26, 30));
        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Null(afterRest.CurrentExercise);
        Assert.Null(afterRest.RemainingExercise);
        Assert.Null(afterRest.NextExercise);
    }
}
