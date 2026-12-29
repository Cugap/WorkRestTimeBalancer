namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Числа и правила вида отдыха для ритма. Таблица задаёт длительности и
/// приоритет, а <see cref="RestRotationDurationForPlanned"/> — правило ротации.
/// Остальной код спрашивает их, а не повторяет switch по <see cref="RestKind"/>.
/// </summary>
public sealed class RestKindProfile
{
    /// <summary>
    /// Предел ротации на обеде: обед — время поесть и отдохнуть, поэтому
    /// упражнения идут только первые 5 минут (или весь обед, если он короче).
    /// </summary>
    public static TimeSpan MealRotationDuration { get; } = TimeSpan.FromMinutes(5);

    private static readonly RestKindProfile ShortProfile = new(
        duration: settings => settings.ShortRestDuration,
        rotationDuration: settings => RestRotationDurationForPlanned(
            RestKind.Short,
            settings.ShortRestDuration),
        priority: 2);

    private static readonly RestKindProfile LongProfile = new(
        duration: settings => settings.LongRestDuration,
        rotationDuration: settings => RestRotationDurationForPlanned(
            RestKind.Long,
            settings.LongRestDuration),
        priority: 1);

    private static readonly RestKindProfile MealProfile = new(
        duration: settings => settings.MealDuration,
        rotationDuration: settings => RestRotationDurationForPlanned(
            RestKind.Meal,
            settings.MealDuration),
        priority: 0);

    public RestKindProfile(
        Func<RhythmSettings, TimeSpan> duration,
        Func<RhythmSettings, TimeSpan> rotationDuration,
        int priority)
    {
        ArgumentNullException.ThrowIfNull(duration);
        ArgumentNullException.ThrowIfNull(rotationDuration);
        Duration = duration;
        RotationDuration = rotationDuration;
        Priority = priority;
    }

    /// <summary>Плановая длительность отдыха по действующим настройкам.</summary>
    public Func<RhythmSettings, TimeSpan> Duration { get; }

    /// <summary>
    /// Сколько длится ротация упражнений по действующим настройкам: короткий и
    /// длинный отдых ротируются целиком, обед — не дольше <see cref="MealRotationDuration"/>.
    /// </summary>
    public Func<RhythmSettings, TimeSpan> RotationDuration { get; }

    /// <summary>
    /// Порядок при совпадении моментов: меньше — важнее. Обед вытесняет длинный
    /// отдых, длинный — короткий, поэтому отдыхи не идут очередью.
    /// </summary>
    public int Priority { get; }

    /// <summary>
    /// Длительность ротации <paramref name="kind"/> для плановой длительности
    /// отдыха <paramref name="plannedDuration"/>: короткий и длинный отдых
    /// ротируются целиком, обед — не дольше <see cref="MealRotationDuration"/>.
    /// </summary>
    public static TimeSpan RestRotationDurationForPlanned(RestKind kind, TimeSpan plannedDuration) =>
        kind == RestKind.Meal && plannedDuration > MealRotationDuration
            ? MealRotationDuration
            : plannedDuration;

    /// <summary>Свойства <paramref name="kind"/>: длительности и приоритет.</summary>
    public static RestKindProfile For(RestKind kind) => kind switch
    {
        RestKind.Short => ShortProfile,
        RestKind.Long => LongProfile,
        RestKind.Meal => MealProfile,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Плановая длительность <paramref name="kind"/> по настройкам <paramref name="settings"/>.</summary>
    public static TimeSpan RestDuration(RestKind kind, RhythmSettings settings) =>
        For(kind).Duration(settings);

    /// <summary>Длительность ротации упражнений <paramref name="kind"/> по настройкам <paramref name="settings"/>.</summary>
    public static TimeSpan RestRotationDuration(RestKind kind, RhythmSettings settings) =>
        For(kind).RotationDuration(settings);

    /// <summary>Порядок выбора <paramref name="kind"/> при совпадении моментов: обед, длинный, короткий.</summary>
    public static int RestPriority(RestKind kind) => For(kind).Priority;
}
