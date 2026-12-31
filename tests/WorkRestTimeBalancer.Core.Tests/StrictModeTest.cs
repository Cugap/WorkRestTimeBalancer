using WorkRestTimeBalancer.Core;
using Xunit;
using static WorkRestTimeBalancer.Core.Tests.RotationPlanSupport;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class StrictModeTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    /// <summary>Настройки с включённым строгим режимом и ритмом по умолчанию.</summary>
    private static readonly RhythmSettings Strict = new(strictMode: true);

    private static WorkDayEngine StrictEngine() => new(settings: Strict);

    /// <summary>Движок, в котором короткие отдыхи не мешают проверять длинный.</summary>
    private static WorkDayEngine LongOnlyStrictEngine() =>
        new(settings: Strict with { ShortRestInterval = TimeSpan.FromHours(12) });

    /// <summary>Движок, в котором повторяющиеся отдыхи не мешают проверять обед.</summary>
    private static WorkDayEngine MealOnlyStrictEngine() =>
        new(settings: Strict with
        {
            ShortRestInterval = TimeSpan.FromHours(12),
            LongRestInterval = TimeSpan.FromHours(12),
        });

    /// <summary>День начат в 9:00, короткий отдых предложен в 9:25.</summary>
    private static WorkDayEngine OfferedShortRest()
    {
        var engine = StrictEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        return engine;
    }

    private static RestReminder Short(DateTime at) =>
        RestReminder.Planned(at, RestKind.Short, Strict);

    /// <summary>
    /// Дать движку передать раскладку и снятие в порт: ждать очередь записи
    /// на шве.
    /// </summary>
    private static Task PlanApplied(WorkDayEngine engine) => engine.RemindersFlushed();

    private static RejectionReason Rejection(WorkDayCommandResult result) =>
        Assert.IsType<WorkDayCommandRejected>(result).Reason;

    [Fact]
    public void StrictGrace_IsFifteenSecondsAndNotConfigurable()
    {
        Assert.Equal(TimeSpan.FromSeconds(15), WorkDayEngine.StrictGrace);
    }

    [Fact]
    public void AutoStart_ShortRestStartsItselfAfterFifteenSeconds()
    {
        var engine = StrictEngine();
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, offered.UntilAutoStart);
        Assert.Equal(TimeSpan.FromSeconds(15), offered.UntilAutoStart);

        var beforeDeadline = engine.Snapshot(At(9, 25, 14));
        Assert.Equal(WorkDayPhase.RestOffered, beforeDeadline.Phase);
        Assert.Equal(TimeSpan.FromSeconds(1), beforeDeadline.UntilAutoStart);

        var started = engine.Snapshot(At(9, 25, 15));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Short, started.RestKind);
        Assert.Null(started.UntilAutoStart);
        Assert.Equal(TimeSpan.FromMinutes(3), started.RemainingRest);
        Assert.Equal(started.Exercises[0], started.CurrentExercise);
        Assert.True(CoveredDuration(started.Exercises) >= TimeSpan.FromMinutes(3));
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(9, 25, 15),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3),
                restStartCause: RestStartCause.Strict),
            started.Events[^1]);
    }

    [Fact]
    public void AutoStart_LongRestStartsItselfAfterFifteenSeconds()
    {
        var engine = LongOnlyStrictEngine();
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(10, 30));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
        Assert.Equal(WorkDayEngine.StrictGrace, offered.UntilAutoStart);

        var started = engine.Snapshot(At(10, 30, 15));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Long, started.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(10), started.RestDuration);
        Assert.Equal(TimeSpan.FromMinutes(10), started.RemainingRest);
        Assert.True(started.Exercises.Count > 2);
        Assert.True(CoveredDuration(started.Exercises) >= TimeSpan.FromMinutes(10));
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(10, 30, 15),
                RestKind.Long,
                plannedDuration: TimeSpan.FromMinutes(10),
                restStartCause: RestStartCause.Strict),
            started.Events[^1]);
    }

    [Fact]
    public void AutoStart_MealStartsItselfAfterFifteenSecondsAndCountsAsTaken()
    {
        var engine = MealOnlyStrictEngine();
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(13));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);
        Assert.Equal(WorkDayEngine.StrictGrace, offered.UntilAutoStart);

        var started = engine.Snapshot(At(13, 0, 15));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestKind.Meal, started.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(60), started.RestDuration);
        Assert.Equal(TimeSpan.FromMinutes(60), started.RemainingRest);
        Assert.True(started.Exercises.Count > 3);
        Assert.True(CoveredDuration(started.Exercises) >= TimeSpan.FromMinutes(5));
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(13, 0, 15),
                RestKind.Meal,
                plannedDuration: TimeSpan.FromMinutes(60),
                restStartCause: RestStartCause.Strict),
            started.Events[^1]);

        // Обед состоялся по обычным правилам: повторно он не предлагается и не
        // начинается вручную.
        engine.FinishRest(At(13, 0, 15));
        var afterMeal = engine.Snapshot(At(13, 0, 20));
        Assert.Equal(WorkDayPhase.Running, afterMeal.Phase);
        Assert.Equal(
            RejectionReason.MealAlreadyTaken,
            Rejection(engine.StartMeal(At(13, 0, 20))));
    }

    [Fact]
    public void CancelAutoStart_ManualStartBeforeDeadlineCancelsAutoStart()
    {
        var engine = OfferedShortRest();

        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(9, 25, 10)));
        var started = engine.Snapshot(At(9, 25, 10));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Null(started.UntilAutoStart);
        Assert.Equal(RestStartCause.Manual, started.Events[^1].RestStartCause);

        // Старый дедлайн прошёл, но отдых уже идёт вручную.
        var afterDeadline = engine.Snapshot(At(9, 25, 20));
        Assert.Equal(WorkDayPhase.Resting, afterDeadline.Phase);
        Assert.DoesNotContain(
            afterDeadline.Events,
            message => message.RestStartCause == RestStartCause.Strict);
    }

    [Fact]
    public void CancelAutoStart_PostponeCancelsAutoStart_NextOfferWaitsFifteenSecondsAgain()
    {
        var engine = OfferedShortRest();

        Assert.IsType<WorkDayCommandAccepted>(engine.PostponeRest(At(9, 25, 10)));
        var postponed = engine.Snapshot(At(9, 25, 10));

        Assert.Equal(WorkDayPhase.Running, postponed.Phase);
        Assert.Null(postponed.UntilAutoStart);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(9, 25, 20)).Phase);

        var offeredAgain = engine.Snapshot(At(9, 30, 10));
        Assert.Equal(WorkDayPhase.RestOffered, offeredAgain.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, offeredAgain.UntilAutoStart);

        var started = engine.Snapshot(At(9, 30, 25));
        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestStartCause.Strict, started.Events[^1].RestStartCause);
    }

    [Fact]
    public void CancelAutoStart_SkipCancelsAutoStart()
    {
        var engine = OfferedShortRest();

        Assert.IsType<WorkDayCommandAccepted>(engine.SkipRest(At(9, 25, 10)));
        var skipped = engine.Snapshot(At(9, 25, 10));

        Assert.Equal(WorkDayPhase.Running, skipped.Phase);
        Assert.Null(skipped.UntilAutoStart);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(9, 25, 20)).Phase);
        Assert.DoesNotContain(
            skipped.Events,
            message => message.RestStartCause == RestStartCause.Strict);
    }

    [Fact]
    public void CancelAutoStart_AfterTwoPostponements_ThirdOfferStillStartsItself()
    {
        var engine = OfferedShortRest();

        Assert.IsType<WorkDayCommandAccepted>(engine.PostponeRest(At(9, 25, 10)));
        var secondOffer = engine.Snapshot(At(9, 30, 10));
        Assert.Equal(WorkDayPhase.RestOffered, secondOffer.Phase);
        Assert.IsType<WorkDayCommandAccepted>(engine.PostponeRest(At(9, 30, 10)));

        var thirdOffer = engine.Snapshot(At(9, 35, 10));
        Assert.Equal(WorkDayPhase.RestOffered, thirdOffer.Phase);
        Assert.Equal(0, thirdOffer.RemainingPostponements);
        Assert.Equal(WorkDayEngine.StrictGrace, thirdOffer.UntilAutoStart);

        var started = engine.Snapshot(At(9, 35, 25));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(2, started.RemainingPostponements);
        Assert.Equal(
            2,
            started.Events.Count(message => message.Type == WorkDayEventType.RestPostponed));
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(9, 35, 25),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3),
                restStartCause: RestStartCause.Strict),
            started.Events[^1]);
    }

    [Fact]
    public void CancelAutoStart_PauseSuspendsCountdown_ResumeGivesNewFifteenSeconds()
    {
        var engine = OfferedShortRest();

        var beforePause = engine.Snapshot(At(9, 25, 5));
        Assert.Equal(TimeSpan.FromSeconds(10), beforePause.UntilAutoStart);

        Assert.IsType<WorkDayCommandAccepted>(engine.Pause(At(9, 25, 10)));
        var paused = engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.Paused, paused.Phase);
        Assert.Null(paused.UntilAutoStart);
        Assert.Equal(RestKind.Short, paused.RestKind);
        Assert.DoesNotContain(
            paused.Events,
            message => message.RestStartCause == RestStartCause.Strict);

        Assert.IsType<WorkDayCommandAccepted>(engine.Resume(At(9, 26)));
        var resumed = engine.Snapshot(At(9, 26));

        Assert.Equal(WorkDayPhase.RestOffered, resumed.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, resumed.UntilAutoStart);

        Assert.Equal(TimeSpan.FromSeconds(1), engine.Snapshot(At(9, 26, 14)).UntilAutoStart);
        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(At(9, 26, 15)).Phase);
    }

    [Fact]
    public void CancelAutoStart_FinishWorkDayCancelsAutoStart()
    {
        var engine = OfferedShortRest();

        Assert.IsType<WorkDayCommandAccepted>(engine.FinishWorkDay(At(9, 25, 10)));
        var finished = engine.Snapshot(At(9, 25, 30));

        Assert.Equal(WorkDayPhase.Finished, finished.Phase);
        Assert.Null(finished.UntilAutoStart);
        Assert.DoesNotContain(
            finished.Events,
            message => message.RestStartCause == RestStartCause.Strict);
    }

    [Fact]
    public void CancelAutoStart_WindowEndCancelsAutoStartAndClosesDay()
    {
        // Отдых предложен в 9:29:50, а окно кончается в 9:30: дедлайн автостарта
        // ещё не наступил, и конец окна должен победить.
        var engine = new WorkDayEngine(
            settings: Strict with
            {
                WorkEnd = new ClockTime(9, 30),
                ShortRestInterval = new TimeSpan(0, 29, 50),
                LongRestInterval = TimeSpan.FromHours(12),
            });
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(9, 29, 50));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, offered.UntilAutoStart);

        var closed = engine.Snapshot(At(9, 30));

        Assert.Equal(WorkDayPhase.Finished, closed.Phase);
        Assert.Equal(At(9, 30), closed.FinishedAt);
        Assert.Null(closed.UntilAutoStart);
        Assert.DoesNotContain(
            closed.Events,
            message => message.RestStartCause == RestStartCause.Strict);
        Assert.Equal(
            new[]
            {
                WorkDayEvent.Finished(
                    At(9, 30),
                    WorkDayFinishReason.WorkWindowEnded),
            },
            closed.Events.Where(message => message.Type == WorkDayEventType.WorkDayFinished).ToArray());
    }

    [Fact]
    public void CancelAutoStart_CommandAfterDeadlineFindsRestAlreadyStarted()
    {
        var engine = OfferedShortRest();

        // Синхронизация перед командой сама начинает отдых; отложить идущий
        // отдых уже нельзя.
        var result = engine.PostponeRest(At(9, 25, 15));

        Assert.Equal(RejectionReason.RestInProgress, Rejection(result));
        var snapshot = engine.Snapshot(At(9, 25, 15));
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(RestStartCause.Strict, snapshot.Events[^1].RestStartCause);
    }

    [Fact]
    public void Toggle_DisabledStrictModeDoesNotStartRest()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(At(9, 25)).Phase);

        var later = engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.RestOffered, later.Phase);
        Assert.Null(later.UntilAutoStart);
        Assert.DoesNotContain(
            later.Events,
            message => message.RestStartCause == RestStartCause.Strict);
    }

    [Fact]
    public void Toggle_StrictModeWithoutNotificationsDoesNotAct()
    {
        var engine = new WorkDayEngine(
            settings: Strict with { NotificationsEnabled = false });
        engine.StartWorkDay(At(9));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(At(9, 25)).Phase);

        var later = engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.RestOffered, later.Phase);
        Assert.Null(later.UntilAutoStart);
        Assert.DoesNotContain(
            later.Events,
            message => message.RestStartCause == RestStartCause.Strict);
    }

    [Fact]
    public void Toggle_EnablingModeWithPendingOffer_GivesFullFifteenSeconds()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(At(9, 25, 30)).Phase);

        Assert.IsType<WorkDayCommandAccepted>(engine.UpdateSettings(At(9, 25, 30), Strict));
        var enabled = engine.Snapshot(At(9, 25, 30));

        Assert.True(enabled.Settings.StrictModeActive);
        Assert.Equal(WorkDayPhase.RestOffered, enabled.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, enabled.UntilAutoStart);

        Assert.Equal(TimeSpan.FromSeconds(1), engine.Snapshot(At(9, 25, 44)).UntilAutoStart);
        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(At(9, 25, 45)).Phase);
    }

    [Fact]
    public void Toggle_ImportEnablingModeAlsoGivesFullFifteenSeconds()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));

        var current = engine.Document();
        var imported = current.WithSettingsAndJournal(Strict, current.Journal);
        Assert.IsType<WorkDayCommandAccepted>(
            engine.ApplyImportedDocument(At(9, 25, 30), imported));

        var enabled = engine.Snapshot(At(9, 25, 30));
        Assert.Equal(WorkDayPhase.RestOffered, enabled.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, enabled.UntilAutoStart);

        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(At(9, 25, 45)).Phase);
        Assert.Equal(
            RestStartCause.Strict,
            engine.Snapshot(At(9, 25, 45)).Events[^1].RestStartCause);
    }

    [Fact]
    public void Toggle_DisablingModeCancelsAutoStartButKeepsOffer()
    {
        var engine = OfferedShortRest();
        Assert.Equal(TimeSpan.FromSeconds(5), engine.Snapshot(At(9, 25, 10)).UntilAutoStart);

        Assert.IsType<WorkDayCommandAccepted>(
            engine.UpdateSettings(At(9, 25, 10), RhythmSettings.Defaults));

        var disabled = engine.Snapshot(At(9, 25, 10));
        Assert.False(disabled.Settings.StrictModeActive);
        Assert.Equal(WorkDayPhase.RestOffered, disabled.Phase);
        Assert.Null(disabled.UntilAutoStart);

        var afterOldDeadline = engine.Snapshot(At(9, 25, 30));
        Assert.Equal(WorkDayPhase.RestOffered, afterOldDeadline.Phase);
        Assert.DoesNotContain(
            afterOldDeadline.Events,
            message => message.RestStartCause == RestStartCause.Strict);
    }

    [Fact]
    public void Toggle_DisablingModeDuringRestDoesNotInterruptRest()
    {
        var engine = OfferedShortRest();
        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(At(9, 25, 15)).Phase);

        Assert.IsType<WorkDayCommandAccepted>(
            engine.UpdateSettings(At(9, 25, 20), RhythmSettings.Defaults));
        var duringRest = engine.Snapshot(At(9, 25, 20));

        Assert.Equal(WorkDayPhase.Resting, duringRest.Phase);
        Assert.Equal(RestKind.Short, duringRest.RestKind);
        Assert.Equal(new TimeSpan(0, 2, 55), duringRest.RemainingRest);
        Assert.Null(duringRest.UntilAutoStart);
        Assert.Equal(WorkDayEventType.SettingsChanged, duringRest.Events[^1].Type);

        var afterRest = engine.Snapshot(At(9, 28, 15));
        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Equal(RestFinishReason.Natural, afterRest.LastRestFinished?.RestFinishReason);
    }

    [Fact]
    public void Toggle_OtherSettingsChangesDoNotResetAutoStartCountdown()
    {
        var engine = OfferedShortRest();
        Assert.Equal(TimeSpan.FromSeconds(10), engine.Snapshot(At(9, 25, 5)).UntilAutoStart);

        Assert.IsType<WorkDayCommandAccepted>(engine.UpdateSettings(
            At(9, 25, 5),
            Strict with { ShortRestDuration = TimeSpan.FromMinutes(5) }));
        var updated = engine.Snapshot(At(9, 25, 5));

        Assert.Equal(TimeSpan.FromSeconds(10), updated.UntilAutoStart);
        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(At(9, 25, 15)).Phase);
    }

    private static PersistedDocument RoundTrip(PersistedDocument document) =>
        PersistedDocument.FromJsonString(document.ToJsonString());

    [Fact]
    public void Restore_PendingOfferAfterRestoreGetsFreshFifteenSeconds()
    {
        var engine = OfferedShortRest();
        engine.Snapshot(At(9, 25, 5));
        var restored = WorkDayEngine.Restore(RoundTrip(engine.Document()));

        var snapshot = restored.Snapshot(At(9, 27));

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(RestKind.Short, snapshot.RestKind);
        Assert.Equal(WorkDayEngine.StrictGrace, snapshot.UntilAutoStart);
        Assert.DoesNotContain(
            snapshot.Events,
            message => message.RestStartCause == RestStartCause.Strict);

        var started = restored.Snapshot(At(9, 27, 15));
        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestStartCause.Strict, started.Events[^1].RestStartCause);
    }

    [Fact]
    public async Task Restore_AutoStartAfterRestoreDismissesShownReminder()
    {
        var first = OfferedShortRest();
        first.Snapshot(At(9, 25, 5));

        var port = new RecordingReminderPort();
        var restored = WorkDayEngine.Restore(
            RoundTrip(first.Document()),
            reminders: port);

        // Первый снимок восстанавливает объект показанного напоминания.
        Assert.Equal(WorkDayEngine.StrictGrace, restored.Snapshot(At(9, 27)).UntilAutoStart);
        Assert.Empty(port.Dismissed);

        Assert.Equal(WorkDayPhase.Resting, restored.Snapshot(At(9, 27, 15)).Phase);
        await PlanApplied(restored);

        Assert.Equal(new[] { Short(At(9, 25)) }, port.Dismissed);
    }

    [Fact]
    public void ObservationGap_MoreThanFifteenSecondsRestartsCountdown()
    {
        var engine = OfferedShortRest();

        // Между наблюдениями прошло 15 минут: приложение было заморожено, и
        // отсчёт не шёл. Отдых не стартует мгновенно.
        var afterGap = engine.Snapshot(At(9, 40));

        Assert.Equal(WorkDayPhase.RestOffered, afterGap.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, afterGap.UntilAutoStart);

        var started = engine.Snapshot(At(9, 40, 15));
        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestStartCause.Strict, started.Events[^1].RestStartCause);
    }

    [Fact]
    public void ObservationGap_ExactlyFifteenSecondsDoesNotRestartCountdown()
    {
        var engine = OfferedShortRest();

        var started = engine.Snapshot(At(9, 25, 15));

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(9, 25, 15),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3),
                restStartCause: RestStartCause.Strict),
            started.Events[^1]);
    }

    [Fact]
    public void ObservationGap_LessThanFifteenSecondsContinuesCountdown()
    {
        var engine = OfferedShortRest();

        Assert.Equal(TimeSpan.FromSeconds(1), engine.Snapshot(At(9, 25, 14)).UntilAutoStart);
        Assert.Equal(WorkDayPhase.Resting, engine.Snapshot(At(9, 25, 15)).Phase);
    }

    [Fact]
    public void ObservationGap_OfferCreatedByCatchUpAlsoGetsFifteenSeconds()
    {
        var first = StrictEngine();
        first.StartWorkDay(At(9));
        var restored = WorkDayEngine.Restore(RoundTrip(first.Document()));

        // За закрытие пропущены точки 9:25, 9:50 и 10:15. Догон показывает
        // ровно один текущий отдых, и его отсчёт начинается с появления.
        var caughtUp = restored.Snapshot(At(10, 20));

        Assert.Equal(WorkDayPhase.RestOffered, caughtUp.Phase);
        Assert.Equal(WorkDayEngine.StrictGrace, caughtUp.UntilAutoStart);
        Assert.Single(caughtUp.Events, message => message.Type == WorkDayEventType.RestOffered);
        Assert.Equal(
            3,
            caughtUp.Events.Count(message => message.Type == WorkDayEventType.RestSkipped));

        Assert.Equal(WorkDayPhase.Resting, restored.Snapshot(At(10, 20, 15)).Phase);
    }

    [Fact]
    public void UntilAutoStart_DecreasesFromFifteenSecondsAndDisappearsOutsideOffer()
    {
        var engine = StrictEngine();
        engine.StartWorkDay(At(9));

        Assert.Null(engine.Snapshot(At(9, 20)).UntilAutoStart);
        Assert.Equal(WorkDayEngine.StrictGrace, engine.Snapshot(At(9, 25)).UntilAutoStart);
        Assert.Equal(TimeSpan.FromSeconds(10), engine.Snapshot(At(9, 25, 5)).UntilAutoStart);
        Assert.Equal(TimeSpan.FromSeconds(5), engine.Snapshot(At(9, 25, 10)).UntilAutoStart);

        var started = engine.Snapshot(At(9, 25, 15));
        Assert.Null(started.UntilAutoStart);

        var finished = engine.Snapshot(At(9, 28, 15));
        Assert.Equal(WorkDayPhase.Running, finished.Phase);
        Assert.Null(finished.UntilAutoStart);
    }

    [Fact]
    public void UntilAutoStart_AbsentWhilePausedAndWhenModeDisabled()
    {
        var strictEngine = OfferedShortRest();
        strictEngine.Pause(At(9, 25, 10));
        Assert.Null(strictEngine.Snapshot(At(9, 25, 10)).UntilAutoStart);

        var normalEngine = new WorkDayEngine();
        normalEngine.StartWorkDay(At(9));
        Assert.Null(normalEngine.Snapshot(At(9, 25)).UntilAutoStart);
    }

    [Fact]
    public async Task AutoStartJournal_WritesStrictCauseAndUpdatesPortPlan()
    {
        var port = new RecordingReminderPort();
        var engine = new WorkDayEngine(settings: Strict, reminders: port);
        engine.StartWorkDay(At(9));
        await PlanApplied(engine);
        engine.Snapshot(At(9, 25));
        await PlanApplied(engine);

        Assert.Empty(port.Dismissed);
        // Действующий строгий режим не отменяет будильник предложения: тик
        // мог заметить его, когда приложение не показывает экран.
        Assert.Equal(Short(At(9, 25)), port.LastKept);

        var started = engine.Snapshot(At(9, 25, 15));
        await PlanApplied(engine);

        Assert.Equal(WorkDayPhase.Resting, started.Phase);
        Assert.Equal(RestStartCause.Strict, started.Events[^1].RestStartCause);
        Assert.Equal(new[] { Short(At(9, 25)) }, port.Dismissed);
        // Автостарт снимает напоминание, как ручной ответ: после него
        // сохранять в раскладке больше нечего.
        Assert.Null(port.LastKept);
        // Раскладка идущего отдыха начинается от его конца, а не от старой
        // точки предложения.
        Assert.Equal(Short(At(9, 53, 15)), port.Planned[0]);
        Assert.DoesNotContain(Short(At(9, 25)), port.Planned);
    }

    [Fact]
    public async Task AutoStartJournal_AfterRestoreDismissesSameReminderThatWasOffered()
    {
        var first = OfferedShortRest();
        first.Snapshot(At(9, 25, 5));

        var port = new RecordingReminderPort();
        var restored = WorkDayEngine.Restore(
            first.Document(),
            reminders: port);
        restored.Snapshot(At(9, 27));
        restored.Snapshot(At(9, 27, 15));
        await PlanApplied(restored);

        Assert.Equal(
            new[]
            {
                new RestReminder(
                    at: At(9, 25),
                    kind: RestKind.Short,
                    duration: TimeSpan.FromMinutes(3),
                    playSound: true),
            },
            port.Dismissed);
    }
}
