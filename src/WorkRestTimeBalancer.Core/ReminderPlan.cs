namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Раскладка напоминаний: ближайшие точки отдыха вперёд от счётчиков ритма.
/// </summary>
/// <remarks>
/// Единственный вход: счётчики и настройки. Правила продвижения берутся из
/// <see cref="RestCounters.AfterRest"/> — те же, что у настоящего ритма, поэтому
/// раскладка не расходится с тем, что произойдёт на самом деле. Пустой список
/// означает «отменить всё».
/// </remarks>
public static class ReminderPlan
{
    public static IReadOnlyList<RestReminder> PlanReminders(
        RestCounters counters,
        DateTime from,
        DateTime workWindowEndsAt,
        RhythmSettings settings,
        int limit)
    {
        var shortAt = counters.ShortAt;
        var longAt = counters.LongAt;
        var mealAt = counters.MealAt;
        var reminders = new List<RestReminder>();
        while (reminders.Count < limit)
        {
            var point = RestCounters.Nearest(new RestCounters(
                shortAt: WithinWindow(shortAt, from, workWindowEndsAt),
                longAt: WithinWindow(longAt, from, workWindowEndsAt),
                mealAt: WithinWindow(mealAt, from, workWindowEndsAt)));
            if (point is null)
            {
                break;
            }

            var (at, kind) = point.Value;
            var duration = RestKindProfile.RestDuration(kind, settings);
            reminders.Add(RestReminder.Planned(at, kind, settings));
            var next = RestCounters.AfterRest(
                counters: new RestCounters(shortAt, longAt, mealAt),
                kind: kind,
                endedAt: at.Add(duration),
                settings: settings,
                shortRestDuration: duration);
            shortAt = next.ShortAt;
            longAt = next.LongAt;
            mealAt = next.MealAt;
        }

        return Array.AsReadOnly(reminders.ToArray());
    }

    /// <summary>
    /// Точка остаётся в раскладке, только если она впереди <paramref name="from"/>
    /// и до конца рабочего окна: отдых за концом окна не предлагается.
    /// </summary>
    private static DateTime? WithinWindow(DateTime? at, DateTime from, DateTime endsAt) =>
        at is not null && at.Value > from && at.Value < endsAt ? at : null;
}
