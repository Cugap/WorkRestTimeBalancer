using WorkRestTimeBalancer.Core;
using Xunit;
using static WorkRestTimeBalancer.Core.Tests.RotationPlanSupport;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class LongRestTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    /// <summary>Движок, в котором короткие отдыхи не мешают проверять длинный.</summary>
    private static WorkDayEngine LongOnlyEngine() =>
        new(settings: new RhythmSettings(shortRestInterval: TimeSpan.FromHours(12)));

    private static Exercise MakeExercise(string id, ExerciseCategory category) =>
        new(id: id, name: id, description: id, duration: TimeSpan.FromSeconds(30), category: category);

    [Fact]
    public void RestOffer_AfterNinetyMinutesOffersLongRestForTenMinutes()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));

        var before = engine.Snapshot(At(10, 29, 59));
        Assert.Equal(WorkDayPhase.Running, before.Phase);
        Assert.Equal(TimeSpan.FromSeconds(1), before.UntilNextRest);
        Assert.Null(before.RestKind);
        Assert.Null(before.RestDuration);

        var offered = engine.Snapshot(At(10, 30));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(10), offered.RestDuration);
        Assert.Equal(TimeSpan.Zero, offered.UntilNextRest);
        Assert.Null(offered.NextRestAt);
        Assert.Equal(
            WorkDayEvent.RestOffered(
                At(10, 30),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10)),
            offered.Events[^1]);
    }

    [Fact]
    public void LongRest_LastsTenMinutesAndRotatesWholeRest()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));

        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(10, 30)));
        var started = engine.Snapshot(At(10, 30));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Long, started.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(10), started.RestDuration);
        Assert.Equal(TimeSpan.FromMinutes(10), started.RemainingRest);
        Assert.True(started.Exercises.Count > 2);
        ExpectRotationPlan(started.Exercises, TimeSpan.FromMinutes(10));
        Assert.Equal(started.Exercises[0], started.CurrentExercise);
        Assert.Equal(started.Exercises[1], started.NextExercise);
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(10, 30),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10)),
            started.Events[^1]);
    }

    [Fact]
    public void LongRest_EndsByItselfAndResetsItsCounter()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));
        engine.StartRest(At(10, 30));

        var afterRest = engine.Snapshot(At(10, 40));

        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Null(afterRest.RestKind);
        Assert.Equal(At(12, 10), afterRest.NextRestAt);
        Assert.Equal(
            WorkDayEvent.RestFinished(
                At(10, 40),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10),
                actualDuration: TimeSpan.FromMinutes(10)),
            afterRest.LastRestFinished);
    }

    [Fact]
    public void LongRest_AfterWindowEnd_NotOffered()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(16, 40));

        var before = engine.Snapshot(At(17, 30));

        Assert.Equal(WorkDayPhase.Running, before.Phase);
        Assert.Null(before.NextRestAt);
        Assert.Null(before.UntilNextRest);

        var atWindowEnd = engine.Snapshot(At(18));

        Assert.Equal(WorkDayPhase.Finished, atWindowEnd.Phase);
        Assert.DoesNotContain(atWindowEnd.Events, message => message.Type == WorkDayEventType.RestOffered);
    }

    [Fact]
    public void Priority_EqualMoments_OnlyLongRestOffered()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromMinutes(50)));
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        Assert.IsType<WorkDayCommandAccepted>(engine.SkipRest(At(9, 25)));

        var offered = engine.Snapshot(At(9, 50));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.RestOffered(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestOffered(
                    At(9, 50),
                    RestKind.Long,
                    plannedDuration: TimeSpan.FromMinutes(10)),
            },
            offered.Events.Where(message => message.Type == WorkDayEventType.RestOffered).ToArray());
    }

    [Fact]
    public void Priority_LongBeforeShort_InterruptsWaitingShort()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromMinutes(20)));
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.RestOffered(
                    At(9, 20),
                    RestKind.Long,
                    plannedDuration: TimeSpan.FromMinutes(10)),
            },
            offered.Events.Where(message => message.Type == WorkDayEventType.RestOffered).ToArray());
    }

    [Fact]
    public void ShortRest_DoesNotResetLongCounter()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));

        engine.Snapshot(At(9, 25));
        engine.SkipRest(At(9, 25));
        engine.Snapshot(At(9, 50));
        engine.SkipRest(At(9, 50));
        engine.Snapshot(At(10, 15));
        engine.SkipRest(At(10, 15));

        var offered = engine.Snapshot(At(10, 30));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
        Assert.Equal(
            WorkDayEvent.RestOffered(
                At(10, 30),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10)),
            offered.Events[^1]);
    }

    [Fact]
    public void EarlyFinishedShortRest_AlsoDoesNotResetLong()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.StartRest(At(9, 25));
        engine.FinishRest(At(9, 26));

        engine.Snapshot(At(9, 51));
        engine.SkipRest(At(9, 51));
        engine.Snapshot(At(10, 16));
        engine.SkipRest(At(10, 16));

        // Короткий отдых внёс в счёт длинного только свою минуту: 9:00 + 90 мин
        // + 1 мин отдыха.
        var offered = engine.Snapshot(At(10, 31));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
        Assert.Equal(
            WorkDayEvent.RestOffered(
                At(10, 31),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10)),
            offered.Events[^1]);
    }

    [Fact]
    public void PostponedLongRest_RemainsLong()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));

        Assert.IsType<WorkDayCommandAccepted>(engine.PostponeRest(At(10, 30)));
        var postponed = engine.Snapshot(At(10, 30));
        Assert.Equal(WorkDayPhase.Running, postponed.Phase);
        Assert.Equal(At(10, 35), postponed.NextRestAt);
        Assert.Equal(1, postponed.RemainingPostponements);
        Assert.Equal(
            WorkDayEvent.RestPostponed(
                At(10, 30),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10)),
            postponed.Events[^1]);

        var offeredAgain = engine.Snapshot(At(10, 35));
        Assert.Equal(RestKind.Long, offeredAgain.RestKind);
        Assert.IsType<WorkDayCommandAccepted>(engine.PostponeRest(At(10, 35)));

        var afterLimit = engine.Snapshot(At(10, 40));
        Assert.Equal(RestKind.Long, afterLimit.RestKind);
        Assert.Equal(0, afterLimit.RemainingPostponements);

        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(10, 40)));
        Assert.True(
            CoveredDuration(engine.Snapshot(At(10, 40)).Exercises) >= TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void SkipLongRest_NoDebtAndNoImmediateRepeat()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));

        Assert.IsType<WorkDayCommandAccepted>(engine.SkipRest(At(10, 35)));
        var skipped = engine.Snapshot(At(10, 35));

        Assert.Equal(WorkDayPhase.Running, skipped.Phase);
        Assert.Null(skipped.RestKind);
        Assert.Equal(
            WorkDayEvent.RestSkipped(
                At(10, 35),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10)),
            skipped.Events[^1]);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(10, 36)).Phase);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(11, 59)).Phase);
    }

    [Fact]
    public void SkipLongRest_LongCounterDoesNotRestart()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));
        engine.SkipRest(At(10, 35));

        // Отсчёт идёт от плановой точки 10:30, а не от момента пропуска: иначе
        // следующий длинный отдых был бы в 12:05.
        var skipped = engine.Snapshot(At(10, 35));

        Assert.Equal(At(12), skipped.NextRestAt);
        Assert.Equal(TimeSpan.FromMinutes(85), skipped.UntilNextRest);

        var offered = engine.Snapshot(At(12));

        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
    }

    [Fact]
    public void Pause_ShiftsLongRestByItsDuration()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));

        engine.Pause(At(9, 30));
        Assert.IsType<WorkDayCommandAccepted>(engine.Resume(At(10)));

        var resumed = engine.Snapshot(At(10));

        Assert.Equal(WorkDayPhase.Running, resumed.Phase);
        Assert.Equal(At(11), resumed.NextRestAt);
        Assert.Equal(TimeSpan.FromHours(1), resumed.UntilNextRest);
    }

    [Fact]
    public void EarlyFinishLongRest_ResetsLongCounter()
    {
        var engine = LongOnlyEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(10, 30));
        engine.StartRest(At(10, 30));

        Assert.IsType<WorkDayCommandAccepted>(engine.FinishRest(At(10, 35)));
        var early = engine.Snapshot(At(10, 35));

        Assert.Equal(WorkDayPhase.Running, early.Phase);
        Assert.Equal(At(12, 5), early.NextRestAt);
        Assert.Equal(
            WorkDayEvent.RestFinished(
                At(10, 35),
                RestKind.Long,
                restFinishReason: RestFinishReason.Early,
                plannedDuration: TimeSpan.FromMinutes(10),
                actualDuration: TimeSpan.FromMinutes(5)),
            early.LastRestFinished);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(11)).Phase);
    }

    [Fact]
    public void LongRestExercises_PlanCoversRest_AlternatesCategories_DoesNotRepeatPreviousRest()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.StartRest(At(9, 25));
        var shortExercise = engine.Snapshot(At(9, 25)).CurrentExercise!;
        engine.FinishRest(At(9, 28));

        engine.Snapshot(At(9, 53));
        engine.SkipRest(At(9, 53));
        engine.Snapshot(At(10, 18));
        engine.SkipRest(At(10, 18));
        engine.Snapshot(At(10, 33));
        engine.StartRest(At(10, 33));

        var exercises = engine.Snapshot(At(10, 33)).Exercises;

        Assert.True(exercises.Count > 2);
        ExpectRotationPlan(exercises, TimeSpan.FromMinutes(10));
        Assert.NotEqual(shortExercise, exercises[0]);
        Assert.All(exercises, exercise => Assert.Contains(exercise, ExerciseCatalog.All));
    }

    [Fact]
    public void LongRestExercises_PlanFollowsCatalogAndIsDeterministic()
    {
        var catalog = new[]
        {
            MakeExercise("eyes-one", ExerciseCategory.Eyes),
            MakeExercise("eyes-two", ExerciseCategory.Eyes),
            MakeExercise("hands-one", ExerciseCategory.Hands),
        };
        string[] LongRestPlan()
        {
            var engine = new WorkDayEngine(
                settings: new RhythmSettings(
                    shortRestInterval: TimeSpan.FromHours(12),
                    longRestDuration: TimeSpan.FromSeconds(90)),
                catalog: catalog);
            engine.StartWorkDay(At(9));
            engine.Snapshot(At(10, 30));
            engine.StartRest(At(10, 30));
            return engine.Snapshot(At(10, 30)).Exercises
                .Select(exercise => exercise.Id)
                .ToArray();
        }

        // Каталог идёт подряд, даже если соседние упражнения одной категории:
        // чередование категорий обеспечивает производственный набор, а не выбор.
        Assert.Equal(new[] { "eyes-one", "eyes-two", "hands-one" }, LongRestPlan());
        Assert.Equal(LongRestPlan(), LongRestPlan());
    }
}
