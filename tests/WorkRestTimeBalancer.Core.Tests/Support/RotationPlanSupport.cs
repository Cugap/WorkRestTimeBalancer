using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

/// <summary>Общие проверки плана ротации, как в Dart-тестах.</summary>
internal static class RotationPlanSupport
{
    /// <summary>Суммарная длительность плана: ротация покрывает ею свою границу.</summary>
    public static TimeSpan CoveredDuration(IReadOnlyList<Exercise> exercises)
    {
        var sum = TimeSpan.Zero;
        foreach (var exercise in exercises)
        {
            sum += exercise.Duration;
        }

        return sum;
    }

    /// <summary>
    /// Инварианты плана ротации: план покрывает окно <paramref name="window"/>,
    /// внутри него нет повторов, а соседние упражнения из разных категорий.
    /// </summary>
    public static void ExpectRotationPlan(IReadOnlyList<Exercise> exercises, TimeSpan window)
    {
        Assert.True(
            CoveredDuration(exercises) >= window,
            "план покрывает окно ротации");
        Assert.True(
            exercises.Select(exercise => exercise.Id).Distinct(StringComparer.Ordinal).Count() == exercises.Count,
            "внутри одного отдыха повторов нет");
        for (var index = 1; index < exercises.Count; index++)
        {
            Assert.True(
                exercises[index].Category != exercises[index - 1].Category,
                "соседние упражнения из разных категорий");
        }
    }
}
