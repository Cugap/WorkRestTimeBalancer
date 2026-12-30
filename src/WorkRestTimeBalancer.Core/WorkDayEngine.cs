namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Движок рабочего дня. Не читает системное время: каждый вызов получает момент
/// от оболочки, поэтому поведение полностью воспроизводимо в тестах.
/// </summary>
/// <remarks>
/// Время внутри одного запуска обязано не убывать. Движок сам держит эту
/// границу: момент, который меньше последнего увиденного, считается тем же
/// последним моментом. Поэтому перевод системных часов назад — до или после
/// перезапуска — не отматывает ритм и не повторяет события.
/// </remarks>
public sealed class WorkDayEngine
{
    /// <summary>Сколько ближайших точек отдыха ядро напоминает заранее по умолчанию.</summary>
    public const int DefaultReminderLimit = 8;

    /// <summary>
    /// Сколько времени человеку даётся на ответ предложением отдыха в действующем
    /// строгом режиме: по истечении отдых начинается сам. Длительность не
    /// настраивается.
    /// </summary>
    public static TimeSpan StrictGrace { get; } = TimeSpan.FromSeconds(15);

    private static readonly WorkDayCommandAccepted Accepted = new();

    /// <summary>
    /// Настройки, переданные сюда, считаются доверенными: значения по умолчанию
    /// или восстановленные из хранилища. Диапазоны для ввода пользователя
    /// проверяет <see cref="UpdateSettings"/>; конструктор их не перепроверяет.
    /// </summary>
    public WorkDayEngine(
        RhythmSettings? settings = null,
        TimeSpan? postponeDuration = null,
        int maxPostponements = 2,
        IReadOnlyList<Exercise>? catalog = null,
        int reminderLimit = DefaultReminderLimit,
        RestReminderPort? reminders = null)
    {
        _settings = settings ?? RhythmSettings.Defaults;
        PostponeDuration = postponeDuration ?? TimeSpan.FromMinutes(5);
        MaxPostponements = maxPostponements;
        Catalog = catalog ?? ExerciseCatalog.All;
        ReminderLimit = reminderLimit;
        _reminders = reminders;
    }

    /// <summary>
    /// Восстановить движок из документа: настройки, журнал и, если он есть,
    /// текущий рабочий день. Состояние дня применяется как есть; отставание по
    /// времени разбирает первая синхронизация — как будто приложение было
    /// закрыто с момента <see cref="WorkDayState.LastObservedAt"/>.
    /// </summary>
    public static WorkDayEngine Restore(
        PersistedDocument document,
        TimeSpan? postponeDuration = null,
        int maxPostponements = 2,
        IReadOnlyList<Exercise>? catalog = null,
        int reminderLimit = DefaultReminderLimit,
        RestReminderPort? reminders = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var engine = new WorkDayEngine(
            settings: document.Settings,
            postponeDuration: postponeDuration,
            maxPostponements: maxPostponements,
            catalog: catalog,
            reminderLimit: reminderLimit,
            reminders: reminders);
        engine._events.AddRange(document.Journal);
        if (document.Day is not null)
        {
            engine.ApplyState(document.Day);
        }

        return engine;
    }

    /// <summary>Действующие настройки ритма и рабочего окна.</summary>
    private RhythmSettings _settings;

    /// <summary>На сколько сдвигается предложение отдыха при отложении.</summary>
    public TimeSpan PostponeDuration { get; }

    /// <summary>Сколько отложений подряд допускается для одного предложения отдыха.</summary>
    public int MaxPostponements { get; }

    /// <summary>Набор упражнений, из которого ядро выбирает их по кругу.</summary>
    public IReadOnlyList<Exercise> Catalog { get; }

    /// <summary>
    /// Сколько ближайших точек отдыха напоминать заранее. Небольшое окно —
    /// защитная граница: каждая смена состояния переписывает только актуальные
    /// напоминания, а раскладка не тянется на весь рабочий день.
    /// </summary>
    public int ReminderLimit { get; }

    /// <summary>
    /// Порт напоминаний; null — ядро работает без напоминаний (тесты ядра и
    /// платформы без уведомлений).
    /// </summary>
    private readonly RestReminderPort? _reminders;

    /// <summary>
    /// Рабочее окно из действующих настроек. Оно есть всегда: движок хранит
    /// только допустимые настройки.
    /// </summary>
    private WorkWindow Window =>
        _settings.WorkWindow ?? throw new InvalidOperationException("work window is not configured");

    private WorkDayPhase _phase = WorkDayPhase.NotStarted;
    private DateTime? _startedAt;
    private DateTime? _finishedAt;
    private DateTime? _runningSince;
    private DateTime? _pausedAt;
    private DateTime? _workWindowEndsAt;

    /// <summary>Момент следующего короткого отдыха по счётчику ритма.</summary>
    private DateTime? _nextShortRestAt;

    /// <summary>Момент следующего длинного отдыха по счётчику ритма.</summary>
    private DateTime? _nextLongRestAt;

    /// <summary>Момент предложения обеда в текущем рабочем дне с учётом отложений.</summary>
    private DateTime? _nextMealAt;

    /// <summary>Обед в этом рабочем дне уже состоялся (начат или пропущен).</summary>
    private bool _mealTaken;

    /// <summary>
    /// Момент ближайшего предложения отдыха: минимум из счётчиков и обеда или
    /// отложенный момент.
    /// </summary>
    private DateTime? _nextRestAt;

    /// <summary>
    /// Вид отдыха, который будет предложен в <see cref="_nextRestAt"/>. Отложение
    /// его не меняет, поэтому отложенный длинный отдых остаётся длинным.
    /// </summary>
    private RestKind? _offerKind;

    /// <summary>Вид предложенного или идущего отдыха.</summary>
    private RestKind? _currentRestKind;

    private bool _restOffered;

    /// <summary>
    /// Момент, когда движок впервые увидел текущее предложение. Живёт только в
    /// памяти: восстановление из документа начинает отсчёт заново, поэтому в
    /// <see cref="WorkDayState"/> его нет.
    /// </summary>
    private DateTime? _restOfferedAt;

    /// <summary>
    /// Напоминание о показанном предложении — ровно то, что ушло в порт при
    /// предложении. Снимается, когда человек отвечает на отдых в приложении;
    /// хранится с длительностью и звуком на момент предложения, а не с новыми
    /// настройками.
    /// </summary>
    private RestReminder? _openReminder;
    private DateTime? _restEndsAt;
    private DateTime? _restStartedAt;

    /// <summary>
    /// Плановая длительность идущего отдыха на момент его начала. Изменение
    /// настроек не переписывает идущий отдых.
    /// </summary>
    private TimeSpan? _restPlannedDuration;
    private DateTime? _workIntervalStartedAt;
    private int _postponesUsed;
    private IReadOnlyList<Exercise> _restExercises = Array.Empty<Exercise>();
    private WorkDayEvent? _lastRestFinished;
    private int _nextExerciseIndex;

    /// <summary>
    /// Курсор на первое упражнение плана идущего отдыха. При досрочном конце
    /// отдыха по нему видно, с какого упражнения начать следующий. Null — отдых
    /// не идёт или документ старый: тогда перемотка не применяется.
    /// </summary>
    private int? _restExerciseStartIndex;
    private readonly List<WorkDayEvent> _events = new();

    /// <summary>
    /// Последний момент, который движок уже обработал. Нижняя граница времени:
    /// всё, что раньше, считается этим моментом.
    /// </summary>
    private DateTime? _lastObservedAt;

    /// <summary>
    /// Момент последнего наблюдения на сохранении: с него начинается разбор
    /// времени, прошедшего при закрытом приложении. Живёт только до первой
    /// синхронизации после восстановления.
    /// </summary>
    private DateTime? _closedSince;

    /// <summary>
    /// Собрать документ из текущего состояния. Состояние дня отсутствует, пока
    /// рабочий день не начат; журнал и настройки сохраняются всегда.
    /// </summary>
    public PersistedDocument Document() => new(
        settings: _settings,
        journal: _events,
        day: _phase == WorkDayPhase.NotStarted ? null : State());

    /// <summary>Отметить в журнале, что настройки и журнал сохранены в файл переноса.</summary>
    public void RecordExport(DateTime now)
    {
        _events.Add(WorkDayEvent.DataExported(SyncWithClock(now)));
    }

