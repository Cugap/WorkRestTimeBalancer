using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Formatting;

/// <summary>
/// Имена значений ядра латиницей в стиле Dart: они используются в ключах
/// элементов интерфейса (`phase-restOffered`, `command-startRest`) и в строках
/// диагностики, чтобы разметка и журнал совпадали с Flutter-версией.
/// </summary>
public static class KeyNames
{
    public static string Name(WorkDayPhase phase) => phase switch
    {
        WorkDayPhase.NotStarted => "notStarted",
        WorkDayPhase.Running => "running",
        WorkDayPhase.Paused => "paused",
        WorkDayPhase.RestOffered => "restOffered",
        WorkDayPhase.Resting => "resting",
        WorkDayPhase.Finished => "finished",
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    public static string Name(WorkDayCommand command) => command switch
    {
        WorkDayCommand.Start => "start",
        WorkDayCommand.Pause => "pause",
        WorkDayCommand.Resume => "resume",
        WorkDayCommand.Finish => "finish",
        WorkDayCommand.StartRest => "startRest",
        WorkDayCommand.FinishRest => "finishRest",
        WorkDayCommand.SkipRest => "skipRest",
        WorkDayCommand.PostponeRest => "postponeRest",
        WorkDayCommand.StartMeal => "startMeal",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    public static string Name(RestKind kind) => kind switch
    {
        RestKind.Short => "short",
        RestKind.Long => "long",
        RestKind.Meal => "meal",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Name(ExerciseCategory category) => category switch
    {
        ExerciseCategory.Eyes => "eyes",
        ExerciseCategory.Hands => "hands",
        ExerciseCategory.Body => "body",
        _ => throw new ArgumentOutOfRangeException(nameof(category)),
    };

    public static string Name(WorkDayEventType type) => type switch
    {
        WorkDayEventType.WorkDayStarted => "workDayStarted",
        WorkDayEventType.WorkDayPaused => "workDayPaused",
        WorkDayEventType.WorkDayResumed => "workDayResumed",
        WorkDayEventType.WorkDayFinished => "workDayFinished",
        WorkDayEventType.RestOffered => "restOffered",
        WorkDayEventType.RestStarted => "restStarted",
        WorkDayEventType.RestSkipped => "restSkipped",
        WorkDayEventType.RestPostponed => "restPostponed",
        WorkDayEventType.RestFinished => "restFinished",
        WorkDayEventType.SettingsChanged => "settingsChanged",
        WorkDayEventType.DataExported => "dataExported",
        WorkDayEventType.DataImported => "dataImported",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
