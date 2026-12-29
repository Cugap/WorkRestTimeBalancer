using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Formatting;

/// <summary>
/// Имена значений ядра латиницей в стиле Dart: они используются в ключах
/// элементов интерфейса (`phase-restOffered`, `command-startRest`) и в строках
/// диагностики, чтобы разметка и журнал совпадали с Flutter-версией. Имена
/// фаз, отдыхов, категорий упражнений и событий берутся из
/// <see cref="WireNames"/> — единого источника для формата документа и UI.
/// </summary>
public static class KeyNames
{
    public static string Name(WorkDayPhase phase) => WireNames.Name(phase);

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

    public static string Name(RestKind kind) => WireNames.Name(kind);

    public static string Name(ExerciseCategory category) => WireNames.Name(category);

    public static string Name(WorkDayEventType type) => WireNames.Name(type);
}
