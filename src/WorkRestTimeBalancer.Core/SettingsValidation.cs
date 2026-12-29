namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Проверка диапазонов настроек, вводимых пользователем.
/// </summary>
public static class SettingsValidation
{
    /// <summary>
    /// Первое отклонение диапазонов в <paramref name="settings"/> в порядке
    /// полей; null, если настройки допустимы. Порядок фиксирован, чтобы отказ
    /// был воспроизводимым: рабочее окно, короткий отдых, длинный отдых, обед.
    /// </summary>
    /// <remarks>
    /// Правила обеда: длительность положительная, а сам обед целиком помещается
    /// в рабочее окно — начало не раньше начала окна, конец не позже конца окна.
    /// </remarks>
    public static RejectionReason? Violation(RhythmSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.WorkStart.CompareTo(settings.WorkEnd) >= 0)
        {
            return RejectionReason.WorkWindowStartNotBeforeEnd;
        }

        if (!Within(
            settings.ShortRestInterval,
            RhythmSettings.MinShortRestInterval,
            RhythmSettings.MaxShortRestInterval))
        {
            return RejectionReason.ShortRestIntervalOutOfRange;
        }

        if (!Within(
            settings.ShortRestDuration,
            RhythmSettings.MinShortRestDuration,
            RhythmSettings.MaxShortRestDuration))
        {
            return RejectionReason.ShortRestDurationOutOfRange;
        }

        if (!Within(
            settings.LongRestInterval,
            RhythmSettings.MinLongRestInterval,
            RhythmSettings.MaxLongRestInterval))
        {
            return RejectionReason.LongRestIntervalOutOfRange;
        }

        if (!Within(
            settings.LongRestDuration,
            RhythmSettings.MinLongRestDuration,
            RhythmSettings.MaxLongRestDuration))
        {
            return RejectionReason.LongRestDurationOutOfRange;
        }

        if (settings.MealDuration <= TimeSpan.Zero)
        {
            return RejectionReason.MealDurationNotPositive;
        }

        if (!MealFits(settings))
        {
            return RejectionReason.MealNotInsideWorkWindow;
        }

        return null;
    }

    /// <summary>
    /// Объяснение отказа <see cref="Violation"/> словами. Одно место, где
    /// правило названо человеку: тем же текстом отвечают экран настроек и отказ
    /// импорта файла, поэтому подсказки не расходятся с диапазонами.
    /// </summary>
    public static string ViolationText(RejectionReason reason) => reason switch
    {
        RejectionReason.WorkWindowStartNotBeforeEnd =>
            "Начало рабочего окна должно быть раньше конца",
        RejectionReason.ShortRestIntervalOutOfRange =>
            "Интервал короткого отдыха — от 20 до 30 минут",
        RejectionReason.ShortRestDurationOutOfRange =>
            "Длительность короткого отдыха — от 20 секунд до 5 минут",
        RejectionReason.LongRestIntervalOutOfRange =>
            "Интервал длинного отдыха — от 1 до 2 часов",
        RejectionReason.LongRestDurationOutOfRange =>
            "Длительность длинного отдыха — от 5 до 15 минут",
        RejectionReason.MealDurationNotPositive =>
            "Длительность обеда должна быть больше нуля",
        RejectionReason.MealNotInsideWorkWindow =>
            "Обед должен целиком помещаться в рабочее окно",
        _ => throw new ArgumentException("не отказ по настройкам", nameof(reason)),
    };

    private static bool Within(TimeSpan value, TimeSpan min, TimeSpan max) =>
        value >= min && value <= max;

    /// <summary>Обед целиком лежит внутри рабочего окна одних суток.</summary>
    private static bool MealFits(RhythmSettings settings)
    {
        var windowStart = SecondsOfDay(settings.WorkStart);
        var windowEnd = SecondsOfDay(settings.WorkEnd);
        var mealStart = SecondsOfDay(settings.MealStart);
        var mealEnd = mealStart + (settings.MealDuration.Ticks / TimeSpan.TicksPerSecond);
        return mealStart >= windowStart && mealEnd <= windowEnd;
    }

    private static long SecondsOfDay(ClockTime time) =>
        (time.Hour * 3600L) + (time.Minute * 60L);
}
