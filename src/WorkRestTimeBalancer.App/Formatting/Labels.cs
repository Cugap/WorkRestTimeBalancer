using System.Globalization;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Formatting;

/// <summary>Форматирование для экранов: превращает готовые значения ядра в текст.</summary>
public static class Labels
{
    public static string FormatHoursMinutes(TimeSpan duration)
    {
        var hours = (int)(duration.Ticks / TimeSpan.TicksPerHour);
        var minutes = (int)(duration.Ticks / TimeSpan.TicksPerMinute % 60);
        if (hours == 0)
        {
            return $"{minutes} мин";
        }

        if (minutes == 0)
        {
            return $"{hours} ч";
        }

        return $"{hours} ч {minutes} мин";
    }

    public static string FormatClock(TimeSpan duration)
    {
        var totalSeconds = (long)(duration.Ticks / TimeSpan.TicksPerSecond);
        var hours = totalSeconds / 3600;
        var minutes = totalSeconds % 3600 / 60;
        var seconds = totalSeconds % 60;
        var minutesAndSeconds =
            $"{minutes.ToString("D2", CultureInfo.InvariantCulture)}:" +
            $"{seconds.ToString("D2", CultureInfo.InvariantCulture)}";
        return hours == 0
            ? minutesAndSeconds
            : $"{hours.ToString(CultureInfo.InvariantCulture)}:{minutesAndSeconds}";
    }

    public static string FormatWallClock(DateTime moment) =>
        $"{moment.Hour.ToString("D2", CultureInfo.InvariantCulture)}:" +
        $"{moment.Minute.ToString("D2", CultureInfo.InvariantCulture)}";

    public static int StrictAutoStartSeconds(TimeSpan remaining) =>
        (int)((remaining.Ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond);

    public static string StrictAutoStartText(TimeSpan remaining) =>
        $"Отдых начнётся через {StrictAutoStartSeconds(remaining)} секунд";

    public static string PhaseTitle(WorkDayPhase phase) => phase switch
    {
        WorkDayPhase.NotStarted => "Рабочий день не начат",
        WorkDayPhase.Running => "Рабочий день идёт",
        WorkDayPhase.Paused => "Рабочий день на паузе",
        WorkDayPhase.RestOffered => "Пора отдохнуть",
        WorkDayPhase.Resting => "Отдых идёт",
        WorkDayPhase.Finished => "Рабочий день завершён",
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    public static string CommandLabel(
        WorkDayCommand command,
        WorkDayPhase phase,
        RestKind? restKind = null) => command switch
    {
        WorkDayCommand.Start => phase == WorkDayPhase.Finished
            ? "Начать новый рабочий день"
            : "Начать",
        WorkDayCommand.Pause => "Пауза",
        WorkDayCommand.Resume => "Продолжить",
        WorkDayCommand.Finish => "Завершить рабочий день",
        WorkDayCommand.StartRest => restKind == RestKind.Meal ? "Начать обед" : "Начать отдых",
        WorkDayCommand.FinishRest => "Закончить сейчас",
        WorkDayCommand.SkipRest => "Пропустить",
        WorkDayCommand.PostponeRest => "Отложить на 5 минут",
        WorkDayCommand.StartMeal => "Начать обед",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    public static string RestKindLabel(RestKind kind) => kind switch
    {
        RestKind.Short => "Короткий отдых",
        RestKind.Long => "Длинный отдых",
        RestKind.Meal => "Обед",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string ExerciseCategoryLabel(ExerciseCategory category) => category switch
    {
        ExerciseCategory.Eyes => "Глаза",
        ExerciseCategory.Hands => "Руки",
        ExerciseCategory.Body => "Тело",
        _ => throw new ArgumentOutOfRangeException(nameof(category)),
    };

    public static string FormatExerciseDuration(TimeSpan duration)
    {
        var totalSeconds = (long)(duration.Ticks / TimeSpan.TicksPerSecond);
        if (totalSeconds < 60)
        {
            return $"{totalSeconds} с";
        }

        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;
        return seconds == 0
            ? $"{minutes} мин"
            : $"{minutes} мин {seconds} с";
    }

    public static string RejectionText(RejectionReason reason) => reason switch
    {
        RejectionReason.WorkDayNotStarted => "Рабочий день ещё не начат",
        RejectionReason.WorkDayAlreadyInProgress => "Рабочий день уже идёт",
        RejectionReason.WorkDayAlreadyPaused => "Рабочий день уже на паузе",
        RejectionReason.WorkDayNotPaused => "Рабочий день не на паузе",
        RejectionReason.WorkDayAlreadyFinished => "Рабочий день уже завершён",
        RejectionReason.OutsideWorkWindow => "Сейчас вне рабочего окна",
        RejectionReason.RestNotOffered => "Отдых сейчас не предложен",
        RejectionReason.RestInProgress => "Сначала дождитесь конца отдыха",
        RejectionReason.PostponeLimitReached =>
            "Отдых уже отложен дважды: можно начать или пропустить",
        RejectionReason.RestNotInProgress => "Отдых сейчас не идёт",
        RejectionReason.MealAlreadyTaken => "Обед на сегодня уже состоялся",
        RejectionReason.WorkWindowStartNotBeforeEnd or
        RejectionReason.ShortRestIntervalOutOfRange or
        RejectionReason.ShortRestDurationOutOfRange or
        RejectionReason.LongRestIntervalOutOfRange or
        RejectionReason.LongRestDurationOutOfRange or
        RejectionReason.MealDurationNotPositive or
        RejectionReason.MealNotInsideWorkWindow => SettingsValidation.ViolationText(reason),
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };
}
