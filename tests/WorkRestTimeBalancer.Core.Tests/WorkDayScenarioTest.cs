using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class WorkDayScenarioTest
{
    private static DateTime Day(TimeSpan offset) =>
        new DateTime(2026, 3, 4, 9, 0, 0, DateTimeKind.Unspecified).Add(offset);

    private sealed record Step(
        TimeSpan At,
        WorkDayCommand? Command,
        WorkDayPhase Phase,
        RejectionReason? Rejection);

    private sealed record PostponeStep(
        TimeSpan At,
        WorkDayCommand? Command,
        WorkDayPhase Phase,
        RejectionReason? Rejection,
        int RemainingPostponements,
        DateTime? NextRestAt);

    private sealed record RestKindStep(
        TimeSpan At,
        WorkDayCommand? Command,
        WorkDayPhase Phase,
        RestKind? RestKind);

    private sealed record SettingsStep(
        TimeSpan At,
        RhythmSettings? Settings,
        WorkDayCommand? Command,
        WorkDayPhase Phase,
        RestKind? RestKind,
        TimeSpan? RestDuration,
        TimeSpan? RemainingRest,
        DateTime? NextRestAt);

    private static WorkDayCommandResult? Dispatch(
        WorkDayEngine day,
        WorkDayCommand? command,
        DateTime now) => command switch
    {
        WorkDayCommand.Start => day.StartWorkDay(now),
        WorkDayCommand.Pause => day.Pause(now),
        WorkDayCommand.Resume => day.Resume(now),
        WorkDayCommand.Finish => day.FinishWorkDay(now),
        WorkDayCommand.StartRest => day.StartRest(now),
        WorkDayCommand.FinishRest => day.FinishRest(now),
        WorkDayCommand.SkipRest => day.SkipRest(now),
        WorkDayCommand.PostponeRest => day.PostponeRest(now),
        WorkDayCommand.StartMeal => day.StartMeal(now),
        _ => null,
    };

    /// <summary>
    /// Проигрывает сценарий через публичный интерфейс ядра.
    /// </summary>
    private static void RunScenario(IReadOnlyList<Step> steps, WorkDayEngine? engine = null)
    {
        var day = engine ?? new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromHours(12),
                longRestInterval: TimeSpan.FromHours(12)));

        foreach (var step in steps)
        {
            var now = Day(step.At);
            var result = Dispatch(day, step.Command, now);

            if (step.Command is null)
            {
                Assert.Null(step.Rejection);
            }
            else if (step.Rejection is null)
            {
                Assert.IsType<WorkDayCommandAccepted>(result);
            }
            else
            {
                Assert.Equal(
                    step.Rejection.Value,
                    Assert.IsType<WorkDayCommandRejected>(result).Reason);
            }

            var snapshot = day.Snapshot(now);
            Assert.Equal(step.Phase, snapshot.Phase);
        }
    }

    /// <summary>
    /// Проигрывает сценарий отложений на движке с настройками ритма по умолчанию.
    /// </summary>
    private static void RunPostponeScenario(IReadOnlyList<PostponeStep> steps)
    {
        var day = new WorkDayEngine();

        foreach (var step in steps)
        {
            var now = Day(step.At);
            var result = Dispatch(day, step.Command, now);

            if (step.Command is null)
            {
                Assert.Null(step.Rejection);
            }
            else if (step.Rejection is null)
            {
                Assert.IsType<WorkDayCommandAccepted>(result);
            }
            else
            {
                Assert.Equal(
                    step.Rejection.Value,
                    Assert.IsType<WorkDayCommandRejected>(result).Reason);
            }

            var snapshot = day.Snapshot(now);
            Assert.Equal(step.Phase, snapshot.Phase);
            Assert.Equal(step.RemainingPostponements, snapshot.RemainingPostponements);
            Assert.Equal(step.NextRestAt, snapshot.NextRestAt);
        }
    }

    private static void RunRestKindScenario(WorkDayEngine day, IReadOnlyList<RestKindStep> steps)
    {
        foreach (var step in steps)
        {
            var now = Day(step.At);
            var result = Dispatch(day, step.Command, now);

            if (step.Command is not null)
            {
                Assert.IsType<WorkDayCommandAccepted>(result);
            }

            var snapshot = day.Snapshot(now);
            Assert.Equal(step.Phase, snapshot.Phase);
            Assert.Equal(step.RestKind, snapshot.RestKind);
        }
    }

    private static void RunSettingsScenario(IReadOnlyList<SettingsStep> steps)
    {
        var day = new WorkDayEngine();

        foreach (var step in steps)
        {
            var now = Day(step.At);
            var settings = step.Settings;
            if (settings is not null)
            {
                Assert.IsType<WorkDayCommandAccepted>(day.UpdateSettings(now, settings));
            }

            if (step.Command is not null)
            {
                Assert.IsType<WorkDayCommandAccepted>(Dispatch(day, step.Command, now));
            }

            var snapshot = day.Snapshot(now);
            Assert.Equal(step.Phase, snapshot.Phase);
            Assert.Equal(step.RestKind, snapshot.RestKind);
            Assert.Equal(step.RestDuration, snapshot.RestDuration);
            Assert.Equal(step.RemainingRest, snapshot.RemainingRest);
            Assert.Equal(step.NextRestAt, snapshot.NextRestAt);
        }
    }

    [Fact]
    public void Scenario_DayWithPauseForLunchAndWorkUntilWindowEnd()
    {
        RunScenario(
        [
            new Step(TimeSpan.Zero, WorkDayCommand.Start, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromHours(1), WorkDayCommand.Pause, WorkDayPhase.Paused, null),
            new Step(TimeSpan.FromHours(2), WorkDayCommand.Resume, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromHours(4), WorkDayCommand.Finish, WorkDayPhase.Finished, null),
            new Step(
                TimeSpan.FromHours(5),
                WorkDayCommand.Pause,
                WorkDayPhase.Finished,
                RejectionReason.WorkDayAlreadyFinished),
        ]);
    }

    [Fact]
    public void Scenario_ForgotToFinish_DayClosedByWindowEnd()
    {
        RunScenario(
        [
            new Step(TimeSpan.Zero, WorkDayCommand.Start, WorkDayPhase.Running, null),
            new Step(new TimeSpan(3, 30, 0), null, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromHours(9), null, WorkDayPhase.Finished, null),
        ]);
    }

    [Fact]
    public void Scenario_DayInShortRestRhythm()
    {
        RunScenario(
        [
            new Step(TimeSpan.Zero, WorkDayCommand.Start, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromMinutes(25), null, WorkDayPhase.RestOffered, null),
            new Step(TimeSpan.FromMinutes(25), WorkDayCommand.StartRest, WorkDayPhase.Resting, null),
            new Step(TimeSpan.FromMinutes(28), null, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromMinutes(53), null, WorkDayPhase.RestOffered, null),
            new Step(TimeSpan.FromMinutes(54), WorkDayCommand.SkipRest, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromHours(1), WorkDayCommand.Pause, WorkDayPhase.Paused, null),
            new Step(new TimeSpan(1, 20, 0), WorkDayCommand.Resume, WorkDayPhase.Running, null),
            new Step(new TimeSpan(1, 39, 0), null, WorkDayPhase.RestOffered, null),
            new Step(new TimeSpan(1, 39, 0), WorkDayCommand.StartRest, WorkDayPhase.Resting, null),
            new Step(new TimeSpan(1, 42, 0), null, WorkDayPhase.Running, null),
            new Step(new TimeSpan(2, 7, 0), null, WorkDayPhase.RestOffered, null),
            new Step(new TimeSpan(2, 8, 0), WorkDayCommand.SkipRest, WorkDayPhase.Running, null),
            new Step(new TimeSpan(2, 33, 0), null, WorkDayPhase.RestOffered, null),
        ],
        engine: new WorkDayEngine());
    }

    [Fact]
    public void Scenario_LongRestDisplacesShort()
    {
        RunRestKindScenario(
            new WorkDayEngine(
                settings: new RhythmSettings(
                    shortRestInterval: TimeSpan.FromMinutes(25),
                    longRestInterval: TimeSpan.FromMinutes(50))),
            [
                new RestKindStep(TimeSpan.Zero, WorkDayCommand.Start, WorkDayPhase.Running, null),
                new RestKindStep(
                    TimeSpan.FromMinutes(25),
                    null,
                    WorkDayPhase.RestOffered,
                    RestKind.Short),
                new RestKindStep(
                    TimeSpan.FromMinutes(25),
                    WorkDayCommand.SkipRest,
                    WorkDayPhase.Running,
                    null),
                // Оба счётчика совпали на 50-й минуте: предлагается только длинный.
                new RestKindStep(
                    TimeSpan.FromMinutes(50),
                    null,
                    WorkDayPhase.RestOffered,
                    RestKind.Long),
                new RestKindStep(
                    TimeSpan.FromMinutes(50),
                    WorkDayCommand.SkipRest,
                    WorkDayPhase.Running,
                    null),
                new RestKindStep(
                    TimeSpan.FromMinutes(75),
                    null,
                    WorkDayPhase.RestOffered,
                    RestKind.Short),
                new RestKindStep(
                    TimeSpan.FromMinutes(75),
                    WorkDayCommand.StartRest,
                    WorkDayPhase.Resting,
                    RestKind.Short),
                new RestKindStep(
                    TimeSpan.FromMinutes(78),
                    null,
                    WorkDayPhase.Running,
                    null),
                // Короткий отдых не сбрасывает длинный счётчик: на 103-й минуте снова
                // совпадение, и длинный снова вытесняет короткий.
                new RestKindStep(
                    TimeSpan.FromMinutes(103),
                    null,
                    WorkDayPhase.RestOffered,
                    RestKind.Long),
                new RestKindStep(
                    TimeSpan.FromMinutes(103),
                    WorkDayCommand.StartRest,
                    WorkDayPhase.Resting,
                    RestKind.Long),
                new RestKindStep(
                    TimeSpan.FromMinutes(113),
                    null,
                    WorkDayPhase.Running,
                    null),
            ]);
    }

    [Fact]
    public void Scenario_DayWithLunchAtThirteenAndEarlyFinish()
    {
        RunRestKindScenario(
            new WorkDayEngine(
                settings: new RhythmSettings(
                    shortRestInterval: TimeSpan.FromHours(12),
                    longRestInterval: TimeSpan.FromHours(12))),
            [
                new RestKindStep(TimeSpan.Zero, WorkDayCommand.Start, WorkDayPhase.Running, null),
                // В 13:00 предлагается обед — отдельный вид отдыха.
                new RestKindStep(
                    TimeSpan.FromHours(4),
                    null,
                    WorkDayPhase.RestOffered,
                    RestKind.Meal),
                new RestKindStep(
                    TimeSpan.FromHours(4),
                    WorkDayCommand.StartRest,
                    WorkDayPhase.Resting,
                    RestKind.Meal),
                // Обед завершён досрочно: ритм начинается заново от его конца.
                new RestKindStep(
                    new TimeSpan(4, 30, 0),
                    WorkDayCommand.FinishRest,
                    WorkDayPhase.Running,
                    null),
                new RestKindStep(TimeSpan.FromHours(9), null, WorkDayPhase.Finished, null),
            ]);
    }

    [Fact]
    public void Scenario_TwoPostponements_ThirdRejected_CounterReset()
    {
        RunPostponeScenario(
        [
            new PostponeStep(
                TimeSpan.Zero,
                WorkDayCommand.Start,
                WorkDayPhase.Running,
                null,
                2,
                Day(TimeSpan.FromMinutes(25))),
            new PostponeStep(
                TimeSpan.FromMinutes(25),
                null,
                WorkDayPhase.RestOffered,
                null,
                2,
                null),
            new PostponeStep(
                TimeSpan.FromMinutes(25),
                WorkDayCommand.PostponeRest,
                WorkDayPhase.Running,
                null,
                1,
                Day(TimeSpan.FromMinutes(30))),
            new PostponeStep(
                TimeSpan.FromMinutes(30),
                null,
                WorkDayPhase.RestOffered,
                null,
                1,
                null),
            new PostponeStep(
                TimeSpan.FromMinutes(30),
                WorkDayCommand.PostponeRest,
                WorkDayPhase.Running,
                null,
                0,
                Day(TimeSpan.FromMinutes(35))),
            new PostponeStep(
                TimeSpan.FromMinutes(35),
                null,
                WorkDayPhase.RestOffered,
                null,
                0,
                null),
            new PostponeStep(
                TimeSpan.FromMinutes(36),
                WorkDayCommand.PostponeRest,
                WorkDayPhase.RestOffered,
                RejectionReason.PostponeLimitReached,
                0,
                null),
            new PostponeStep(
                TimeSpan.FromMinutes(36),
                WorkDayCommand.SkipRest,
                WorkDayPhase.Running,
                null,
                2,
                Day(TimeSpan.FromMinutes(61))),
            new PostponeStep(
                TimeSpan.FromMinutes(61),
                null,
                WorkDayPhase.RestOffered,
                null,
                2,
                null),
            new PostponeStep(
                TimeSpan.FromMinutes(61),
                WorkDayCommand.StartRest,
                WorkDayPhase.Resting,
                null,
                2,
                null),
            new PostponeStep(
                TimeSpan.FromMinutes(64),
                null,
                WorkDayPhase.Running,
                null,
                2,
                Day(TimeSpan.FromMinutes(89))),
            new PostponeStep(
                TimeSpan.FromMinutes(89),
                null,
                WorkDayPhase.RestOffered,
                null,
                2,
                null),
        ]);
    }

    [Fact]
    public void Scenario_EarlyRestFinishContinuesRhythm()
    {
        RunScenario(
        [
            new Step(TimeSpan.Zero, WorkDayCommand.Start, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromMinutes(25), null, WorkDayPhase.RestOffered, null),
            new Step(TimeSpan.FromMinutes(25), WorkDayCommand.StartRest, WorkDayPhase.Resting, null),
            new Step(TimeSpan.FromMinutes(27), WorkDayCommand.FinishRest, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromMinutes(52), null, WorkDayPhase.RestOffered, null),
            new Step(TimeSpan.FromMinutes(52), WorkDayCommand.StartRest, WorkDayPhase.Resting, null),
            new Step(TimeSpan.FromMinutes(53), WorkDayCommand.FinishRest, WorkDayPhase.Running, null),
            new Step(TimeSpan.FromMinutes(78), null, WorkDayPhase.RestOffered, null),
        ],
        engine: new WorkDayEngine());
    }

    [Fact]
    public void Scenario_NewSettingsApplyFromNextRest()
    {
        RunSettingsScenario(
        [
            new SettingsStep(
                TimeSpan.Zero,
                null,
                WorkDayCommand.Start,
                WorkDayPhase.Running,
                null,
                null,
                null,
                Day(TimeSpan.FromMinutes(25))),
            new SettingsStep(
                TimeSpan.FromMinutes(10),
                RhythmSettings.Defaults with { ShortRestInterval = TimeSpan.FromMinutes(20) },
                null,
                WorkDayPhase.Running,
                null,
                null,
                null,
                Day(TimeSpan.FromMinutes(20))),
            new SettingsStep(
                TimeSpan.FromMinutes(20),
                null,
                null,
                WorkDayPhase.RestOffered,
                RestKind.Short,
                TimeSpan.FromMinutes(3),
                null,
                null),
            new SettingsStep(
                TimeSpan.FromMinutes(20),
                null,
                WorkDayCommand.StartRest,
                WorkDayPhase.Resting,
                RestKind.Short,
                TimeSpan.FromMinutes(3),
                TimeSpan.FromMinutes(3),
                null),
            new SettingsStep(
                TimeSpan.FromMinutes(21),
                RhythmSettings.Defaults with
                {
                    ShortRestInterval = TimeSpan.FromMinutes(30),
                    ShortRestDuration = TimeSpan.FromMinutes(5),
                },
                null,
                WorkDayPhase.Resting,
                RestKind.Short,
                TimeSpan.FromMinutes(3),
                TimeSpan.FromMinutes(2),
                null),
            new SettingsStep(
                TimeSpan.FromMinutes(23),
                null,
                null,
                WorkDayPhase.Running,
                null,
                null,
                null,
                Day(TimeSpan.FromMinutes(53))),
            new SettingsStep(
                TimeSpan.FromMinutes(53),
                null,
                null,
                WorkDayPhase.RestOffered,
                RestKind.Short,
                TimeSpan.FromMinutes(5),
                null,
                null),
        ]);
    }
}
