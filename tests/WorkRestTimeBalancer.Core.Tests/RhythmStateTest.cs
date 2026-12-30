using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

/// <summary>
/// Правила Ритма в модуле состояния: сидинг старта, сдвиг после паузы с
/// исключением «момент обеда — настенное время», отложения, пропуски,
/// продолжение ритма после отдыха и перенос настроек.
/// </summary>
public sealed class RhythmStateTest
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    /// <summary>Настройки по умолчанию: короткий каждые 25 минут, длинный каждые 90, обед в 13:00.</summary>
    private static readonly RhythmSettings Settings = RhythmSettings.Defaults;

    [Fact]
    public void StartWork_SeedsCountersFromStart_AndSchedulesNearestOffer()
    {
        var rhythm = new RhythmState();

        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        Assert.Equal(At(9, 25), rhythm.ShortAt);
        Assert.Equal(At(10, 30), rhythm.LongAt);
        Assert.Equal(At(13), rhythm.MealAt);
        Assert.False(rhythm.MealTaken);
        Assert.Equal(At(9, 25), rhythm.NextRestAt);
        Assert.Equal(RestKind.Short, rhythm.OfferKind);
        Assert.Equal(0, rhythm.PostponesUsed);
    }

    [Fact]
    public void Resume_ShiftsWorkCountersAndAnchor_ButMealStaysWallClock()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        rhythm.Resume(TimeSpan.FromMinutes(30), offerPending: false);

        Assert.Equal(At(9, 55), rhythm.ShortAt);
        Assert.Equal(At(11), rhythm.LongAt);
        // Момент обеда — настенное время: пауза его не сдвигает.
        Assert.Equal(At(13), rhythm.MealAt);
        Assert.Equal(At(9, 55), rhythm.NextRestAt);
    }

    [Fact]
    public void Resume_WithMealOffer_KeepsAnchorAtWallClockMeal()
    {
        var rhythm = new RhythmState();
        // Старт в 12:40: ближайшая точка — обед в 13:00, он важнее короткого в 13:05.
        rhythm.StartWork(At(12, 40), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();
        Assert.Equal(RestKind.Meal, rhythm.OfferKind);

        rhythm.Resume(TimeSpan.FromMinutes(30), offerPending: false);

        Assert.Equal(At(13), rhythm.NextRestAt);
        Assert.Equal(At(13, 35), rhythm.ShortAt);
        Assert.Equal(At(14, 40), rhythm.LongAt);
    }

    [Fact]
    public void Resume_WithPendingOffer_KeepsAnchorUntouched_ButShiftsCounters()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        rhythm.Resume(TimeSpan.FromMinutes(30), offerPending: true);

        // Ожидающее предложение ждёт возобновления в своём моменте.
        Assert.Equal(At(9, 25), rhythm.NextRestAt);
        Assert.Equal(At(9, 55), rhythm.ShortAt);
    }

    [Fact]
    public void Postpone_CountsItself_AndMovesAnchor_MealMovesMealPoint()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(12, 40), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        rhythm.Postpone(At(13), TimeSpan.FromMinutes(5), RestKind.Meal);

        Assert.Equal(1, rhythm.PostponesUsed);
        Assert.Equal(At(13, 5), rhythm.NextRestAt);
        Assert.Equal(At(13, 5), rhythm.MealAt);
    }

    [Fact]
    public void Postpone_OfShort_LeavesMealPointAlone()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        rhythm.Postpone(At(9, 25), TimeSpan.FromMinutes(5), RestKind.Short);

        Assert.Equal(1, rhythm.PostponesUsed);
        Assert.Equal(At(9, 30), rhythm.NextRestAt);
        Assert.Equal(At(13), rhythm.MealAt);
    }

    [Fact]
    public void Skip_Meal_MarksTakenAndDropsMealFromCounters()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(12, 40), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        rhythm.Skip(At(13), RestKind.Meal, Settings);

        Assert.True(rhythm.MealTaken);
        Assert.Null(rhythm.MealAt);
        Assert.Null(rhythm.Counters.MealAt);
        Assert.Equal(At(13, 25), rhythm.ShortAt);
    }

    [Fact]
    public void AfterRest_Short_RestartsOwnCounterAndShiftsLongByActualDuration()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        rhythm.AfterRest(RestKind.Short, At(9, 28), Settings, TimeSpan.FromMinutes(3));

        Assert.Equal(At(9, 53), rhythm.ShortAt);
        Assert.Equal(At(10, 33), rhythm.LongAt);
    }

    [Fact]
    public void CountersAfterRest_IsPure_DoesNotChangeState()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();

        var derived = rhythm.CountersAfterRest(RestKind.Short, At(9, 28), Settings, TimeSpan.FromMinutes(3));

        Assert.Equal(At(9, 53), derived.ShortAt);
        Assert.Equal(At(9, 25), rhythm.ShortAt);
    }

    [Fact]
    public void ScheduleNextOffer_OnTie_MealWins()
    {
        var rhythm = new RhythmState();
        rhythm.Restore(
            shortAt: At(13),
            longAt: At(13),
            mealAt: At(13),
            mealTaken: false,
            nextRestAt: null,
            offerKind: null,
            postponesUsed: 0);

        rhythm.ScheduleNextOffer();

        Assert.Equal(At(13), rhythm.NextRestAt);
        Assert.Equal(RestKind.Meal, rhythm.OfferKind);
    }

    [Fact]
    public void CountersWithPostponedOffer_ReplacesOfferedCounterWithReturnMoment()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();
        rhythm.Postpone(At(9, 25), TimeSpan.FromMinutes(5), RestKind.Short);

        var counters = rhythm.CountersWithPostponedOffer();

        Assert.Equal(At(9, 30), counters.ShortAt);
        Assert.Equal(At(10, 30), counters.LongAt);
        Assert.Equal(At(13), counters.MealAt);
    }

    [Fact]
    public void Rebase_SwapsIntervalAddends_AndRecomputesBaseMeal()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();
        var updated = Settings with { ShortRestInterval = TimeSpan.FromMinutes(30) };

        rhythm.Rebase(Settings, updated, initialMealAt: At(12));
        rhythm.ScheduleNextOffer();

        Assert.Equal(At(9, 30), rhythm.ShortAt);
        Assert.Equal(At(10, 30), rhythm.LongAt);
        Assert.Equal(At(12), rhythm.MealAt);
        Assert.Equal(At(9, 30), rhythm.NextRestAt);
    }

    [Fact]
    public void Rebase_KeepsPostponedMealMoment()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(12, 40), Settings, initialMealAt: At(13));
        rhythm.ScheduleNextOffer();
        rhythm.Postpone(At(13), TimeSpan.FromMinutes(5), RestKind.Meal);
        var updated = Settings with { ShortRestInterval = TimeSpan.FromMinutes(30) };

        rhythm.Rebase(Settings, updated, initialMealAt: At(12));

        // Отложенный обед сохраняет свой момент: отложение — часть текущего
        // предложения, а настройки меняют только базовое время обеда.
        Assert.Equal(At(13, 5), rhythm.MealAt);
    }

    [Fact]
    public void Clear_EmptiesSchedule_ButKeepsMealTaken()
    {
        var rhythm = new RhythmState();
        rhythm.StartWork(At(9), Settings, initialMealAt: At(13));
        rhythm.TakeMeal();

        rhythm.Clear();

        Assert.Null(rhythm.ShortAt);
        Assert.Null(rhythm.LongAt);
        Assert.Null(rhythm.MealAt);
        Assert.Null(rhythm.NextRestAt);
        Assert.Null(rhythm.OfferKind);
        Assert.True(rhythm.MealTaken);
    }

    [Fact]
    public void Restore_KeepsRawMeal_ButTakenMealIsNeverOfferedAgain()
    {
        var rhythm = new RhythmState();
        rhythm.Restore(
            shortAt: null,
            longAt: null,
            mealAt: At(13),
            mealTaken: true,
            nextRestAt: null,
            offerKind: null,
            postponesUsed: 0);

        // Сырой момент сохраняется как есть: документ мапится ровно один раз.
        Assert.Equal(At(13), rhythm.MealAt);
        // Состоявшийся обед больше не предлагается: планировщик видит счётчик без него.
        Assert.Null(rhythm.Counters.MealAt);
    }
}
