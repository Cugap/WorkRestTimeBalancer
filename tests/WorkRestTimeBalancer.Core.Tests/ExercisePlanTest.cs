using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class ExercisePlanTest
{
    private static Exercise MakeExercise(
        string id,
        TimeSpan duration,
        ExerciseCategory category = ExerciseCategory.Eyes) =>
        new(id: id, name: id, description: id, duration: duration, category: category);

    [Fact]
    public void PlanExercises_CoversDurationWithExactExerciseSum()
    {
        var catalog = new[]
        {
            MakeExercise("a", TimeSpan.FromSeconds(20)),
            MakeExercise("b", TimeSpan.FromSeconds(30), ExerciseCategory.Hands),
            MakeExercise("c", TimeSpan.FromSeconds(40), ExerciseCategory.Body),
        };

        var plan = ExercisePicker.PlanExercises(
            catalog: catalog,
            startIndex: 0,
            duration: TimeSpan.FromSeconds(50));

        Assert.Equal(new[] { "a", "b" }, plan.Exercises.Select(exercise => exercise.Id).ToArray());
        Assert.Equal(2, plan.NextIndex);
    }

    [Fact]
    public void PlanExercises_LastExerciseIsIncludedAndCutByPlanEnd()
    {
        var catalog = new[]
        {
            MakeExercise("a", TimeSpan.FromSeconds(30)),
            MakeExercise("b", TimeSpan.FromSeconds(30), ExerciseCategory.Hands),
        };

        var plan = ExercisePicker.PlanExercises(
            catalog: catalog,
            startIndex: 0,
            duration: TimeSpan.FromSeconds(40));

        Assert.Equal(new[] { "a", "b" }, plan.Exercises.Select(exercise => exercise.Id).ToArray());
        Assert.Equal(0, plan.NextIndex);
    }

    [Fact]
    public void PlanExercises_SmallCatalogWrapsAroundAndContinues()
    {
        var catalog = new[]
        {
            MakeExercise("a", TimeSpan.FromSeconds(20)),
            MakeExercise("b", TimeSpan.FromSeconds(20), ExerciseCategory.Hands),
            MakeExercise("c", TimeSpan.FromSeconds(20), ExerciseCategory.Body),
        };

        var plan = ExercisePicker.PlanExercises(
            catalog: catalog,
            startIndex: 2,
            duration: TimeSpan.FromSeconds(50));

        Assert.Equal(new[] { "c", "a", "b" }, plan.Exercises.Select(exercise => exercise.Id).ToArray());
        Assert.Equal(2, plan.NextIndex);
    }

    [Fact]
    public void PlanExercises_EmptyCatalog_ReturnsEmptyPlanAndPreservesCursor()
    {
        var plan = ExercisePicker.PlanExercises(
            catalog: Array.Empty<Exercise>(),
            startIndex: 2,
            duration: TimeSpan.FromMinutes(3));

        Assert.Empty(plan.Exercises);
        Assert.Equal(2, plan.NextIndex);
    }

    [Fact]
    public void PlanExercises_ZeroOrNegativeDuration_ReturnsEmptyPlanAndPreservesCursor()
    {
        var catalog = new[] { MakeExercise("a", TimeSpan.FromSeconds(20)) };

        var zero = ExercisePicker.PlanExercises(
            catalog: catalog,
            startIndex: 1,
            duration: TimeSpan.Zero);
        var negative = ExercisePicker.PlanExercises(
            catalog: catalog,
            startIndex: 1,
            duration: TimeSpan.FromSeconds(-5));

        Assert.Empty(zero.Exercises);
        Assert.Equal(1, zero.NextIndex);
        Assert.Empty(negative.Exercises);
        Assert.Equal(1, negative.NextIndex);
    }
}
