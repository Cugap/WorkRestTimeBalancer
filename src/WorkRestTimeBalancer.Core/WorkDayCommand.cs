namespace WorkRestTimeBalancer.Core;

/// <summary>Фаза рабочего дня.</summary>
public enum WorkDayPhase
{
    /// <summary>Рабочий день ещё не начат.</summary>
    NotStarted,

    /// <summary>Рабочий день идёт и счёт рабочего времени тикает.</summary>
    Running,

    /// <summary>Рабочий день на паузе: счёт рабочего времени заморожен.</summary>
    Paused,

    /// <summary>Приложение предлагает отдых; время работы при этом продолжает идти.</summary>
    RestOffered,

    /// <summary>Отдых идёт: время работы замерло, идёт таймер отдыха.</summary>
    Resting,

    /// <summary>Рабочий день завершён — вручную или по концу рабочего окна.</summary>
    Finished,
}

/// <summary>Действия, доступные в текущей фазе.</summary>
public enum WorkDayCommand
{
    Start,
    Pause,
    Resume,
    Finish,
    StartRest,
    FinishRest,
    SkipRest,
    PostponeRest,

    /// <summary>Начать обед вручную в любой момент идущего рабочего дня.</summary>
    StartMeal,
}

/// <summary>Почему команда отклонена. Состояние при отказе не меняется.</summary>
public enum RejectionReason
{
    WorkDayNotStarted,
    WorkDayAlreadyInProgress,
    WorkDayAlreadyPaused,
    WorkDayNotPaused,
    WorkDayAlreadyFinished,
    OutsideWorkWindow,

    /// <summary>Отдых сейчас не предложен, поэтому его нельзя начать или пропустить.</summary>
    RestNotOffered,

    /// <summary>Отдых уже идёт, поэтому команда работы с ритмом недоступна.</summary>
    RestInProgress,

    /// <summary>
    /// Отложений в этой цепочке предложений больше нет: отдых можно только
    /// начать или пропустить.
    /// </summary>
    PostponeLimitReached,

    /// <summary>Отдых сейчас не идёт, поэтому его нельзя завершить досрочно.</summary>
    RestNotInProgress,

    /// <summary>Обед в этом рабочем дне уже состоялся, поэтому повторно не начинается.</summary>
    MealAlreadyTaken,

    /// <summary>Настройки: начало рабочего окна должно быть раньше конца в пределах суток.</summary>
    WorkWindowStartNotBeforeEnd,

    /// <summary>Настройки: интервал короткого отдыха должен быть 20–30 минут.</summary>
    ShortRestIntervalOutOfRange,

    /// <summary>Настройки: длительность короткого отдыха должна быть от 20 секунд до 5 минут.</summary>
    ShortRestDurationOutOfRange,

    /// <summary>Настройки: интервал длинного отдыха должен быть 1–2 часа.</summary>
    LongRestIntervalOutOfRange,

    /// <summary>Настройки: длительность длинного отдыха должна быть 5–15 минут.</summary>
    LongRestDurationOutOfRange,

    /// <summary>Настройки: длительность обеда должна быть больше нуля.</summary>
    MealDurationNotPositive,

    /// <summary>Настройки: обед должен целиком помещаться в рабочее окно.</summary>
    MealNotInsideWorkWindow,
}

/// <summary>Результат команды рабочего дня.</summary>
public abstract record WorkDayCommandResult;

public sealed record WorkDayCommandAccepted : WorkDayCommandResult;

public sealed record WorkDayCommandRejected(RejectionReason Reason) : WorkDayCommandResult;
