using System.Text;

namespace WorkRestTimeBalancer.Core;

/// <summary>Что произошло с рабочим днём. Журнал нужен для будущей статистики.</summary>
public enum WorkDayEventType
{
    WorkDayStarted,
    WorkDayPaused,
    WorkDayResumed,
    WorkDayFinished,
    RestOffered,
    RestStarted,
    RestSkipped,
    RestPostponed,
    RestFinished,
    SettingsChanged,

    /// <summary>Настройки и журнал сохранены в файл переноса.</summary>
    DataExported,

    /// <summary>Настройки и журнал заменены документом из файла переноса.</summary>
    DataImported,
}

/// <summary>Причина завершения рабочего дня.</summary>
public enum WorkDayFinishReason
{
    Manual,
    WorkWindowEnded,
}

/// <summary>Причина завершения отдыха.</summary>
public enum RestFinishReason
{
    /// <summary>Отдых доиграл до конца.</summary>
    Natural,

    /// <summary>Отдых завершён досрочно.</summary>
    Early,

    /// <summary>Отдых прерван завершением рабочего дня.</summary>
    WorkDayEnded,
}

/// <summary>Причина начала отдыха.</summary>
public enum RestStartCause
{
    /// <summary>Отдых начал человек: кнопкой в предложении или ручным обедом.</summary>
    Manual,

    /// <summary>Отдых начался сам по правилу строгого режима.</summary>
    Strict,
}

/// <summary>Событие журнала рабочего дня.</summary>
public sealed record WorkDayEvent
{
    private WorkDayEvent(
        WorkDayEventType type,
        DateTime at,
        WorkDayFinishReason? finishReason = null,
        RestKind? restKind = null,
        RestFinishReason? restFinishReason = null,
        RestStartCause? restStartCause = null,
        TimeSpan? plannedDuration = null,
        TimeSpan? actualDuration = null)
    {
        Type = type;
        At = at;
        FinishReason = finishReason;
        RestKind = restKind;
        RestFinishReason = restFinishReason;
        RestStartCause = restStartCause;
        PlannedDuration = plannedDuration;
        ActualDuration = actualDuration;
    }

    public WorkDayEventType Type { get; }

    public DateTime At { get; }

    public WorkDayFinishReason? FinishReason { get; }

    /// <summary>Вид отдыха для событий отдыха; null для событий рабочего дня.</summary>
    public RestKind? RestKind { get; }

    /// <summary>Причина завершения отдыха; null для событий, которые отдых не завершают.</summary>
    public RestFinishReason? RestFinishReason { get; }

    /// <summary>Причина начала отдыха; null для событий, которые отдых не начинают.</summary>
    public RestStartCause? RestStartCause { get; }

    /// <summary>Запланированная длительность отдыха; null для событий без длительности.</summary>
    public TimeSpan? PlannedDuration { get; }

    /// <summary>Фактическая длительность отдыха; null для событий без длительности.</summary>
    public TimeSpan? ActualDuration { get; }

    public static WorkDayEvent Started(DateTime at) =>
        new(WorkDayEventType.WorkDayStarted, at);

    public static WorkDayEvent Paused(DateTime at) =>
        new(WorkDayEventType.WorkDayPaused, at);

    public static WorkDayEvent Resumed(DateTime at) =>
        new(WorkDayEventType.WorkDayResumed, at);

    public static WorkDayEvent Finished(DateTime at, WorkDayFinishReason finishReason) =>
        new(WorkDayEventType.WorkDayFinished, at, finishReason: finishReason);

    public static WorkDayEvent RestOffered(
        DateTime at,
        RestKind restKind,
        TimeSpan? plannedDuration = null) =>
        new(
            WorkDayEventType.RestOffered,
            at,
            restKind: restKind,
            plannedDuration: plannedDuration);

    public static WorkDayEvent RestStarted(
        DateTime at,
        RestKind restKind,
        TimeSpan? plannedDuration = null,
        RestStartCause restStartCause = global::WorkRestTimeBalancer.Core.RestStartCause.Manual) =>
        new(
            WorkDayEventType.RestStarted,
            at,
            restKind: restKind,
            restStartCause: restStartCause,
            plannedDuration: plannedDuration);

    public static WorkDayEvent RestSkipped(
        DateTime at,
        RestKind restKind,
        TimeSpan? plannedDuration = null) =>
        new(
            WorkDayEventType.RestSkipped,
            at,
            restKind: restKind,
            plannedDuration: plannedDuration);

    public static WorkDayEvent RestPostponed(
        DateTime at,
        RestKind restKind,
        TimeSpan? plannedDuration = null) =>
        new(
            WorkDayEventType.RestPostponed,
            at,
            restKind: restKind,
            plannedDuration: plannedDuration);

    public static WorkDayEvent RestFinished(
        DateTime at,
        RestKind restKind,
        RestFinishReason restFinishReason = global::WorkRestTimeBalancer.Core.RestFinishReason.Natural,
        TimeSpan? plannedDuration = null,
        TimeSpan? actualDuration = null) =>
        new(
            WorkDayEventType.RestFinished,
            at,
            restKind: restKind,
            restFinishReason: restFinishReason,
            plannedDuration: plannedDuration,
            actualDuration: actualDuration);

    public static WorkDayEvent SettingsChanged(DateTime at) =>
        new(WorkDayEventType.SettingsChanged, at);

    public static WorkDayEvent DataExported(DateTime at) =>
        new(WorkDayEventType.DataExported, at);

    public static WorkDayEvent DataImported(DateTime at) =>
        new(WorkDayEventType.DataImported, at);

    /// <summary>
    /// Последнее предложение отдыха в журнале и его индекс; null — предложений
    /// нет.
    /// </summary>
    public static (int Index, WorkDayEvent Event)? FindLatestRestOffered(
        IReadOnlyList<WorkDayEvent> events)
    {
        for (var index = events.Count - 1; index >= 0; index--)
        {
            if (events[index].Type == WorkDayEventType.RestOffered)
            {
                return (index, events[index]);
            }
        }

        return null;
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        text.Append($"WorkDayEvent(WorkDayEventType.{WireNames.Name(Type)} at {WireNames.FormatMoment(At)}");
        if (FinishReason is not null)
        {
            text.Append($", WorkDayFinishReason.{WireNames.Name(FinishReason.Value)}");
        }

        if (RestKind is not null)
        {
            text.Append($", RestKind.{WireNames.Name(RestKind.Value)}");
        }

        if (RestFinishReason is not null)
        {
            text.Append($", RestFinishReason.{WireNames.Name(RestFinishReason.Value)}");
        }

        if (RestStartCause is not null)
        {
            text.Append($", RestStartCause.{WireNames.Name(RestStartCause.Value)}");
        }

        if (PlannedDuration is not null)
        {
            text.Append($", plan {PlannedDuration.Value}");
        }

        if (ActualDuration is not null)
        {
            text.Append($", actual {ActualDuration.Value}");
        }

        text.Append(')');
        return text.ToString();
    }
}
