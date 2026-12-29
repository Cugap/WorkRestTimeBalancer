namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Три счётчика ритма: когда наступит следующий короткий отдых, следующий
/// длинный и когда предлагается обед.
/// </summary>
public readonly record struct RestCounters
{
    public RestCounters(DateTime? shortAt = null, DateTime? longAt = null, DateTime? mealAt = null)
    {
        ShortAt = shortAt;
        LongAt = longAt;
        MealAt = mealAt;
    }

    public DateTime? ShortAt { get; init; }

    public DateTime? LongAt { get; init; }

    public DateTime? MealAt { get; init; }
    /// <summary>
    /// Счётчики после отдыха вида <paramref name="kind"/>, закончившегося в
    /// <paramref name="endedAt"/>.
    /// </summary>
    /// <remarks>
    /// Обед и длинный отдых начинают ритм заново от своего конца: оба счётчика
    /// переезжают на интервал от <paramref name="endedAt"/>. Короткий отдых
    /// перезапускает только свой счётчик, а счётчик длинного сдвигает на
    /// <paramref name="shortRestDuration"/>: время отдыха не считается работой,
    /// но и не отдаляет длинный отдых.
    /// </remarks>
    public static RestCounters AfterRest(
        RestCounters counters,
        RestKind kind,
        DateTime endedAt,
        RhythmSettings settings,
        TimeSpan shortRestDuration)
    {
        var shortAt = endedAt.Add(settings.ShortRestInterval);
        if (kind == RestKind.Short)
        {
            return new RestCounters(
                shortAt,
                counters.LongAt?.Add(shortRestDuration),
                counters.MealAt);
        }

        return new RestCounters(
            shortAt,
            endedAt.Add(settings.LongRestInterval),
            kind == RestKind.Meal ? null : counters.MealAt);
    }

    /// <summary>
    /// Счётчики после пропуска отдыха вида <paramref name="kind"/> в момент
    /// <paramref name="skippedAt"/>.
    /// </summary>
    /// <remarks>
    /// Пропуск не создаёт долга: счётчик короткого отдыха начинается заново от
    /// момента пропуска, а счётчик длинного не обнуляется — следующий длинный
    /// наступает через интервал от плановой точки пропущенного, а если пропуск
    /// случился позже этого срока, то от момента пропуска. Пропущенный обед
    /// ничего не переносит: он предлагается только раз за рабочий день, но
    /// вытесненную им длинную точку тоже отодвигает — иначе следующий снимок
    /// предложил бы длинный отдых сразу после пропущенного обеда.
    /// </remarks>
    public static RestCounters AfterSkip(
        RestCounters counters,
        RestKind kind,
        DateTime skippedAt,
        RhythmSettings settings)
    {
        var shortAt = skippedAt.Add(settings.ShortRestInterval);
        if (kind == RestKind.Long)
        {
            var planned = counters.LongAt ?? skippedAt;
            var nextLong = planned.Add(settings.LongRestInterval);
            return new RestCounters(
                shortAt,
                nextLong > skippedAt ? nextLong : skippedAt.Add(settings.LongRestInterval),
                counters.MealAt);
        }

        // Обед с приоритетом мог вытеснить длинный отдых, точка которого уже
        // прошла: сдвигаем её так, чтобы пропуск не создавал долга.
        var longAt = counters.LongAt;
        return new RestCounters(
            shortAt,
            longAt is not null && !(longAt.Value > skippedAt)
                ? skippedAt.Add(settings.LongRestInterval)
                : longAt,
            kind == RestKind.Meal ? null : counters.MealAt);
    }

    /// <summary>
    /// Ближайшая точка отдыха по счётчикам: минимальная по моменту, при
    /// совпадении побеждает более важный вид (обед, длинный, короткий). Null —
    /// отдыхов больше нет.
    /// </summary>
    public static (DateTime At, RestKind Kind)? Nearest(RestCounters counters)
    {
        var candidates = new List<(DateTime At, RestKind Kind)>(3);
        if (counters.ShortAt is not null)
        {
            candidates.Add((counters.ShortAt.Value, RestKind.Short));
        }

        if (counters.LongAt is not null)
        {
            candidates.Add((counters.LongAt.Value, RestKind.Long));
        }

        if (counters.MealAt is not null)
        {
            candidates.Add((counters.MealAt.Value, RestKind.Meal));
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        candidates.Sort(ComparePoints);
        return candidates[0];
    }

    /// <summary>Порядок точек отдыха: по моменту, при равенстве — по приоритету вида.</summary>
    public static int ComparePoints((DateTime At, RestKind Kind) a, (DateTime At, RestKind Kind) b)
    {
        var byMoment = a.At.CompareTo(b.At);
        return byMoment != 0 ? byMoment : RestKindProfile.RestPriority(a.Kind) - RestKindProfile.RestPriority(b.Kind);
    }
}