    /// <summary>
    /// Заменить настройки и журнал импортированным документом с момента
    /// <paramref name="now"/>.
    /// </summary>
    /// <remarks>
    /// Идущий рабочий день не трогается: фаза, начало интервала работы, идущий
    /// отдых и показанное предложение остаются прежними, а новые настройки лишь
    /// применяются к расчёту следующих отдыхов. Состояние дня из документа
    /// игнорируется — переносится только то, что спецификация называет данными.
    /// Момент импорта дописывается в конец нового журнала. Настройки
    /// проверяются теми же правилами, что и ввод на экране настроек: движок
    /// хранит только допустимые значения. Отказ ничего не меняет — ни настроек,
    /// ни журнала, ни времени последнего наблюдения.
    /// </remarks>
    public WorkDayCommandResult ApplyImportedDocument(DateTime now, PersistedDocument imported)
    {
        ArgumentNullException.ThrowIfNull(imported);
        var violation = SettingsValidation.Violation(imported.Settings);
        if (violation is not null)
        {
            return new WorkDayCommandRejected(violation.Value);
        }

        now = SyncWithClock(now);

        var previous = _settings;
        _settings = imported.Settings;
        _events.Clear();
        _events.AddRange(imported.Journal);
        _events.Add(WorkDayEvent.DataImported(now));
        _lastRestFinished = LastRestFinishedInJournal();
        ApplySettingsToSchedule(now, previous);
        ApplyStrictModeTransition(now, previous);
        return Accepted;
    }

    private WorkDayState State() => new(
        lastObservedAt: _lastObservedAt,
        phase: _phase,
        startedAt: _startedAt,
        finishedAt: _finishedAt,
        runningSince: _runningSince,
        pausedAt: _pausedAt,
        workWindowEndsAt: _workWindowEndsAt,
        nextShortRestAt: _nextShortRestAt,
        nextLongRestAt: _nextLongRestAt,
        nextMealAt: _nextMealAt,
        mealTaken: _mealTaken,
        nextRestAt: _nextRestAt,
        offerKind: _offerKind,
        currentRestKind: _currentRestKind,
        restOffered: _restOffered,
        restEndsAt: _restEndsAt,
        restStartedAt: _restStartedAt,
        restPlannedDuration: _restPlannedDuration,
        workIntervalStartedAt: _workIntervalStartedAt,
        postponesUsed: _postponesUsed,
        restExercises: _restExercises,
        nextExerciseIndex: _nextExerciseIndex,
        restExerciseStartIndex: _restExerciseStartIndex);

    private void ApplyState(WorkDayState state)
    {
        _phase = state.Phase;
        _startedAt = state.StartedAt;
        _finishedAt = state.FinishedAt;
        _runningSince = state.RunningSince;
        _pausedAt = state.PausedAt;
        _workWindowEndsAt = state.WorkWindowEndsAt;
        _nextShortRestAt = state.NextShortRestAt;
        _nextLongRestAt = state.NextLongRestAt;
        _nextMealAt = state.NextMealAt;
        _mealTaken = state.MealTaken;
        _nextRestAt = state.NextRestAt;
        _offerKind = state.OfferKind;
        _currentRestKind = state.CurrentRestKind;
        _restOffered = state.RestOffered;
        // Показанное уведомление после перезапуска заново создаёт первая
        // синхронизация: платформа опознаёт напоминание по моменту и виду.
        _openReminder = null;
        // Момент предложения в документе не хранится: после восстановления
        // отсчёт автостарта начинается с первого наблюдения.
        _restOfferedAt = null;
        _restEndsAt = state.RestEndsAt;
        _restStartedAt = state.RestStartedAt;
        _restPlannedDuration = state.RestPlannedDuration;
        _workIntervalStartedAt = state.WorkIntervalStartedAt;
        _postponesUsed = state.PostponesUsed;
        _restExercises = state.RestExercises;
        _nextExerciseIndex = state.NextExerciseIndex;
        _restExerciseStartIndex = state.RestExerciseStartIndex;
        _lastObservedAt = state.LastObservedAt;
        _closedSince = state.LastObservedAt;
        _lastRestFinished = LastRestFinishedInJournal();
    }

