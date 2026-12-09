import 'rest_kind.dart';

/// Что произошло с рабочим днём. Журнал нужен для будущей статистики.
enum WorkDayEventType {
  workDayStarted,
  workDayPaused,
  workDayResumed,
  workDayFinished,
  restOffered,
  restStarted,
  restSkipped,
  restPostponed,
  restFinished,
  settingsChanged,

  /// Настройки и журнал сохранены в файл переноса.
  dataExported,

  /// Настройки и журнал заменены документом из файла переноса.
  dataImported,
}

/// Причина завершения рабочего дня.
enum WorkDayFinishReason { manual, workWindowEnded }

/// Причина завершения отдыха.
enum RestFinishReason {
  /// Отдых доиграл до конца.
  natural,

  /// Отдых завершён досрочно.
  early,

  /// Отдых прерван завершением рабочего дня.
  workDayEnded,
}

/// Причина начала отдыха.
enum RestStartCause {
  /// Отдых начал человек: кнопкой в предложении или ручным обедом.
  manual,

  /// Отдых начался сам по правилу строгого режима.
  strict,
}

final class WorkDayEvent {
  const WorkDayEvent.started(this.at)
    : type = WorkDayEventType.workDayStarted,
      finishReason = null,
      restKind = null,
      restFinishReason = null,
      restStartCause = null,
      plannedDuration = null,
      actualDuration = null;

  const WorkDayEvent.paused(this.at)
    : type = WorkDayEventType.workDayPaused,
      finishReason = null,
      restKind = null,
      restFinishReason = null,
      restStartCause = null,
      plannedDuration = null,
      actualDuration = null;

  const WorkDayEvent.resumed(this.at)
    : type = WorkDayEventType.workDayResumed,
      finishReason = null,
      restKind = null,
      restFinishReason = null,
      restStartCause = null,
      plannedDuration = null,
      actualDuration = null;

  const WorkDayEvent.finished(this.at, WorkDayFinishReason this.finishReason)
    : type = WorkDayEventType.workDayFinished,
      restKind = null,
      restFinishReason = null,
      restStartCause = null,
      plannedDuration = null,
      actualDuration = null;

  const WorkDayEvent.restOffered(
    this.at,
    RestKind this.restKind, {
    this.plannedDuration,
  }) : type = WorkDayEventType.restOffered,
       finishReason = null,
       restFinishReason = null,
       restStartCause = null,
       actualDuration = null;

  const WorkDayEvent.restStarted(
    this.at,
    RestKind this.restKind, {
    this.plannedDuration,
    this.restStartCause = RestStartCause.manual,
  }) : type = WorkDayEventType.restStarted,
       finishReason = null,
       restFinishReason = null,
       actualDuration = null;

  const WorkDayEvent.restSkipped(
    this.at,
    RestKind this.restKind, {
    this.plannedDuration,
  }) : type = WorkDayEventType.restSkipped,
       finishReason = null,
       restFinishReason = null,
       restStartCause = null,
       actualDuration = null;

  const WorkDayEvent.restPostponed(
    this.at,
    RestKind this.restKind, {
    this.plannedDuration,
  }) : type = WorkDayEventType.restPostponed,
       finishReason = null,
       restFinishReason = null,
       restStartCause = null,
       actualDuration = null;

  const WorkDayEvent.restFinished(
    this.at,
    RestKind this.restKind, {
    this.restFinishReason = RestFinishReason.natural,
    this.plannedDuration,
    this.actualDuration,
  }) : type = WorkDayEventType.restFinished,
       finishReason = null,
       restStartCause = null;

  const WorkDayEvent.settingsChanged(this.at)
    : type = WorkDayEventType.settingsChanged,
      finishReason = null,
      restKind = null,
      restFinishReason = null,
      restStartCause = null,
      plannedDuration = null,
      actualDuration = null;

  const WorkDayEvent.dataExported(this.at)
    : type = WorkDayEventType.dataExported,
      finishReason = null,
      restKind = null,
      restFinishReason = null,
      restStartCause = null,
      plannedDuration = null,
      actualDuration = null;

  const WorkDayEvent.dataImported(this.at)
    : type = WorkDayEventType.dataImported,
      finishReason = null,
      restKind = null,
      restFinishReason = null,
      restStartCause = null,
      plannedDuration = null,
      actualDuration = null;

  final WorkDayEventType type;
  final DateTime at;
  final WorkDayFinishReason? finishReason;

  /// Вид отдыха для событий отдыха; null для событий рабочего дня.
  final RestKind? restKind;

  /// Причина завершения отдыха; null для событий, которые отдых не завершают.
  final RestFinishReason? restFinishReason;

  /// Причина начала отдыха; null для событий, которые отдых не начинают.
  final RestStartCause? restStartCause;

  /// Запланированная длительность отдыха; null для событий без длительности.
  final Duration? plannedDuration;

  /// Фактическая длительность отдыха; null для событий без длительности.
  final Duration? actualDuration;

  @override
  bool operator ==(Object other) =>
      other is WorkDayEvent &&
      other.type == type &&
      other.at == at &&
      other.finishReason == finishReason &&
      other.restKind == restKind &&
      other.restFinishReason == restFinishReason &&
      other.restStartCause == restStartCause &&
      other.plannedDuration == plannedDuration &&
      other.actualDuration == actualDuration;

  @override
  int get hashCode => Object.hash(
    type,
    at,
    finishReason,
    restKind,
    restFinishReason,
    restStartCause,
    plannedDuration,
    actualDuration,
  );

  @override
  String toString() =>
      'WorkDayEvent($type at $at'
      '${finishReason == null ? '' : ', $finishReason'}'
      '${restKind == null ? '' : ', $restKind'}'
      '${restFinishReason == null ? '' : ', $restFinishReason'}'
      '${restStartCause == null ? '' : ', $restStartCause'}'
      '${plannedDuration == null ? '' : ', plan $plannedDuration'}'
      '${actualDuration == null ? '' : ', actual $actualDuration'})';
}

/// Последнее предложение отдыха в журнале и его индекс; null — предложений
/// нет.
///
/// Один запрос для ядра и оболочки: ядро восстанавливает по нему показанное
/// напоминание, а оболочка отличает одно предложение от другого, не повторяя
/// поиск по журналу.
({int index, WorkDayEvent event})? findLatestRestOffered(
  List<WorkDayEvent> events,
) {
  for (var index = events.length - 1; index >= 0; index--) {
    if (events[index].type == WorkDayEventType.restOffered) {
      return (index: index, event: events[index]);
    }
  }
  return null;
}
