namespace WorkRestTimeBalancer.Core;

/// <summary>Снимок рабочего дня: всё, что экран показывает, не вычисляя ничего сам.</summary>
public sealed class WorkDaySnapshot
{
    public WorkDaySnapshot(
        WorkDayPhase phase,
        IReadOnlyList<WorkDayCommand> availableCommands,
        RhythmSettings settings,
        TimeSpan remainingInWorkWindow,
        int remainingPostponements,
        IReadOnlyList<WorkDayEvent> events,
        IReadOnlyList<Exercise>? exercises = null,
        Exercise? currentExercise = null,
        TimeSpan? remainingExercise = null,
        Exercise? nextExercise = null,
        DateTime? startedAt = null,
        DateTime? finishedAt = null,
        DateTime? workWindowEndsAt = null,
        DateTime? workIntervalStartedAt = null,
        RestKind? restKind = null,
        TimeSpan? restDuration = null,
        DateTime? nextRestAt = null,
        TimeSpan? untilNextRest = null,
        TimeSpan? untilAutoStart = null,
        TimeSpan? remainingRest = null,
        WorkDayEvent? lastRestFinished = null)
    {
        ArgumentNullException.ThrowIfNull(availableCommands);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(events);
        Phase = phase;
        AvailableCommands = Freeze(availableCommands);
        Settings = settings;
        RemainingInWorkWindow = remainingInWorkWindow;
        RemainingPostponements = remainingPostponements;
        Events = Freeze(events);
        Exercises = Freeze(exercises);
        CurrentExercise = currentExercise;
        RemainingExercise = remainingExercise;
        NextExercise = nextExercise;
        StartedAt = startedAt;
        FinishedAt = finishedAt;
        WorkWindowEndsAt = workWindowEndsAt;
        WorkIntervalStartedAt = workIntervalStartedAt;
        RestKind = restKind;
        RestDuration = restDuration;
        NextRestAt = nextRestAt;
        UntilNextRest = untilNextRest;
        UntilAutoStart = untilAutoStart;
        RemainingRest = remainingRest;
        LastRestFinished = lastRestFinished;
    }

    public WorkDayPhase Phase { get; }

    /// <summary>Действия, которые ядро сейчас примет; экран не решает это сам.</summary>
    public IReadOnlyList<WorkDayCommand> AvailableCommands { get; }

    /// <summary>
    /// Действующие настройки ритма и рабочего окна. Экран показывает их как есть
    /// и отправляет изменённые обратно в движок.
    /// </summary>
    public RhythmSettings Settings { get; }

    /// <summary>Сколько осталось до конца рабочего окна; никогда не отрицательно.</summary>
    public TimeSpan RemainingInWorkWindow { get; }

    /// <summary>Момент начала текущего рабочего дня.</summary>
    public DateTime? StartedAt { get; }

    /// <summary>Момент завершения рабочего дня.</summary>
    public DateTime? FinishedAt { get; }

    /// <summary>Конец рабочего окна текущего рабочего дня.</summary>
    public DateTime? WorkWindowEndsAt { get; }

    /// <summary>
    /// Начало текущего интервала работы: момент старта дня, конца отдыха или
    /// пропуска. На паузе не меняется, во время отдыха отсутствует.
    /// </summary>
    public DateTime? WorkIntervalStartedAt { get; }

    /// <summary>Вид идущего или предложенного отдыха; null, если отдыха нет.</summary>
    public RestKind? RestKind { get; }

    /// <summary>
    /// Плановая длительность идущего или предложенного отдыха; null, если
    /// отдыха нет. Экран показывает её в предложении, не вычисляя сам.
    /// </summary>
    public TimeSpan? RestDuration { get; }

    /// <summary>
    /// Момент следующего отдыха по часам; null, если следующий отдых ещё не
    /// запланирован (отдых предложен или идёт) или не наступит в этом рабочем
    /// дне. На паузе момент не сдвигается — сдвиг происходит при возобновлении.
    /// </summary>
    public DateTime? NextRestAt { get; }

    /// <summary>
    /// Сколько осталось до следующего отдыха по счётчику ритма; на паузе
    /// замирает, у предложенного отдыха равен нулю. Null, если отдых не
    /// запланирован или уже идёт. Никогда не отрицательно.
    /// </summary>
    public TimeSpan? UntilNextRest { get; }

    /// <summary>
    /// Сколько осталось до автоматического начала предложенного отдыха.
    /// Заполнено только видимым предложением при действующем строгом режиме;
    /// на паузе и вне предложения — null. Никогда не отрицательно.
    /// </summary>
    public TimeSpan? UntilAutoStart { get; }

    /// <summary>
    /// Сколько осталось от идущего отдыха; null, если отдых не идёт.
    /// Никогда не отрицательно.
    /// </summary>
    public TimeSpan? RemainingRest { get; }

    /// <summary>
    /// Сколько отложений ещё доступно для текущего предложения отдыха. Лимит
    /// один на цепочку предложений: сбрасывается, когда отдых начался,
    /// пропущен или завершён. Вне предложения равен полному лимиту.
    /// </summary>
    public int RemainingPostponements { get; }

    /// <summary>
    /// Полный план ротации текущего отдыха: короткий и длинный отдых
    /// ротируются весь отдых, обед — первые 5 минут (или весь обед, если он
    /// короче). Вне отдыха список пуст.
    /// </summary>
    public IReadOnlyList<Exercise> Exercises { get; }

    /// <summary>
    /// Упражнение, которое ротация показывает сейчас: слот плана, в который
    /// попадает время, прошедшее от начала отдыха до момента снимка. Null вне
    /// отдыха и после конца ротации.
    /// </summary>
    public Exercise? CurrentExercise { get; }

    /// <summary>
    /// Сколько осталось текущему упражнению до смены; null, когда текущего
    /// упражнения нет. Никогда не отрицательно.
    /// </summary>
    public TimeSpan? RemainingExercise { get; }

    /// <summary>
    /// Следующее упражнение плана после <see cref="CurrentExercise"/>; null,
    /// если текущее последнее или ротации нет.
    /// </summary>
    public Exercise? NextExercise { get; }

    /// <summary>
    /// Событие о завершении последнего отдыха текущего рабочего дня с причиной
    /// и плановой/фактической длительностью; null, пока отдых не завершался.
    /// </summary>
    public WorkDayEvent? LastRestFinished { get; }

    /// <summary>Журнал событий рабочего дня.</summary>
    public IReadOnlyList<WorkDayEvent> Events { get; }

    /// <summary>
    /// Последнее событие предложения отдыха и его индекс в журнале; null —
    /// предложений не было.
    /// </summary>
    public (int Index, WorkDayEvent Event)? LatestRestOffered =>
        WorkDayEvent.FindLatestRestOffered(Events);

    private static IReadOnlyList<T> Freeze<T>(IEnumerable<T>? items) =>
        items is null ? Array.Empty<T>() : Array.AsReadOnly(items.ToArray());
}
