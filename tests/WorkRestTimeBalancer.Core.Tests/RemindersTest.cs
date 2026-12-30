using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class RemindersTest
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Дать движку передать раскладку в порт: ждать очередь записи на шве.
    /// </summary>
    private static Task PlanApplied(WorkDayEngine engine) => engine.RemindersFlushed();

    /// <summary>
    /// Порт, который сначала падает: проверяет, что ядро не считает раскладку
    /// переданной и повторит её при следующей смене состояния.
    /// </summary>
    private sealed class FlakyReminderPort : RestReminderPort
    {
        public List<RestReminder> Planned { get; } = new();

        public bool Failing { get; set; } = true;

        public Task CancelAllAsync(RestReminder? keep = null)
        {
            if (Failing)
            {
                throw new InvalidOperationException("platform is unavailable");
            }

            Planned.Clear();
            return Task.CompletedTask;
        }

        public Task DismissAsync(RestReminder reminder)
        {
            if (Failing)
            {
                throw new InvalidOperationException("platform is unavailable");
            }

            return Task.CompletedTask;
        }

        public Task ScheduleAsync(RestReminder reminder)
        {
            if (Failing)
            {
                throw new InvalidOperationException("platform is unavailable");
            }

            Planned.Add(reminder);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Движок с записывающим портом: шаг сценария — команда или просто ход
    /// времени, после шага — проверка раскладки напоминаний.
    /// </summary>
    private sealed class ReminderDesk
    {
        private ReminderDesk(RecordingReminderPort port, WorkDayEngine engine)
        {
            Port = port;
            Engine = engine;
        }

        public static ReminderDesk Create(
            int reminderLimit = 6,
            RhythmSettings? settings = null)
        {
            var port = new RecordingReminderPort();
            return new ReminderDesk(
                port,
                new WorkDayEngine(
                    settings: settings ?? RhythmSettings.Defaults,
                    reminderLimit: reminderLimit,
                    reminders: port));
        }

        public RecordingReminderPort Port { get; }

        public WorkDayEngine Engine { get; }

        /// <summary>
        /// Выполнить команду (null — только запрос снимка) и вернуть раскладку,
        /// которая оказалась в порте.
        /// </summary>
        public async Task<IReadOnlyList<RestReminder>> AtAsync(
            DateTime now,
            WorkDayCommand? command = null)
        {
            switch (command)
            {
                case WorkDayCommand.Start:
                    Engine.StartWorkDay(now);
                    break;
                case WorkDayCommand.Pause:
                    Engine.Pause(now);
                    break;
                case WorkDayCommand.Resume:
                    Engine.Resume(now);
                    break;
                case WorkDayCommand.Finish:
                    Engine.FinishWorkDay(now);
                    break;
                case WorkDayCommand.StartRest:
                    Engine.StartRest(now);
                    break;
                case WorkDayCommand.FinishRest:
                    Engine.FinishRest(now);
                    break;
                case WorkDayCommand.SkipRest:
                    Engine.SkipRest(now);
                    break;
                case WorkDayCommand.PostponeRest:
                    Engine.PostponeRest(now);
                    break;
                case WorkDayCommand.StartMeal:
                    Engine.StartMeal(now);
                    break;
                case null:
                    Engine.Snapshot(now);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(command), command, null);
            }

            await PlanApplied(Engine);
            return Port.Planned.ToArray();
        }

        /// <summary>Изменить настройки от текущих и вернуть новую раскладку.</summary>
        public async Task<IReadOnlyList<RestReminder>> UpdateAsync(
            DateTime now,
            Func<RhythmSettings, RhythmSettings> change)
        {
            var current = Engine.Snapshot(now).Settings;
            Engine.UpdateSettings(now, change(current));
            await PlanApplied(Engine);
            return Port.Planned.ToArray();
        }
    }

    private static RestReminder Reminder(
        DateTime at,
        RestKind kind,
        TimeSpan duration,
        bool playSound = true) =>
        new(at, kind, duration, playSound);

    private static RestReminder Short(DateTime at, bool playSound = true) =>
        Reminder(at, RestKind.Short, TimeSpan.FromMinutes(3), playSound);

    private static RestReminder Long(DateTime at, bool playSound = true) =>
        Reminder(at, RestKind.Long, TimeSpan.FromMinutes(10), playSound);

    private static RestReminder Meal(DateTime at, bool playSound = true) =>
        Reminder(at, RestKind.Meal, TimeSpan.FromMinutes(60), playSound);

    [Fact]
    public async Task Planning_WorkDayStartPlansNearestRestPoints()
    {
        var desk = ReminderDesk.Create();

        var planned = await desk.AtAsync(At(9), WorkDayCommand.Start);

        // Короткий отдых 25/3, длинный 90/10, обед в 13:00: каждая точка
        // сдвигается на длительность предыдущего отдыха, длинный — ещё и на
        // длительность коротких.
        Assert.Equal(
            new[]
            {
                Short(At(9, 25)),
                Short(At(9, 53)),
                Short(At(10, 21)),
                Long(At(10, 39)),
                Short(At(11, 14)),
                Short(At(11, 42)),
            },
            planned);
    }

    [Fact]
    public async Task Planning_PauseCancelsReminders_ResumePlansAgain()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);

        Assert.Equal(
            new[] { Short(At(9, 25)), Short(At(9, 53)) },
            await desk.AtAsync(At(9), WorkDayCommand.Start));

        Assert.Empty(await desk.AtAsync(At(9, 10), WorkDayCommand.Pause));

        // Пауза на 10 минут сдвигает и короткий, и длинный счётчик.
        Assert.Equal(
            new[] { Short(At(9, 35)), Short(At(10, 3)) },
            await desk.AtAsync(At(9, 20), WorkDayCommand.Resume));
    }

    [Fact]
    public async Task Planning_ManualDayFinishCancelsReminders()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);

        Assert.Empty(await desk.AtAsync(At(10), WorkDayCommand.Finish));
    }

    [Fact]
    public async Task Planning_WindowEndCancelsReminders()
    {
        var desk = ReminderDesk.Create(
            reminderLimit: 4,
            settings: new RhythmSettings(
                workStart: new ClockTime(9, 0),
                workEnd: new ClockTime(10, 0)));
        await desk.AtAsync(At(9), WorkDayCommand.Start);

        Assert.Empty(await desk.AtAsync(At(10, 30)));
    }

    [Fact]
    public async Task Planning_OfferCancelsReminders_RestPlansNext()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);

        // Предложение уже на экране — напоминать о нём не нужно; обычный
        // режим снимает запланированное напоминание, чтобы не дублировать
        // экран.
        Assert.Empty(await desk.AtAsync(At(9, 25)));
        Assert.Null(desk.Port.LastKept);

        // Идущий отдых заканчивается сам, и ритм продолжается от его конца:
        // короткий отдых переносит ещё и счётчик длинного.
        Assert.Equal(
            new[] { Short(At(9, 53)), Short(At(10, 21)) },
            await desk.AtAsync(At(9, 25), WorkDayCommand.StartRest));

        // Досрочное завершение начинает новый интервал работы с этого момента.
        Assert.Equal(
            new[] { Short(At(9, 52)), Short(At(10, 20)) },
            await desk.AtAsync(At(9, 27), WorkDayCommand.FinishRest));
    }

    [Fact]
    public async Task Planning_SkipRestPlansNext()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);
        await desk.AtAsync(At(9, 25));

        Assert.Equal(
            new[] { Short(At(9, 50)), Short(At(10, 18)) },
            await desk.AtAsync(At(9, 25), WorkDayCommand.SkipRest));
    }

    [Fact]
    public async Task Planning_PostponeMovesReminderToNewMoment()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);
        await desk.AtAsync(At(9, 25));

        Assert.Equal(
            new[] { Short(At(9, 30)), Short(At(9, 58)) },
            await desk.AtAsync(At(9, 25), WorkDayCommand.PostponeRest));
    }

    [Fact]
    public async Task Planning_MealAppearsInPlanWithItsDuration()
    {
        var desk = ReminderDesk.Create(
            reminderLimit: 2,
            settings: new RhythmSettings(
                workStart: new ClockTime(12, 30),
                shortRestInterval: TimeSpan.FromMinutes(30),
                longRestInterval: TimeSpan.FromMinutes(120),
                mealStart: new ClockTime(13, 0)));
        await desk.AtAsync(At(12, 30), WorkDayCommand.Start);

        // В 13:00 одновременно короткий отдых и обед: предлагается обед, и он
        // начинает ритм заново от своего конца.
        Assert.Equal(
            new[] { Meal(At(13, 0)), Short(At(14, 30)) },
            await desk.AtAsync(At(12, 30)));
    }

    [Fact]
    public async Task Planning_DisabledNotificationsNotPlannedAndReenabled()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);

        Assert.Empty(await desk.UpdateAsync(
            At(9, 5),
            settings => settings with { NotificationsEnabled = false }));

        Assert.Equal(
            new[] { Short(At(9, 25)), Short(At(9, 53)) },
            await desk.UpdateAsync(
                At(9, 6),
                settings => settings with { NotificationsEnabled = true }));
    }

    [Fact]
    public async Task Planning_DisablingNotificationsDuringOfferRemovesItsAlarm()
    {
        var desk = ReminderDesk.Create(
            reminderLimit: 2,
            settings: new RhythmSettings(strictMode: true));
        await desk.AtAsync(At(9), WorkDayCommand.Start);
        await desk.AtAsync(At(9, 25));
        // Строгий режим удерживает будильник предложения...
        Assert.Equal(Short(At(9, 25)), desk.Port.LastKept);

        // ...но без действующего строгого режима уведомление больше не нужно:
        // напоминания выключены, и будильник снимается.
        Assert.Empty(await desk.UpdateAsync(
            At(9, 26),
            settings => settings with { NotificationsEnabled = false }));
        Assert.Null(desk.Port.LastKept);
    }

    [Fact]
    public async Task Planning_DisabledSoundMakesRemindersSilent()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);

        Assert.Equal(
            new[]
            {
                Short(At(9, 25), playSound: false),
                Short(At(9, 53), playSound: false),
            },
            await desk.UpdateAsync(
                At(9, 5),
                settings => settings with { SoundEnabled = false }));
    }

    [Fact]
    public async Task Planning_OnlyPointsInsideWorkWindowEnterPlan()
    {
        var desk = ReminderDesk.Create(
            reminderLimit: 8,
            settings: new RhythmSettings(
                workStart: new ClockTime(9, 0),
                workEnd: new ClockTime(10, 0)));

        Assert.Equal(
            new[] { Short(At(9, 25)), Short(At(9, 53)) },
            await desk.AtAsync(At(9), WorkDayCommand.Start));
    }

    [Fact]
    public async Task Planning_TimePassingWithoutStateChangeDoesNotRewritePlan()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);
        var cancels = desk.Port.CancelAllCalls;

        await desk.AtAsync(At(9, 1));
        await desk.AtAsync(At(9, 2));
        await desk.AtAsync(At(9, 3));

        Assert.Equal(cancels, desk.Port.CancelAllCalls);
    }

    [Fact]
    public async Task Planning_WriteFailureRetriedOnNextStateChange()
    {
        var port = new FlakyReminderPort();
        var engine = new WorkDayEngine(reminderLimit: 2, reminders: port);

        engine.StartWorkDay(At(9));
        await PlanApplied(engine);

        // Первая запись упала: раскладка не считается переданной, в порту пусто.
        Assert.Empty(port.Planned);

        port.Failing = false;
        engine.Pause(At(9, 10));
        await PlanApplied(engine);
        engine.Resume(At(9, 20));
        await PlanApplied(engine);

        // Повторная попытка удалась: раскладка дошла до порта.
        Assert.Equal(new[] { Short(At(9, 35)), Short(At(10, 3)) }, port.Planned);
    }

    [Fact]
    public async Task Planning_AfterRestartRemindersPlannedAgain()
    {
        var first = ReminderDesk.Create(reminderLimit: 2);
        await first.AtAsync(At(9), WorkDayCommand.Start);
        await first.AtAsync(At(9, 10));

        var port = new RecordingReminderPort();
        var restored = WorkDayEngine.Restore(
            first.Engine.Document(),
            reminderLimit: 2,
            reminders: port);

        restored.Snapshot(At(9, 12));
        await PlanApplied(restored);

        Assert.Equal(new[] { Short(At(9, 25)), Short(At(9, 53)) }, port.Planned);
    }

    [Fact]
    public async Task Planning_ManualMealRemovesMealReminder()
    {
        var desk = ReminderDesk.Create(reminderLimit: 8);
        await desk.AtAsync(At(9), WorkDayCommand.Start);

        await desk.AtAsync(At(10), WorkDayCommand.StartMeal);

        Assert.DoesNotContain(desk.Port.Planned, reminder => reminder.Kind == RestKind.Meal);
    }

    [Fact]
    public async Task Planning_PlanMatchesActualDayRestPoints()
    {
        var desk = ReminderDesk.Create(reminderLimit: 30);
        var planned = await desk.AtAsync(At(9), WorkDayCommand.Start);

        // Независимая проверка: проходим день на движке без порта и записываем
        // каждую точку, которую он действительно предлагает, беря каждый отдых.
        var day = new WorkDayEngine();
        day.StartWorkDay(At(9));
        var now = At(9);
        var offered = new List<RestReminder>();
        while (now < At(18))
        {
            var snapshot = day.Snapshot(now);
            if (snapshot.Phase == WorkDayPhase.Finished)
            {
                break;
            }

            if (snapshot.Phase != WorkDayPhase.RestOffered)
            {
                now = now.Add(TimeSpan.FromMinutes(1));
                continue;
            }

            var duration = snapshot.RestDuration!.Value;
            offered.Add(new RestReminder(
                at: now,
                kind: snapshot.RestKind!.Value,
                duration: duration));
            day.StartRest(now);
            now = now.Add(duration);
            day.Snapshot(now);
        }

        Assert.Equal(offered, planned);
    }

    [Fact]
    public async Task Planning_DefaultPlanPlansOnlyNearestPoints()
    {
        // Раскладка намеренно короткая: заранее планируются только ближайшие
        // восемь точек, чтобы каждая смена состояния переписывала немного
        // напоминаний, а раскладка не тянулась на весь рабочий день.
        Assert.Equal(8, WorkDayEngine.DefaultReminderLimit);

        var port = new RecordingReminderPort();
        var engine = new WorkDayEngine(reminders: port);
        engine.StartWorkDay(At(9));
        await PlanApplied(engine);

        Assert.Equal(WorkDayEngine.DefaultReminderLimit, port.Planned.Count);
        Assert.True(port.Planned[^1].At < At(18));
    }

    [Fact]
    public async Task Planning_WithoutBackgroundTimer_ReturnCatchesUpWithOneRest()
    {
        // Приложение не исполняло код в фоне: между началом дня и возвратом в
        // приложение не было ни одного снимка, а приложение было выгружено.
        var first = ReminderDesk.Create(reminderLimit: 2);
        Assert.Equal(
            new[] { Short(At(9, 25)), Short(At(9, 53)) },
            await first.AtAsync(At(9), WorkDayCommand.Start));

        var port = new RecordingReminderPort();
        var restored = WorkDayEngine.Restore(
            first.Engine.Document(),
            reminderLimit: 2,
            reminders: port);
        var snapshot = restored.Snapshot(At(10, 5));
        await PlanApplied(restored);

        // Фаза и отдых соответствуют реально прошедшему времени, а не тому
        // состоянию, в котором приложение уснуло.
        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(RestKind.Short, snapshot.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(3), snapshot.RestDuration);

        // Прошедшие точки записаны пропусками, предложение ровно одно: очередь
        // из пропущенных отдыхов не копится.
        Assert.Equal(
            2,
            snapshot.Events.Count(message => message.Type == WorkDayEventType.RestSkipped));
        Assert.Single(snapshot.Events, message => message.Type == WorkDayEventType.RestOffered);

        // Пока предложение на экране, напоминать не о чем: прошлые точки из
        // раскладки не возвращаются.
        Assert.Empty(port.Planned);
    }

    [Fact]
    public async Task Planning_ReplanRepeatsPlanWhenPermissionChanges()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        var planned = await desk.AtAsync(At(9), WorkDayCommand.Start);
        var cancels = desk.Port.CancelAllCalls;

        desk.Engine.ReplanReminders(At(9, 5));
        await PlanApplied(desk.Engine);

        // Раскладка не изменилась, но её нужно записать заново: разрешение на
        // точные будильники могли выдать уже после первой записи.
        Assert.Equal(cancels + 1, desk.Port.CancelAllCalls);
        Assert.Equal(planned, desk.Port.Planned);
    }

    [Fact]
    public async Task Planning_ReplanDoesNotChangeDayFlow()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);
        var before = desk.Engine.Snapshot(At(9, 5));

        desk.Engine.ReplanReminders(At(9, 5));
        await PlanApplied(desk.Engine);

        var after = desk.Engine.Snapshot(At(9, 5));
        Assert.Equal(before.Phase, after.Phase);
        Assert.Equal(before.UntilNextRest, after.UntilNextRest);
        Assert.Equal(before.Events.Count, after.Events.Count);
    }

    [Fact]
    public async Task Planning_ProcessSurvivedWithoutTicks_OnlyOneOffer()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);

        // Час без единого вызова снимка — так выглядит свёрнутое приложение.
        // По возвращении отдых предлагается один раз, а не по разу на каждую
        // пропущенную точку.
        var snapshot = desk.Engine.Snapshot(At(10, 5));
        await PlanApplied(desk.Engine);

        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Single(snapshot.Events, message => message.Type == WorkDayEventType.RestOffered);

        // Раскладка, сделанная до сворачивания, заменена: прошлых напоминаний в
        // ней не остаётся.
        Assert.Empty(desk.Port.Planned);
        Assert.True(desk.Port.CancelAllCalls > 1);
    }

    /// <summary>Рабочий день начат в 9:00, короткий отдых предложен в 9:25.</summary>
    private static async Task<ReminderDesk> OfferedAsync()
    {
        var desk = ReminderDesk.Create(reminderLimit: 2);
        await desk.AtAsync(At(9), WorkDayCommand.Start);
        await desk.AtAsync(At(9, 25));
        return desk;
    }

    [Fact]
    public async Task Dismiss_StartRestDismissesOfferReminder()
    {
        var desk = await OfferedAsync();
        Assert.Empty(desk.Port.Dismissed);

        await desk.AtAsync(At(9, 25), WorkDayCommand.StartRest);

        Assert.Equal(new[] { Short(At(9, 25)) }, desk.Port.Dismissed);
    }

    [Fact]
    public async Task Dismiss_PostponeDismissesShownReminder()
    {
        var desk = await OfferedAsync();

        await desk.AtAsync(At(9, 25), WorkDayCommand.PostponeRest);

        Assert.Equal(new[] { Short(At(9, 25)) }, desk.Port.Dismissed);
    }

    [Fact]
    public async Task Dismiss_SkipDismissesShownReminder()
    {
        var desk = await OfferedAsync();

        await desk.AtAsync(At(9, 25), WorkDayCommand.SkipRest);

        Assert.Equal(new[] { Short(At(9, 25)) }, desk.Port.Dismissed);
    }

    [Fact]
    public async Task Dismiss_ManualMealDismissesOfferedRestReminder()
    {
        var desk = await OfferedAsync();

        await desk.AtAsync(At(9, 25), WorkDayCommand.StartMeal);

        Assert.Equal(new[] { Short(At(9, 25)) }, desk.Port.Dismissed);
    }

    [Fact]
    public async Task Dismiss_FinishDayDismissesShownReminder()
    {
        var desk = await OfferedAsync();

        await desk.AtAsync(At(9, 25), WorkDayCommand.Finish);

        Assert.Equal(new[] { Short(At(9, 25)) }, desk.Port.Dismissed);
    }

    [Fact]
    public async Task Dismiss_PauseLeavesReminder_OfferWaitsForResume()
    {
        var desk = await OfferedAsync();

        await desk.AtAsync(At(9, 25), WorkDayCommand.Pause);

        Assert.Empty(desk.Port.Dismissed);
    }

    [Fact]
    public async Task Dismiss_RemembersOfferDurationNotNewSettings()
    {
        var desk = await OfferedAsync();
        // Пока предложение на экране, длительность короткого отдыха меняют:
        // показанное напоминание остаётся прежним, и снимать нужно именно его.
        await desk.UpdateAsync(
            At(9, 26),
            settings => settings with { ShortRestDuration = TimeSpan.FromMinutes(5) });

        await desk.AtAsync(At(9, 26), WorkDayCommand.SkipRest);

        Assert.Equal(new[] { Short(At(9, 25)) }, desk.Port.Dismissed);
    }

    [Fact]
    public async Task Dismiss_WindowEndDismissesShownReminder()
    {
        var desk = ReminderDesk.Create(
            reminderLimit: 2,
            settings: new RhythmSettings(
                workStart: new ClockTime(9, 0),
                workEnd: new ClockTime(9, 30),
                shortRestInterval: TimeSpan.FromMinutes(25)));
        await desk.AtAsync(At(9), WorkDayCommand.Start);
        await desk.AtAsync(At(9, 25));
        Assert.Empty(desk.Port.Dismissed);

        await desk.AtAsync(At(9, 30));

        Assert.Equal(new[] { Short(At(9, 25)) }, desk.Port.Dismissed);
    }
}