    /// <summary>
    /// Последнее завершение отдыха в журнале текущего рабочего дня: снимок
    /// восстанавливает его по журналу, а не хранит второй копией.
    /// </summary>
    private WorkDayEvent? LastRestFinishedInJournal()
    {
        for (var index = _events.Count - 1; index >= 0; index--)
        {
            var message = _events[index];
            if (message.Type == WorkDayEventType.RestFinished)
            {
                return message;
            }

            if (message.Type == WorkDayEventType.WorkDayStarted)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Принять команду из снимка: <see cref="WorkDaySnapshot.AvailableCommands"/>
    /// сообщает, какие значения допустимы в текущей фазе. Каждая ветка идёт
    /// через <see cref="Commanded"/>, поэтому синхронизация часов и пуш плана
    /// напоминаний идентичны прямому вызову соответствующего метода.
    /// </summary>
    public WorkDayCommandResult Execute(WorkDayCommand command, DateTime now) => command switch
    {
        WorkDayCommand.Start => Commanded(now, StartWorkDayAt),
        WorkDayCommand.Pause => Commanded(now, PauseAt),
        WorkDayCommand.Resume => Commanded(now, ResumeAt),
        WorkDayCommand.Finish => Commanded(now, FinishWorkDayAt),
        WorkDayCommand.StartRest => Commanded(now, StartRestAt),
        WorkDayCommand.FinishRest => Commanded(now, FinishRestAt),
        WorkDayCommand.SkipRest => Commanded(now, SkipRestAt),
        WorkDayCommand.PostponeRest => Commanded(now, PostponeRestAt),
        WorkDayCommand.StartMeal => Commanded(now, StartMealAt),
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>Начать рабочий день.</summary>
    public WorkDayCommandResult StartWorkDay(DateTime now) =>
        Commanded(now, StartWorkDayAt);

    private WorkDayCommandResult StartWorkDayAt(DateTime now)
    {
        if (VisiblePhase != WorkDayPhase.NotStarted && VisiblePhase != WorkDayPhase.Finished)
        {
            return new WorkDayCommandRejected(RejectionReason.WorkDayAlreadyInProgress);
        }

        if (!Window.Contains(now))
        {
            return new WorkDayCommandRejected(RejectionReason.OutsideWorkWindow);
        }

        _phase = WorkDayPhase.Running;
        _startedAt = now;
        _finishedAt = null;
        _runningSince = now;
        _workWindowEndsAt = Window.EndOn(now);
        _nextShortRestAt = now.Add(_settings.ShortRestInterval);
        _nextLongRestAt = now.Add(_settings.LongRestInterval);
        _mealTaken = false;
        _nextMealAt = InitialMealAt(now);
        ScheduleNextOffer();
        _restOffered = false;
        _restOfferedAt = null;
        _currentRestKind = null;
        _openReminder = null;
        _restEndsAt = null;
        _restStartedAt = null;
        _restExercises = Array.Empty<Exercise>();
        _restExerciseStartIndex = null;
        _lastRestFinished = null;
        _workIntervalStartedAt = now;
        _pausedAt = null;
        _postponesUsed = 0;
        _events.Add(WorkDayEvent.Started(now));
        return Accepted;
    }

    /// <summary>
    /// Начать предложенный отдых: работа замирает, идёт таймер отдыха.
    /// Упражнения выбираются по кругу один раз — на момент начала отдыха.
    /// </summary>
    public WorkDayCommandResult StartRest(DateTime now) => Commanded(now, StartRestAt);

    private WorkDayCommandResult StartRestAt(DateTime now)
    {
        var rejection = RestCommandRejection;
        if (rejection is not null)
        {
            return new WorkDayCommandRejected(rejection.Value);
        }

        DismissOfferedReminder();
        BeginRest(now, _currentRestKind!.Value);
        return Accepted;
    }

    /// <summary>
    /// Начать обед вручную в любой момент идущего рабочего дня, даже раньше
    /// назначенного времени. Ручной обед считается состоявшимся: повторно в
    /// этом рабочем дне он не предлагается и не начинается.
    /// </summary>
    public WorkDayCommandResult StartMeal(DateTime now) => Commanded(now, StartMealAt);

    private WorkDayCommandResult StartMealAt(DateTime now)
    {
        RejectionReason? rejection = _phase switch
        {
            WorkDayPhase.NotStarted => RejectionReason.WorkDayNotStarted,
            WorkDayPhase.Finished => RejectionReason.WorkDayAlreadyFinished,
            WorkDayPhase.Paused => RejectionReason.WorkDayAlreadyPaused,
            WorkDayPhase.Resting => RejectionReason.RestInProgress,
            WorkDayPhase.Running or WorkDayPhase.RestOffered => null,
            _ => throw new ArgumentOutOfRangeException(nameof(now)),
        };
        if (rejection is not null)
        {
            return new WorkDayCommandRejected(rejection.Value);
        }

        if (_mealTaken)
        {
            return new WorkDayCommandRejected(RejectionReason.MealAlreadyTaken);
        }

        DismissOfferedReminder();
        BeginRest(now, RestKind.Meal);
        return Accepted;
    }

    /// <summary>
    /// Начать отдых <paramref name="kind"/> с момента <paramref name="now"/>:
    /// работа замирает, идёт таймер, а упражнения выбираются один раз на весь
    /// отдых. <paramref name="cause"/> отличает начало человеком от автостарта
    /// строгого режима.
    /// </summary>
    private void BeginRest(DateTime now, RestKind kind, RestStartCause cause = RestStartCause.Manual)
    {
        _runningSince = null;
        _phase = WorkDayPhase.Resting;
        _currentRestKind = kind;
        _restPlannedDuration = RestKindProfile.RestDuration(kind, _settings);
        _restEndsAt = now.Add(_restPlannedDuration.Value);
        _restStartedAt = now;
        _restExercises = PlanRotationFor(kind);
        _restOffered = false;
        _restOfferedAt = null;
        _openReminder = null;
        _nextRestAt = null;
        _offerKind = null;
        _workIntervalStartedAt = null;
        _postponesUsed = 0;
        if (kind == RestKind.Meal)
        {
            _mealTaken = true;
            _nextMealAt = null;
        }

        _events.Add(WorkDayEvent.RestStarted(
            now,
            kind,
            plannedDuration: _restPlannedDuration,
            restStartCause: cause));
    }

    /// <summary>
    /// Завершить идущий отдых досрочно: новый интервал работы начинается с этого
    /// момента, и ритм продолжается от него.
    /// </summary>
    public WorkDayCommandResult FinishRest(DateTime now) => Commanded(now, FinishRestAt);

    private WorkDayCommandResult FinishRestAt(DateTime now)
    {
        if (_phase != WorkDayPhase.Resting)
        {
            return new WorkDayCommandRejected(RejectionReason.RestNotInProgress);
        }

        EndRest(now, RestFinishReason.Early);
        return Accepted;
    }

    /// <summary>
    /// Пропустить предложенный отдых: новый интервал работы начинается сразу с
    /// момента пропуска, долг за пропуск не копится.
    /// </summary>
    /// <remarks>
    /// Счётчик короткого отдыха при пропуске начинается заново. Счётчик длинного
    /// отдыха пропуск не обнуляет: следующий длинный отдых наступает через
    /// интервал длинного отдыха от плановой точки пропущенного, а если пропуск
    /// случился позже этого срока — от момента пропуска. Так пропуск не создаёт
    /// ни долга, ни немедленного повторного предложения.
    /// </remarks>
    public WorkDayCommandResult SkipRest(DateTime now) => Commanded(now, SkipRestAt);

    private WorkDayCommandResult SkipRestAt(DateTime now)
    {
        var rejection = RestCommandRejection;
        if (rejection is not null)
        {
            return new WorkDayCommandRejected(rejection.Value);
        }

        SkipAt(now, _currentRestKind!.Value);
        return Accepted;
    }

    /// <summary>
    /// Правила пропуска в момент <paramref name="at"/> для отдыха
    /// <paramref name="kind"/>. Пропуск не создаёт долга: счётчик короткого
    /// отдыха начинается заново, счётчик длинного не обнуляется, а новый
    /// интервал работы начинается с момента пропуска.
    /// </summary>
    private void SkipAt(DateTime at, RestKind kind)
    {
        DismissOfferedReminder();
        _restOffered = false;
        _restOfferedAt = null;
        _currentRestKind = null;
        var counters = RestCounters.AfterSkip(
            counters: new RestCounters(
                shortAt: _nextShortRestAt,
                longAt: _nextLongRestAt,
                mealAt: MealCandidateAt),
            kind: kind,
            skippedAt: at,
            settings: _settings);
        _nextShortRestAt = counters.ShortAt;
        _nextLongRestAt = counters.LongAt;
        if (kind == RestKind.Meal)
        {
            // Пропущенный обед считается состоявшимся: повторно в этом рабочем
            // дне он не предлагается.
            _mealTaken = true;
            _nextMealAt = null;
        }

        ScheduleNextOffer();
        _workIntervalStartedAt = at;
        _postponesUsed = 0;
        _events.Add(WorkDayEvent.RestSkipped(
            at,
            kind,
            plannedDuration: RestKindProfile.RestDuration(kind, _settings)));
    }

    /// <summary>
    /// Отложить предложенный отдых: предложение вернётся через
    /// <see cref="PostponeDuration"/>, а время работы продолжит идти.
    /// Допускается не больше <see cref="MaxPostponements"/> отложений подряд.
    /// </summary>
    public WorkDayCommandResult PostponeRest(DateTime now) => Commanded(now, PostponeRestAt);

    private WorkDayCommandResult PostponeRestAt(DateTime now)
    {
        var rejection = RestCommandRejection;
        if (rejection is not null)
        {
            return new WorkDayCommandRejected(rejection.Value);
        }

        if (_postponesUsed >= MaxPostponements)
        {
            return new WorkDayCommandRejected(RejectionReason.PostponeLimitReached);
        }

        DismissOfferedReminder();
        _postponesUsed++;
        _restOffered = false;
        _restOfferedAt = null;
        var kind = _currentRestKind!.Value;
        _currentRestKind = null;
        _nextRestAt = now.Add(PostponeDuration);
        if (kind == RestKind.Meal)
        {
            _nextMealAt = _nextRestAt;
        }

        _events.Add(WorkDayEvent.RestPostponed(
            now,
            kind,
            plannedDuration: RestKindProfile.RestDuration(kind, _settings)));
        return Accepted;
    }

    /// <summary>Почему команда отдыха не может выполниться прямо сейчас.</summary>
    private RejectionReason? RestCommandRejection
    {
        get
        {
            if (_phase == WorkDayPhase.Resting)
            {
                return RejectionReason.RestInProgress;
            }

            if (_phase != WorkDayPhase.Running || !_restOffered)
            {
                return RejectionReason.RestNotOffered;
            }

            return null;
        }
    }

    /// <summary>
    /// Поставить рабочий день на паузу: счёт рабочего времени замирает.
    /// Предложенный отдых на паузе ждёт возобновления.
    /// </summary>
    public WorkDayCommandResult Pause(DateTime now) => Commanded(now, PauseAt);

    private WorkDayCommandResult PauseAt(DateTime now)
    {
        RejectionReason? rejection = VisiblePhase switch
        {
            WorkDayPhase.NotStarted => RejectionReason.WorkDayNotStarted,
            WorkDayPhase.Finished => RejectionReason.WorkDayAlreadyFinished,
            WorkDayPhase.Paused => RejectionReason.WorkDayAlreadyPaused,
            WorkDayPhase.Resting => RejectionReason.RestInProgress,
            WorkDayPhase.Running or WorkDayPhase.RestOffered => null,
            _ => throw new ArgumentOutOfRangeException(nameof(now)),
        };
        if (rejection is not null)
        {
            return new WorkDayCommandRejected(rejection.Value);
        }

        _runningSince = null;
        _pausedAt = now;
        _phase = WorkDayPhase.Paused;
        _events.Add(WorkDayEvent.Paused(now));
        return Accepted;
    }

    /// <summary>
    /// Продолжить рабочий день после паузы: счёт идёт с того же места, а
    /// следующий отдых сдвигается на длительность паузы.
    /// </summary>
    public WorkDayCommandResult Resume(DateTime now) => Commanded(now, ResumeAt);

    private WorkDayCommandResult ResumeAt(DateTime now)
    {
        RejectionReason? rejection = _phase switch
        {
            WorkDayPhase.NotStarted => RejectionReason.WorkDayNotStarted,
            WorkDayPhase.Finished => RejectionReason.WorkDayAlreadyFinished,
            WorkDayPhase.Paused => null,
            WorkDayPhase.Resting => RejectionReason.RestInProgress,
            WorkDayPhase.Running or WorkDayPhase.RestOffered => RejectionReason.WorkDayNotPaused,
            _ => throw new ArgumentOutOfRangeException(nameof(now)),
        };
        if (rejection is not null)
        {
            return new WorkDayCommandRejected(rejection.Value);
        }

        var pausedFor = now - _pausedAt!.Value;
        _nextShortRestAt = _nextShortRestAt?.Add(pausedFor);
        _nextLongRestAt = _nextLongRestAt?.Add(pausedFor);
        if (!_restOffered && _offerKind != RestKind.Meal)
        {
            // Момент обеда — настенное время: пауза его не сдвигает. Обед,
            // наступивший на паузе, ждёт возобновления и предлагается сразу.
            _nextRestAt = _nextRestAt?.Add(pausedFor);
        }

        _pausedAt = null;
        _runningSince = now;
        _phase = WorkDayPhase.Running;
        if (_restOffered)
        {
            // Возобновление при ожидающем предложении начинает отсчёт заново:
            // на паузе автостарт не срабатывает, человек получает полные 15 секунд.
            _restOfferedAt = now;
        }

        _events.Add(WorkDayEvent.Resumed(now));
        return Accepted;
    }

    /// <summary>Завершить рабочий день вручную. Идущий отдых при этом прерывается.</summary>
    public WorkDayCommandResult FinishWorkDay(DateTime now) => Commanded(now, FinishWorkDayAt);

    private WorkDayCommandResult FinishWorkDayAt(DateTime now)
    {
        RejectionReason? rejection = _phase switch
        {
            WorkDayPhase.NotStarted => RejectionReason.WorkDayNotStarted,
            WorkDayPhase.Finished => RejectionReason.WorkDayAlreadyFinished,
            WorkDayPhase.Running or WorkDayPhase.Paused or WorkDayPhase.RestOffered
                or WorkDayPhase.Resting => null,
            _ => throw new ArgumentOutOfRangeException(nameof(now)),
        };
        if (rejection is not null)
        {
            return new WorkDayCommandRejected(rejection.Value);
        }

        DismissOfferedReminder();
        if (_phase == WorkDayPhase.Resting)
        {
            // Отдых прерван завершением дня: в журнале он считается завершённым.
            var restFinished = RestFinishedEvent(now, RestFinishReason.WorkDayEnded);
            _lastRestFinished = restFinished;
            RewindExerciseCursor(now);
            ClearRest();
            _events.Add(restFinished);
        }

        if (_phase == WorkDayPhase.Running)
        {
            _runningSince = null;
        }

        _phase = WorkDayPhase.Finished;
        _finishedAt = now;
        ClearSchedule();
        _workIntervalStartedAt = null;
        _pausedAt = null;
        _postponesUsed = 0;
        _events.Add(WorkDayEvent.Finished(now, WorkDayFinishReason.Manual));
        return Accepted;
    }

    /// <summary>
    /// Применить новые настройки с момента <paramref name="now"/>.
    /// </summary>
    /// <remarks>
    /// Недопустимые значения отклоняются целиком: ни настройки, ни ритм не
    /// меняются. Принятые настройки сразу влияют на расчёт следующего отдыха и
    /// пересчитывают конец рабочего окна текущего дня, но не прерывают идущий
    /// отдых, не отменяют показанное предложение и не завершают рабочий день.
    /// </remarks>
    public WorkDayCommandResult UpdateSettings(DateTime now, RhythmSettings candidate) =>
        Commanded(now, at => UpdateSettingsAt(at, candidate));

    private WorkDayCommandResult UpdateSettingsAt(DateTime now, RhythmSettings candidate)
    {
        var violation = SettingsValidation.Violation(candidate);
        if (violation is not null)
        {
            return new WorkDayCommandRejected(violation.Value);
        }

        var previous = _settings;
        _settings = candidate;
        ApplySettingsToSchedule(now, previous);
        ApplyStrictModeTransition(now, previous);
        _events.Add(WorkDayEvent.SettingsChanged(now));
        return Accepted;
    }

    /// <summary>Вернуть все настройки к значениям по умолчанию.</summary>
    public WorkDayCommandResult ResetSettings(DateTime now) =>
        Commanded(now, at => UpdateSettingsAt(at, RhythmSettings.Defaults));

    /// <summary>
    /// Перенести действующие настройки на уже запланированный ритм.
    /// </summary>
    /// <remarks>
    /// Счётчики пересчитываются от своей точки отсчёта: момент следующего отдыха
    /// уже равен «отсчёт + прежний интервал», поэтому достаточно заменить
    /// слагаемое. Идущий отдых и текущее предложение не трогаются — они
    /// доигрывают по прежним значениям, а новые интервалы применятся к расчёту
    /// следующего отдыха.
    /// </remarks>
    private void ApplySettingsToSchedule(DateTime now, RhythmSettings previous)
    {
        if (_phase == WorkDayPhase.NotStarted || _phase == WorkDayPhase.Finished)
        {
            return;
        }

        _workWindowEndsAt = Window.EndOn(_startedAt ?? now);

        if (_phase == WorkDayPhase.Resting || _restOffered)
        {
            return;
        }

        _nextShortRestAt = RebaseInterval(
            _nextShortRestAt,
            previous.ShortRestInterval,
            _settings.ShortRestInterval);
        _nextLongRestAt = RebaseInterval(
            _nextLongRestAt,
            previous.LongRestInterval,
            _settings.LongRestInterval);
        if (!_mealTaken && _postponesUsed == 0)
        {
            // Отложенный обед сохраняет свой момент: отложение — часть текущего
            // предложения, а настройки меняют только базовое время обеда.
            _nextMealAt = InitialMealAt(now);
        }

        ScheduleNextOffer();
    }

    /// <summary>Сдвинуть момент, построенный как «отсчёт + previous», на updated.</summary>
    private static DateTime? RebaseInterval(DateTime? moment, TimeSpan previous, TimeSpan updated) =>
        moment is null ? null : moment.Value - previous + updated;

    /// <summary>
    /// Переход действующего строгого режима. Включение при ожидающем
    /// предложении начинает отсчёт заново: человек получает полные 15 секунд с
    /// момента включения. Выключение отменяет автостарт, но оставляет
    /// предложение обычным.
    /// </summary>
    private void ApplyStrictModeTransition(DateTime now, RhythmSettings previous)
    {
        if (previous.StrictModeActive == _settings.StrictModeActive)
        {
            return;
        }

        if (_settings.StrictModeActive)
        {
            if (_restOffered)
            {
                _restOfferedAt = now;
            }
        }
        else
        {
            _restOfferedAt = null;
        }
    }

    /// <summary>
    /// Явный тик часов: продвинуть состояние до <paramref name="now"/> —
    /// догнать пропущенное, автозавершить отдых, закрыть день на конце окна,
    /// автозапустить отдых в строгом режиме — и вернуть снимок
    /// спроецированного состояния, передав изменившуюся раскладку напоминаний
    /// в порт. Чистое чтение без этих побочных эффектов —
    /// <see cref="PeekSnapshot"/>.
    /// </summary>
    public WorkDaySnapshot Snapshot(DateTime now)
    {
        now = SyncWithClock(now);
        var snapshot = Project(now);
        PushReminderPlan();
        return snapshot;
    }

    /// <summary>
    /// Чистое чтение снапшота на момент <paramref name="now"/>: не двигает
    /// часы, ничего не автозавершает, не закрывает и не автозапускает и не
    /// трогает напоминания — только проецирует текущее состояние.
    /// </summary>
    public WorkDaySnapshot PeekSnapshot(DateTime now) => Project(now);

    private WorkDaySnapshot Project(DateTime now)
    {
        var rotation = RotationAt(now);

        var snapshot = new WorkDaySnapshot(
            phase: VisiblePhase,
            availableCommands: AvailableCommands(now),
            settings: _settings,
            remainingInWorkWindow: RemainingInWorkWindow(now),
            remainingPostponements: MaxPostponements - _postponesUsed,
            events: _events,
            exercises: _restExercises,
            currentExercise: rotation.Current,
            remainingExercise: rotation.Remaining,
            nextExercise: rotation.Next,
            startedAt: _startedAt,
            finishedAt: _finishedAt,
            workWindowEndsAt: _workWindowEndsAt,
            workIntervalStartedAt: _workIntervalStartedAt,
            restKind: SnapshotRestKind,
            restDuration: SnapshotRestDuration,
            nextRestAt: NextRestAtWithinWindow,
            untilNextRest: UntilNextRest(now),
            untilAutoStart: UntilAutoStart(now),
            remainingRest: RemainingRest(now),
            lastRestFinished: _lastRestFinished);

        return snapshot;
    }

    /// <summary>
    /// Выполнить команду и обновить напоминания. Время догоняется до
    /// <paramref name="now"/> до команды, поэтому и отказ может изменить
    /// состояние — раскладка напоминаний обновляется при любом исходе команды.
    /// </summary>
    private WorkDayCommandResult Commanded(DateTime now, Func<DateTime, WorkDayCommandResult> command)
    {
        var result = command(SyncWithClock(now));
        PushReminderPlan();
        return result;
    }

    /// <summary>
    /// Последняя раскладка, переданная в порт: повторная передача того же
    /// списка не делается, иначе тик экрана переписывал бы уведомления каждую
    /// секунду.
    /// </summary>
    private IReadOnlyList<RestReminder> _pushedReminders = Array.Empty<RestReminder>();

    /// <summary>
    /// Напоминание, которое последняя запись раскладки попросила сохранить.
    /// Решение зависит от действующего строгого режима, а не только от списка:
    /// выключение напоминаний при пустой раскладке всё равно должно снять
    /// будильник предложения.
    /// </summary>
    private RestReminder? _pushedKeep;

    /// <summary>Раскладки уходят в порт строго по очереди: поздняя не обгоняет раннюю.</summary>
    private Task _reminderWrites = Task.CompletedTask;

    /// <summary>
    /// Завершается, когда все записи напоминаний, поставленные в очередь до
    /// вызова, выполнены портом. Тесты и заинтересованные вызывающие коды ждут
    /// эту очередь вместо угадывания планировщика через <c>Task.Yield()</c>.
    /// Записи, поставленные после вызова, в ожидание не входят.
    /// </summary>
    public Task RemindersFlushed() => _reminderWrites;

    private void EnqueueReminderWrite(Func<Task> action)
    {
        _reminderWrites = ContinueReminderWrites(_reminderWrites, action);
    }

    private static async Task ContinueReminderWrites(Task previous, Func<Task> action)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch
        {
            // Предыдущая запись уже обработала свой сбой; цепочка продолжается.
        }

        try
        {
            await action().ConfigureAwait(false);
        }
        catch
        {
            // Сбой платформенных напоминаний не должен ломать ритм.
        }
    }

    /// <summary>
    /// Снять показанное напоминание о предложенном отдыхе: человек ответил на
    /// него в приложении. Платформа сама снимает только ещё не показанные
    /// напоминания, поэтому ей возвращается то же напоминание, что было
    /// предложено.
    /// </summary>
    private void DismissOfferedReminder()
    {
        var port = _reminders;
        var reminder = _openReminder;
        _openReminder = null;
        if (port is null || reminder is null)
        {
            return;
        }

        EnqueueReminderWrite(() => port.DismissAsync(reminder));
    }

    /// <summary>
    /// Перепланировать напоминания, даже если раскладка не изменилась.
    /// </summary>
    /// <remarks>
    /// Разрешение на точные будильники могло появиться уже после того, как
    /// раскладка была записана неточной. Тогда тот же список точек нужно
    /// записать заново, иначе настройки говорят «точные», а будильники остаются
    /// неточными до следующей смены состояния.
    /// </remarks>
    public void ReplanReminders(DateTime now)
    {
        SyncWithClock(now);
        PushReminderPlan(force: true);
    }

    private void PushReminderPlan(bool force = false)
    {
        var port = _reminders;
        if (port is null)
        {
            return;
        }

        var plan = ReminderPlanForState();
        // В действующем строгом режиме показанное предложение остаётся
        // запланированным: фоновый тик мог заметить отдых, когда приложение не
        // показывает его, и уведомление — единственный триггер. В обычном режиме
        // предложение при видимом приложении уже на экране, и напоминание
        // по-прежнему снимается, чтобы не дублировать его.
        var keep = _settings.StrictModeActive ? _openReminder : null;
        if (!force && SameReminders(plan, _pushedReminders) && keep == _pushedKeep)
        {
            return;
        }

        EnqueueReminderWrite(async () =>
        {
            await port.CancelAllAsync(keep).ConfigureAwait(false);
            foreach (var reminder in plan)
            {
                await port.ScheduleAsync(reminder).ConfigureAwait(false);
            }

            // Раскладка считается переданной только после успешной записи:
            // иначе сбой платформы навсегда скрыл бы повторную попытку.
            _pushedReminders = plan;
            _pushedKeep = keep;
        });
    }

    private static bool SameReminders(
        IReadOnlyList<RestReminder> left,
        IReadOnlyList<RestReminder> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index] != right[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Напоминания на ближайшие точки отдыха: не больше <see cref="ReminderLimit"/>
    /// штук и только внутри рабочего окна. Пустой список означает «отменить всё»
    /// — так ядро отвечает на паузу, конец рабочего дня, выключенные напоминания
    /// и уже показанное или идущее предложение.
    /// </summary>
    private IReadOnlyList<RestReminder> ReminderPlanForState()
    {
        if (!_settings.NotificationsEnabled)
        {
            return Array.Empty<RestReminder>();
        }

        var endsAt = _workWindowEndsAt;
        var start = ReminderCounters;
        if (endsAt is null || start is null)
        {
            return Array.Empty<RestReminder>();
        }

        return ReminderPlan.PlanReminders(
            counters: start.Value.Counters,
            from: start.Value.From,
            workWindowEndsAt: endsAt.Value,
            settings: _settings,
            limit: ReminderLimit);
    }

    /// <summary>
    /// Счётчики, от которых начинается проекция напоминаний, и момент, раньше
    /// которого точек отдыха уже нет. Null — напоминать сейчас не о чем: день не
    /// идёт, стоит на паузе, завершён или отдых уже предлагается.
    /// </summary>
    private (DateTime From, RestCounters Counters)? ReminderCounters
    {
        get
        {
            switch (VisiblePhase)
            {
                case WorkDayPhase.NotStarted:
                case WorkDayPhase.Finished:
                case WorkDayPhase.Paused:
                case WorkDayPhase.RestOffered:
                    return null;
                case WorkDayPhase.Running:
                {
                    var from = _lastObservedAt;
                    if (from is null)
                    {
                        return null;
                    }

                    // Отложенное предложение вернётся в свой момент, а счётчик
                    // его вида ещё показывает старую точку — берём момент возврата.
                    var postponedAt = _postponesUsed > 0 ? _nextRestAt : null;
                    return (from.Value, new RestCounters(
                        shortAt: _offerKind == RestKind.Short && postponedAt is not null
                            ? postponedAt
                            : _nextShortRestAt,
                        longAt: _offerKind == RestKind.Long && postponedAt is not null
                            ? postponedAt
                            : _nextLongRestAt,
                        mealAt: _offerKind == RestKind.Meal && postponedAt is not null
                            ? postponedAt
                            : MealCandidateAt));
                }

                case WorkDayPhase.Resting:
                {
                    var endsAt = _restEndsAt;
                    var kind = _currentRestKind;
                    var windowEndsAt = _workWindowEndsAt;
                    if (endsAt is null || kind is null || windowEndsAt is null)
                    {
                        return null;
                    }

                    if (!(endsAt.Value < windowEndsAt.Value))
                    {
                        return null;
                    }

                    // Отдых доигрывает до планового конца: от него и продолжается ритм.
                    return (endsAt.Value, RestCounters.AfterRest(
                        counters: new RestCounters(
                            shortAt: _nextShortRestAt,
                            longAt: _nextLongRestAt,
                            mealAt: MealCandidateAt),
                        kind: kind.Value,
                        endedAt: endsAt.Value,
                        settings: _settings,
                        shortRestDuration: _restPlannedDuration ?? TimeSpan.Zero));
                }

                default:
                    return null;
            }
        }
    }

    /// <summary>
    /// Фаза, которую видит оболочка: предложенный отдых — это идущий рабочий
    /// день с активным предложением.
    /// </summary>
    private WorkDayPhase VisiblePhase =>
        _phase == WorkDayPhase.Running && _restOffered
            ? WorkDayPhase.RestOffered
            : _phase;

    private RestKind? SnapshotRestKind =>
        _phase == WorkDayPhase.Resting || _restOffered ? _currentRestKind : null;

    /// <summary>
    /// Плановая длительность предложенного или идущего отдыха. У идущего отдыха
    /// она зафиксирована при начале, поэтому смена настроек его не переписывает.
    /// </summary>
    private TimeSpan? SnapshotRestDuration
    {
        get
        {
            var kind = SnapshotRestKind;
            if (kind is null)
            {
                return null;
            }

            if (_phase == WorkDayPhase.Resting)
            {
                return _restPlannedDuration ?? RestKindProfile.RestDuration(kind.Value, _settings);
            }

            return RestKindProfile.RestDuration(kind.Value, _settings);
        }
    }

    /// <summary>
    /// Довести состояние до момента <paramref name="now"/> и вернуть момент,
    /// который движок считает текущим: не раньше последнего увиденного.
    /// </summary>
    private DateTime SyncWithClock(DateTime now)
    {
        var observed = _lastObservedAt;
        var effective = observed is not null && now < observed.Value
            ? observed.Value
            : now;

        // Первая синхронизация после восстановления освобождает ожидающее
        // предложение от штрафа за закрытое приложение.
        var restored = _closedSince is not null;
        var offerPendingAtEntry = _restOffered;
        var closedSince = _closedSince;
        _closedSince = null;
        if (closedSince is not null)
        {
            CatchUpWhileClosed(closedSince.Value, effective);
        }

        CompleteRestIfDue(effective);
        CloseAtWorkWindowEndIfDue(effective);
        OfferRestIfDue(effective);

        if (restored)
        {
            if (_restOffered)
            {
                RecreateOpenReminderIfNeeded();
                _restOfferedAt = effective;
            }
        }
        else if (offerPendingAtEntry &&
            _restOffered &&
            observed is not null &&
            effective - observed.Value > StrictGrace)
        {
            // Приложение не тикало дольше окна автостарта: отсчёт начинается
            // заново, а не срабатывает мгновенно.
            _restOfferedAt = effective;
        }

        AutoStartIfDue(effective);

        _lastObservedAt = effective;
        return effective;
    }

    /// <summary>
    /// Начать предложенный отдых автоматически, если действующий строгий режим
    /// уже дал человеку <see cref="StrictGrace"/> на ответ. Идёт тем же путём,
    /// что и «Начать»: снимает показанное напоминание, выбирает упражнения и
    /// пишет событие с причиной <see cref="RestStartCause.Strict"/>.
    /// </summary>
    private void AutoStartIfDue(DateTime now)
    {
        if (!_settings.StrictModeActive ||
            !_restOffered ||
            _phase != WorkDayPhase.Running)
        {
            return;
        }

        var offeredAt = _restOfferedAt;
        if (offeredAt is null || now < offeredAt.Value.Add(StrictGrace))
        {
            return;
        }

        DismissOfferedReminder();
        BeginRest(now, _currentRestKind!.Value, RestStartCause.Strict);
    }

    /// <summary>
    /// Заново создать объект показанного напоминания после восстановления:
    /// автостарт и ручной ответ должны снять и уведомление, которым запустили
    /// приложение. Платформа опознаёт напоминание по моменту и виду, поэтому
    /// берём их из последнего события предложения, а если события нет — из
    /// сохранённой точки. Звук в документе не хранится: берём текущую настройку.
    /// </summary>
    private void RecreateOpenReminderIfNeeded()
    {
        if (_openReminder is not null)
        {
            return;
        }

        var at = _nextRestAt;
        var kind = _currentRestKind;
        TimeSpan? duration = null;
        var offer = WorkDayEvent.FindLatestRestOffered(_events);
        if (offer is not null)
        {
            at = offer.Value.Event.At;
            kind = offer.Value.Event.RestKind ?? kind;
            duration = offer.Value.Event.PlannedDuration;
        }

        if (at is null || kind is null)
        {
            return;
        }

        _openReminder = new RestReminder(
            at: at.Value,
            kind: kind.Value,
            duration: duration ?? RestKindProfile.RestDuration(kind.Value, _settings),
            playSound: _settings.SoundEnabled);
    }

    /// <summary>
    /// Разобрать время, прошедшее при закрытом приложении, по порядку: идущий
    /// отдых доигрывает до своего конца, каждая прошедшая точка отдыха становится
    /// пропуском, конец рабочего окна закрывает день.
    /// </summary>
    /// <remarks>
    /// Пропуски не создают долга: после разбора пользователю достаётся ровно
    /// один текущий отдых, а не очередь из пропущенных.
    /// </remarks>
    private void CatchUpWhileClosed(DateTime closedSince, DateTime now)
    {
        if (!(now > closedSince))
        {
            return;
        }

        var missedRests = false;
        RestKind? repeatingKind = null;
        while (true)
        {
            var restEndsAt = _restEndsAt;
            if (_phase == WorkDayPhase.Resting &&
                restEndsAt is not null &&
                !(restEndsAt.Value > now))
            {
                EndRest(restEndsAt.Value, RestFinishReason.Natural);
                continue;
            }

            var offerAt = _phase == WorkDayPhase.Running && !_restOffered
                ? NextRestAtWithinWindow
                : null;
            var offerKind = _offerKind;
            if (offerAt is not null && offerKind is not null && !(offerAt.Value > now))
            {
                // Отложенное предложение возвращается как есть: отдых не пропущен,
                // просто приложение было закрыто в его момент. Счётчик отложений
                // остаётся израсходованным, иначе лимит обходился бы перезапуском.
                if (_postponesUsed > 0)
                {
                    break;
                }

                SkipAt(offerAt.Value, offerKind.Value);
                missedRests = true;
                if (offerKind != RestKind.Meal)
                {
                    repeatingKind = offerKind;
                }

                continue;
            }

            var endsAt = _workWindowEndsAt;
            var windowDue =
                endsAt is not null &&
                !(endsAt.Value > now) &&
                (_phase == WorkDayPhase.Running || _phase == WorkDayPhase.Paused);
            if (windowDue)
            {
                CloseAtWorkWindowEndIfDue(now);
                continue;
            }

            break;
        }

        if (missedRests)
        {
            // Пропущенный обед не переносится: если за закрытие пропущено только
            // его, текущим отдыхом становится короткий.
            OfferAfterClosedInterval(now, repeatingKind ?? RestKind.Short);
        }
    }

    /// <summary>
    /// Показать единственный текущий отдых после пропусков, накопившихся за время
    /// закрытия. Очереди нет: предложение одно, и оно сразу на экране.
    /// </summary>
    private void OfferAfterClosedInterval(DateTime now, RestKind kind)
    {
        if (_phase != WorkDayPhase.Running || _restOffered)
        {
            return;
        }

        var endsAt = _workWindowEndsAt;
        if (endsAt is null || !(now < endsAt.Value))
        {
            return;
        }

        _restOffered = true;
        _currentRestKind = kind;
        _restOfferedAt = now;
        _openReminder = RestReminder.Planned(now, kind, _settings);
        _events.Add(WorkDayEvent.RestOffered(
            now,
            kind,
            plannedDuration: RestKindProfile.RestDuration(kind, _settings)));
    }

    /// <summary>Отдых заканчивается сам: новый интервал работы начинается с его конца.</summary>
    private void CompleteRestIfDue(DateTime now)
    {
        var endsAt = _restEndsAt;
        if (_phase != WorkDayPhase.Resting ||
            endsAt is null ||
            now < endsAt.Value)
        {
            return;
        }

        EndRest(endsAt.Value, RestFinishReason.Natural);
    }

    /// <summary>
    /// Закончить идущий отдых в момент <paramref name="endedAt"/>. За концом
    /// рабочего окна работа уже не начинается: день закрывается по концу окна.
    /// </summary>
    private void EndRest(DateTime endedAt, RestFinishReason reason)
    {
        var kind = _currentRestKind!.Value;
        var actualDuration = endedAt - (_restStartedAt ?? endedAt);
        var restFinished = RestFinishedEvent(endedAt, reason);
        RewindExerciseCursor(endedAt);
        ClearRest();
        _lastRestFinished = restFinished;

        // Ритм продолжается от конца отдыха по общим правилам вида отдыха: для
        // короткого отдыха счётчик длинного сдвигается на фактическую длительность,
        // даже если отдых закончили досрочно.
        var counters = RestCounters.AfterRest(
            counters: new RestCounters(
                shortAt: _nextShortRestAt,
                longAt: _nextLongRestAt,
                mealAt: MealCandidateAt),
            kind: kind,
            endedAt: endedAt,
            settings: _settings,
            shortRestDuration: actualDuration);
        _nextShortRestAt = counters.ShortAt;
        _nextLongRestAt = counters.LongAt;

        var windowEndsAt = _workWindowEndsAt;
        if (windowEndsAt is not null && !(endedAt < windowEndsAt.Value))
        {
            _phase = WorkDayPhase.Finished;
            _finishedAt = windowEndsAt.Value;
            ClearSchedule();
            _workIntervalStartedAt = null;
            _postponesUsed = 0;
            _pausedAt = null;
            _events.Add(WorkDayEvent.Finished(
                windowEndsAt.Value,
                WorkDayFinishReason.WorkWindowEnded));
            _events.Add(restFinished);
            return;
        }

        _phase = WorkDayPhase.Running;
        _runningSince = endedAt;
        ScheduleNextOffer();
        _workIntervalStartedAt = endedAt;
        _postponesUsed = 0;
        _events.Add(restFinished);
    }

    private WorkDayEvent RestFinishedEvent(DateTime endedAt, RestFinishReason reason)
    {
        var kind = _currentRestKind ?? RestKind.Short;
        return WorkDayEvent.RestFinished(
            endedAt,
            kind,
            restFinishReason: reason,
            plannedDuration: _restPlannedDuration ?? RestKindProfile.RestDuration(kind, _settings),
            actualDuration: endedAt - (_restStartedAt ?? endedAt));
    }

    private void ClearRest()
    {
        _restEndsAt = null;
        _restStartedAt = null;
        _restPlannedDuration = null;
        _restExercises = Array.Empty<Exercise>();
        _restExerciseStartIndex = null;
        _currentRestKind = null;
    }

    /// <summary>Убрать все запланированные отдыхи: день завершён.</summary>
    private void ClearSchedule()
    {
        _nextShortRestAt = null;
        _nextLongRestAt = null;
        _nextMealAt = null;
        _nextRestAt = null;
        _offerKind = null;
        _restOffered = false;
        _restOfferedAt = null;
        _openReminder = null;
    }

    private void CloseAtWorkWindowEndIfDue(DateTime now)
    {
        var endsAt = _workWindowEndsAt;
        if (endsAt is null || now < endsAt.Value)
        {
            return;
        }

        if (_phase != WorkDayPhase.Running && _phase != WorkDayPhase.Paused)
        {
            return;
        }

        DismissOfferedReminder();
        if (_phase == WorkDayPhase.Running)
        {
            _runningSince = null;
        }

        _phase = WorkDayPhase.Finished;
        _finishedAt = endsAt.Value;
        ClearSchedule();
        _workIntervalStartedAt = null;
        _pausedAt = null;
        _postponesUsed = 0;
        _events.Add(WorkDayEvent.Finished(
            endsAt.Value,
            WorkDayFinishReason.WorkWindowEnded));
    }

    /// <summary>
    /// Предложить отдых, момент которого наступил. Когда счётчики совпадают или
    /// длинный наступил раньше, предлагается длинный: отдыхи не идут очередью.
    /// </summary>
    private void OfferRestIfDue(DateTime now)
    {
        if (_phase != WorkDayPhase.Running || _restOffered)
        {
            return;
        }

        var next = NextRestAtWithinWindow;
        var kind = _offerKind;
        if (next is null || kind is null || now < next.Value)
        {
            return;
        }

        _restOffered = true;
        _currentRestKind = kind;
        // Отсчёт автостарта привязан к наблюдению, а не к плановой точке: если
        // тик опоздал, человек всё равно получает свои 15 секунд.
        _restOfferedAt = now;
        _openReminder = RestReminder.Planned(next.Value, kind.Value, _settings);
        _events.Add(WorkDayEvent.RestOffered(
            next.Value,
            kind.Value,
            plannedDuration: RestKindProfile.RestDuration(kind.Value, _settings)));
    }

    /// <summary>
    /// Запланировать ближайшее предложение отдыха по двум счётчикам и обеду.
    /// При совпадении моментов обед важнее повторяющегося отдыха, а длинный
    /// отдых — важнее короткого: обед не теряется, а отдыхи не идут очередью.
    /// </summary>
    private void ScheduleNextOffer()
    {
        var point = RestCounters.Nearest(new RestCounters(
            shortAt: _nextShortRestAt,
            longAt: _nextLongRestAt,
            mealAt: MealCandidateAt));
        _nextRestAt = point?.At;
        _offerKind = point?.Kind;
    }

    /// <summary>
    /// Момент обеда, если он ещё не состоялся в этом рабочем дне. Попадание за
    /// конец окна отсекает <see cref="NextRestAtWithinWindow"/>.
    /// </summary>
    private DateTime? MealCandidateAt => _mealTaken ? null : _nextMealAt;

    /// <summary>
    /// Момент обеда в начале рабочего дня. Обед предлагается только в своё
    /// время: если к старту дня оно уже прошло, автоматического предложения не
    /// будет — начать обед можно вручную. Обед ровно на конце рабочего окна или
    /// позже не предлагается.
    /// </summary>
    private DateTime? InitialMealAt(DateTime now)
    {
        var scheduled = new DateTime(
            now.Year,
            now.Month,
            now.Day,
            _settings.MealStart.Hour,
            _settings.MealStart.Minute,
            0,
            DateTimeKind.Unspecified);
        if (scheduled < now || !(scheduled < Window.EndOn(now)))
        {
            return null;
        }

        return scheduled;
    }

    /// <summary>
    /// Момент следующего отдыха, только если он ещё может наступить внутри
    /// рабочего окна: отдых за концом окна не предлагается. Пока отдых предложен
    /// или идёт, следующего момента ещё нет.
    /// </summary>
    private DateTime? NextRestAtWithinWindow
    {
        get
        {
            if (_restOffered)
            {
                return null;
            }

            var next = _nextRestAt;
            var endsAt = _workWindowEndsAt;
            if (next is null || endsAt is null || !(next.Value < endsAt.Value))
            {
                return null;
            }

            return next;
        }
    }

    private TimeSpan? UntilNextRest(DateTime now)
    {
        if (_restOffered)
        {
            return TimeSpan.Zero;
        }

        if (_phase != WorkDayPhase.Running && _phase != WorkDayPhase.Paused)
        {
            return null;
        }

        var next = NextRestAtWithinWindow;
        if (next is null)
        {
            return null;
        }

        var reference = _phase == WorkDayPhase.Paused ? _pausedAt!.Value : now;
        var remaining = next.Value - reference;
        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }

    /// <summary>
    /// Остаток до автостарта: заполнен только видимым предложением при
    /// действующем строгом режиме. На паузе отсчёт приостановлен, поэтому null.
    /// Никогда не отрицателен.
    /// </summary>
    private TimeSpan? UntilAutoStart(DateTime now)
    {
        if (VisiblePhase != WorkDayPhase.RestOffered ||
            !_settings.StrictModeActive)
        {
            return null;
        }

        var offeredAt = _restOfferedAt;
        if (offeredAt is null)
        {
            return null;
        }

        var remaining = offeredAt.Value.Add(StrictGrace) - now;
        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }

    private TimeSpan? RemainingRest(DateTime now)
    {
        var endsAt = _restEndsAt;
        if (_phase != WorkDayPhase.Resting || endsAt is null)
        {
            return null;
        }

        var remaining = endsAt.Value - now;
        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }

    /// <summary>
    /// Конец ротации от начала отдыха, зафиксированный при его старте. Короткий
    /// и длинный отдых ротируются целиком, обед — первые
    /// <see cref="RestKindProfile.MealRotationDuration"/>. У старого документа
    /// без плановой длительности берётся расчёт по текущим настройкам.
    /// </summary>
    private TimeSpan? RestRotationLimit
    {
        get
        {
            var kind = _currentRestKind;
            if (kind is null)
            {
                return null;
            }

            var planned = _restPlannedDuration ?? RestKindProfile.RestDuration(kind.Value, _settings);
            return RestKindProfile.RestRotationDurationForPlanned(kind.Value, planned);
        }
    }

    /// <summary>
    /// Время от <paramref name="start"/> до <paramref name="moment"/>, не
    /// отрицательное: момент раньше начала считается началом.
    /// </summary>
    private static TimeSpan ElapsedSince(DateTime start, DateTime moment)
    {
        var elapsed = moment - start;
        return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
    }

    /// <summary>
    /// Текущее упражнение ротации на момент <paramref name="now"/>, остаток до
    /// его смены и следующее упражнение плана. Считается по времени от начала
    /// отдыха, а не по тикам экрана. Последнее упражнение обрезается концом
    /// ротации. Вне отдыха и после конца ротации — null.
    /// </summary>
    private (Exercise? Current, TimeSpan? Remaining, Exercise? Next) RotationAt(DateTime now)
    {
        if (_phase != WorkDayPhase.Resting)
        {
            return default;
        }

        var startedAt = _restStartedAt;
        var rotation = RestRotationLimit;
        if (startedAt is null || rotation is null || _restExercises.Count == 0)
        {
            return default;
        }

        var elapsed = ElapsedSince(startedAt.Value, now);
        if (elapsed >= rotation.Value)
        {
            return default;
        }

        var slot = RotationSlotAt(elapsed);
        if (slot is null)
        {
            return default;
        }

        // Последнее упражнение плана может выйти за конец ротации: остаток
        // считается до её границы, а не до полной длительности упражнения.
        var end = slot.Value.End > rotation.Value ? rotation.Value : slot.Value.End;
        return (
            Current: _restExercises[slot.Value.Index],
            Remaining: end - elapsed,
            Next: slot.Value.Index + 1 < _restExercises.Count
                ? _restExercises[slot.Value.Index + 1]
                : null);
    }

    /// <summary>
    /// Слот плана ротации, в который попадает <paramref name="elapsed"/> от
    /// начала отдыха: индекс упражнения, начало и конец слота. Null —
    /// <paramref name="elapsed"/> за концом плана или план пуст.
    /// </summary>
    private (int Index, TimeSpan Start, TimeSpan End)? RotationSlotAt(TimeSpan elapsed)
    {
        var slotStart = TimeSpan.Zero;
        for (var index = 0; index < _restExercises.Count; index++)
        {
            var slotEnd = slotStart + _restExercises[index].Duration;
            if (elapsed < slotEnd)
            {
                return (index, slotStart, slotEnd);
            }

            slotStart = slotEnd;
        }

        return null;
    }

    private IReadOnlyList<WorkDayCommand> AvailableCommands(DateTime now)
    {
        switch (VisiblePhase)
        {
            case WorkDayPhase.NotStarted:
                return Window.Contains(now)
                    ? new[] { WorkDayCommand.Start }
                    : Array.Empty<WorkDayCommand>();
            case WorkDayPhase.Running:
            {
                var commands = new List<WorkDayCommand>
                {
                    WorkDayCommand.Pause,
                    WorkDayCommand.Finish,
                };
                if (CanStartMealManually)
                {
                    commands.Add(WorkDayCommand.StartMeal);
                }

                return commands;
            }

            case WorkDayPhase.RestOffered:
            {
                var commands = new List<WorkDayCommand>
                {
                    WorkDayCommand.StartRest,
                    WorkDayCommand.SkipRest,
                };
                if (_postponesUsed < MaxPostponements)
                {
                    commands.Add(WorkDayCommand.PostponeRest);
                }

                commands.Add(WorkDayCommand.Pause);
                commands.Add(WorkDayCommand.Finish);
                if (CanStartMealManually)
                {
                    commands.Add(WorkDayCommand.StartMeal);
                }

                return commands;
            }

            case WorkDayPhase.Paused:
                return new[] { WorkDayCommand.Resume, WorkDayCommand.Finish };
            case WorkDayPhase.Resting:
                return new[] { WorkDayCommand.FinishRest, WorkDayCommand.Finish };
            case WorkDayPhase.Finished:
                return Window.Contains(now)
                    ? new[] { WorkDayCommand.Start }
                    : Array.Empty<WorkDayCommand>();
            default:
                throw new InvalidOperationException($"unknown phase: {VisiblePhase}");
        }
    }

    /// <summary>
    /// Обед ещё можно начать вручную: он не состоялся и сейчас не предложен сам
    /// (предложенный обед начинается командой «начать отдых»).
    /// </summary>
    private bool CanStartMealManually =>
        !_mealTaken && _currentRestKind != RestKind.Meal;

    /// <summary>
    /// Построить план ротации для отдыха вида <paramref name="kind"/>:
    /// упражнения идут подряд по каталогу от курсора, пока не покроют
    /// <see cref="RestKindProfile.RestRotationDuration"/>. План фиксируется на
    /// момент начала отдыха, а курсор круга переходит за него, поэтому следующий
    /// отдых не начинается с уже показанного.
    /// </summary>
    private IReadOnlyList<Exercise> PlanRotationFor(RestKind kind)
    {
        _restExerciseStartIndex = _nextExerciseIndex;
        var plan = ExercisePicker.PlanExercises(
            catalog: Catalog,
            startIndex: _nextExerciseIndex,
            duration: RestKindProfile.RestRotationDuration(kind, _settings));
        _nextExerciseIndex = plan.NextIndex;
        return plan.Exercises;
    }

    /// <summary>
    /// Перемотать курсор круга на первое непоказанное упражнение плана.
    /// </summary>
    /// <remarks>
    /// <paramref name="endedAt"/> — момент конца отдыха. Считается, сколько
    /// упражнений плана реально началось с <see cref="_restStartedAt"/>; следующее
    /// за последним начавшимся — первое непоказанное. При естественном конце это
    /// весь план, при досрочном — только показанная часть: один короткий отдых
    /// не съедает десятки непоказанных упражнений. Старый документ без
    /// <see cref="_restExerciseStartIndex"/> курсор не перематывает: сохранённое
    /// значение остаётся как есть.
    /// </remarks>
    private void RewindExerciseCursor(DateTime endedAt)
    {
        var startIndex = _restExerciseStartIndex;
        var startedAt = _restStartedAt;
        if (startIndex is null || startedAt is null || Catalog.Count == 0)
        {
            return;
        }

        var elapsed = ElapsedSince(startedAt.Value, endedAt);
        // Началось столько упражнений, сколько слотов начинается раньше elapsed.
        // Упражнение, чей слот начинается ровно в момент конца, человеку уже не
        // показывалось: оно остаётся первым непоказанным. За концом плана начались
        // все упражнения.
        var slot = RotationSlotAt(elapsed);
        var startedCount = slot is null
            ? _restExercises.Count
            : elapsed > slot.Value.Start
                ? slot.Value.Index + 1
                : slot.Value.Index;
        _nextExerciseIndex = (startIndex.Value + startedCount) % Catalog.Count;
    }

    private TimeSpan RemainingInWorkWindow(DateTime now)
    {
        var endsAt = _phase switch
        {
            WorkDayPhase.Running or WorkDayPhase.Paused or WorkDayPhase.RestOffered
                or WorkDayPhase.Resting => _workWindowEndsAt!.Value,
            WorkDayPhase.NotStarted or WorkDayPhase.Finished => Window.EndOn(now),
            _ => throw new InvalidOperationException($"unknown phase: {_phase}"),
        };
        var remaining = endsAt - now;
        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }
}
