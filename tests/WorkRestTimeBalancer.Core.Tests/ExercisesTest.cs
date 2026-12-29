using WorkRestTimeBalancer.Core;
using Xunit;
using static WorkRestTimeBalancer.Core.Tests.RotationPlanSupport;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class ExercisesTest
{
    /// <summary>
    /// Движок с коротким ритмом и рабочим окном на все сутки: тесты набора
    /// упражнений проходят много отдыхов и не должны упираться в конец окна.
    /// </summary>
    private static WorkDayEngine Engine() => new(
        settings: new RhythmSettings(
            workStart: new ClockTime(0, 0),
            workEnd: new ClockTime(23, 59),
            shortRestInterval: TimeSpan.FromMinutes(1),
            shortRestDuration: TimeSpan.FromSeconds(20),
            longRestInterval: TimeSpan.FromHours(12)));

    private static string CategoryName(ExerciseCategory category) => category switch
    {
        ExerciseCategory.Eyes => "eyes",
        ExerciseCategory.Hands => "hands",
        ExerciseCategory.Body => "body",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    [Fact]
    public void Catalog_HasFortyToEightyExercises()
    {
        Assert.InRange(ExerciseCatalog.All.Count, 40, 80);
    }

    [Fact]
    public void Catalog_EachCategoryHasExactlyTwentyExercises()
    {
        foreach (var category in Enum.GetValues<ExerciseCategory>())
        {
            var count = ExerciseCatalog.All.Count(exercise => exercise.Category == category);

            Assert.True(count == 20, $"категория {CategoryName(category)}");
        }
    }

    [Fact]
    public void Catalog_ExerciseIdStartsWithCategoryName()
    {
        foreach (var exercise in ExerciseCatalog.All)
        {
            Assert.StartsWith($"{CategoryName(exercise.Category)}-", exercise.Id);
        }
    }

    [Fact]
    public void Catalog_AdjacentExercisesFromDifferentCategoriesIncludingWrap()
    {
        for (var index = 0; index < ExerciseCatalog.All.Count; index++)
        {
            var current = ExerciseCatalog.All[index];
            var next = ExerciseCatalog.All[(index + 1) % ExerciseCatalog.All.Count];

            Assert.True(
                next.Category != current.Category,
                $"{current.Id} → {next.Id}");
        }
    }

    [Fact]
    public void Catalog_ExerciseHasNameDescriptionDurationAndCategory()
    {
        foreach (var exercise in ExerciseCatalog.All)
        {
            Assert.NotEmpty(exercise.Id);
            Assert.NotEmpty(exercise.Name.Trim());
            Assert.NotEmpty(exercise.Description.Trim());
            Assert.True(exercise.Duration > TimeSpan.Zero);
        }
    }

    [Fact]
    public void Catalog_HasExercisesOfAllThreeCategories()
    {
        var categories = ExerciseCatalog.All
            .Select(exercise => exercise.Category)
            .ToHashSet();

        Assert.Equal(Enum.GetValues<ExerciseCategory>().ToHashSet(), categories);
    }

    [Fact]
    public void Catalog_ExerciseIdsAreUnique()
    {
        var ids = ExerciseCatalog.All.Select(exercise => exercise.Id).ToHashSet();

        Assert.Equal(ExerciseCatalog.All.Count, ids.Count);
    }

    [Fact]
    public void ShortRestPlan_CoversWholeShortRestAndStartsAtCursor()
    {
        var engine = Engine();
        var now = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Unspecified);
        engine.StartWorkDay(now);
        now = now.Add(TimeSpan.FromMinutes(1));
        engine.Snapshot(now);
        engine.StartRest(now);

        var snapshot = engine.Snapshot(now);

        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.NotEmpty(snapshot.Exercises);
        Assert.Equal(ExerciseCatalog.All[0], snapshot.Exercises[0]);
        Assert.True(CoveredDuration(snapshot.Exercises) >= TimeSpan.FromSeconds(20));
        Assert.Equal(ExerciseCatalog.All[0], snapshot.CurrentExercise);
        // Первое упражнение длиннее 20-секундного отдыха: остаток обрезан его
        // концом, а не полной длительностью упражнения.
        Assert.Equal(TimeSpan.FromSeconds(20), snapshot.RemainingExercise);
    }

    [Fact]
    public void ShortRestPlan_CurrentExerciseChangesAfterItsDuration()
    {
        // Короткий отдых 90 секунд: первые три упражнения набора идут по 30.
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(1),
                shortRestDuration: TimeSpan.FromSeconds(90),
                longRestInterval: TimeSpan.FromHours(12)));
        var now = new DateTime(2026, 3, 4, 9, 0, 0, DateTimeKind.Unspecified);
        engine.StartWorkDay(now);
        now = now.Add(TimeSpan.FromMinutes(1));
        engine.Snapshot(now);
        engine.StartRest(now);

        var started = engine.Snapshot(now);
        Assert.Equal(ExerciseCatalog.All[0], started.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(30), started.RemainingExercise);
        Assert.Equal(ExerciseCatalog.All[1], started.NextExercise);

        var afterFirst = engine.Snapshot(now.Add(TimeSpan.FromSeconds(30)));
        Assert.Equal(ExerciseCatalog.All[1], afterFirst.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(30), afterFirst.RemainingExercise);
        Assert.Equal(ExerciseCatalog.All[2], afterFirst.NextExercise);
        Assert.Equal(3, afterFirst.Exercises.Count);

        var afterSecond = engine.Snapshot(now.Add(TimeSpan.FromSeconds(60)));
        Assert.Equal(ExerciseCatalog.All[2], afterSecond.CurrentExercise);
        Assert.Equal(TimeSpan.FromSeconds(30), afterSecond.RemainingExercise);
        Assert.Null(afterSecond.NextExercise);
    }

    [Fact]
    public void OutsideRest_NoExercisesAndNoRotation()
    {
        var engine = Engine();
        var now = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Unspecified);
        engine.StartWorkDay(now);

        var notStarted = engine.Snapshot(now);
        Assert.Empty(notStarted.Exercises);
        Assert.Null(notStarted.CurrentExercise);
        Assert.Null(notStarted.RemainingExercise);
        Assert.Null(notStarted.NextExercise);

        now = now.Add(TimeSpan.FromMinutes(1));
        var offered = engine.Snapshot(now);
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Empty(offered.Exercises);

        engine.StartRest(now);
        engine.FinishRest(now);

        var afterRest = engine.Snapshot(now);
        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Empty(afterRest.Exercises);
        Assert.Null(afterRest.CurrentExercise);
    }

    [Fact]
    public void NaturalRestEnd_MovesCursorPastPlan()
    {
        var engine = Engine();
        var now = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Unspecified);
        engine.StartWorkDay(now);

        var shown = new List<Exercise>();
        for (var i = 0; i < 3; i++)
        {
            now = now.Add(TimeSpan.FromMinutes(1));
            engine.Snapshot(now);
            engine.StartRest(now);
            shown.Add(engine.Snapshot(now).CurrentExercise!);
            now = now.Add(TimeSpan.FromSeconds(20));
            Assert.Equal(WorkDayPhase.Running, engine.Snapshot(now).Phase);
        }

        Assert.Equal(ExerciseCatalog.All.Take(3).ToArray(), shown.ToArray());
    }

    [Fact]
    public void AfterCatalogEnd_CircleStartsAgain()
    {
        var engine = Engine();
        var now = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Unspecified);
        engine.StartWorkDay(now);

        var shown = new List<Exercise>();
        for (var i = 0; i <= ExerciseCatalog.All.Count; i++)
        {
            now = now.Add(TimeSpan.FromMinutes(1));
            engine.Snapshot(now);
            engine.StartRest(now);
            shown.Add(engine.Snapshot(now).CurrentExercise!);
            now = now.Add(TimeSpan.FromSeconds(20));
            engine.Snapshot(now);
        }

        Assert.Equal(
            ExerciseCatalog.All.ToArray(),
            shown.Take(ExerciseCatalog.All.Count).ToArray());
        Assert.Equal(ExerciseCatalog.All[0], shown[^1]);
    }

    [Fact]
    public void Exercise_DoesNotRepeatPreviousRestExercise()
    {
        var engine = Engine();
        var now = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Unspecified);
        engine.StartWorkDay(now);

        Exercise NextExercise()
        {
            now = now.Add(TimeSpan.FromMinutes(1));
            engine.Snapshot(now);
            engine.StartRest(now);
            var exercise = engine.Snapshot(now).CurrentExercise!;
            now = now.Add(TimeSpan.FromSeconds(20));
            engine.Snapshot(now);
            return exercise;
        }

        Exercise? previous = null;
        for (var i = 0; i < ExerciseCatalog.All.Count; i++)
        {
            var exercise = NextExercise();
            Assert.NotEqual<Exercise?>(previous, exercise);
            previous = exercise;
        }
    }

    [Fact]
    public void SkippedRest_DoesNotSpendExercise()
    {
        var engine = Engine();
        var now = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Unspecified);
        engine.StartWorkDay(now);

        now = now.Add(TimeSpan.FromMinutes(1));
        engine.Snapshot(now);
        engine.SkipRest(now);

        now = now.Add(TimeSpan.FromMinutes(1));
        engine.Snapshot(now);
        engine.StartRest(now);

        Assert.Equal(ExerciseCatalog.All[0], engine.Snapshot(now).CurrentExercise);
    }
}
