namespace WorkRestTimeBalancer.Core;

/// <summary>План ротации: упражнения и курсор после последнего в плане.</summary>
public sealed record ExercisePlan(IReadOnlyList<Exercise> Exercises, int NextIndex);

/// <summary>Построение плана ротации упражнений.</summary>
public static class ExercisePicker
{
    /// <summary>
    /// Построить план ротации: упражнения подряд с <paramref name="startIndex"/>,
    /// пока сумма их длительностей не покроет <paramref name="duration"/>.
    /// </summary>
    /// <remarks>
    /// Последнее упражнение может выйти за границу <paramref name="duration"/>:
    /// оно обрезается концом отдыха или концом ротации. Каталог идёт по кругу,
    /// поэтому маленький набор может замкнуться и пойти на второй круг.
    /// </remarks>
    public static ExercisePlan PlanExercises(
        IReadOnlyList<Exercise> catalog,
        int startIndex,
        TimeSpan duration)
    {
        if (catalog.Count == 0 || duration <= TimeSpan.Zero)
        {
            return new ExercisePlan(Array.Empty<Exercise>(), startIndex);
        }

        var cursor = startIndex;
        var taken = new List<Exercise>();
        var covered = TimeSpan.Zero;
        while (covered < duration)
        {
            var exercise = catalog[cursor];
            taken.Add(exercise);
            covered += exercise.Duration;
            cursor = (cursor + 1) % catalog.Count;
        }

        return new ExercisePlan(Array.AsReadOnly(taken.ToArray()), cursor);
    }
}
