using System.Globalization;

namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Имена значений перечислений в формате документа Dart-версии (формат
/// <c>formatVersion: 1</c>) и в диагностических строках.
/// </summary>
internal static class WireNames
{
    public static string Name(WorkDayPhase value) => value switch
    {
        WorkDayPhase.NotStarted => "notStarted",
        WorkDayPhase.Running => "running",
        WorkDayPhase.Paused => "paused",
        WorkDayPhase.RestOffered => "restOffered",
        WorkDayPhase.Resting => "resting",
        WorkDayPhase.Finished => "finished",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string Name(RestKind value) => value switch
    {
        RestKind.Short => "short",
        RestKind.Long => "long",
        RestKind.Meal => "meal",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string Name(WorkDayEventType value) => value switch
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
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string Name(WorkDayFinishReason value) => value switch
    {
        WorkDayFinishReason.Manual => "manual",
        WorkDayFinishReason.WorkWindowEnded => "workWindowEnded",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string Name(RestFinishReason value) => value switch
    {
        RestFinishReason.Natural => "natural",
        RestFinishReason.Early => "early",
        RestFinishReason.WorkDayEnded => "workDayEnded",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string Name(RestStartCause value) => value switch
    {
        RestStartCause.Manual => "manual",
        RestStartCause.Strict => "strict",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string Name(ExerciseCategory value) => value switch
    {
        ExerciseCategory.Eyes => "eyes",
        ExerciseCategory.Hands => "hands",
        ExerciseCategory.Body => "body",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    /// <summary>Момент в формате <c>DateTime.toIso8601String()</c> локального времени Dart.</summary>
    public static string FormatMoment(DateTime value) =>
        value.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture);
}
