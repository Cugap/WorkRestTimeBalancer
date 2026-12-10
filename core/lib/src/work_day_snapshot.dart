import 'exercise.dart';
import 'rest_kind.dart';
import 'rhythm_settings.dart';
import 'work_day_command.dart';
import 'work_day_event.dart';

/// Снимок рабочего дня: всё, что экран показывает, не вычисляя ничего сам.
final class WorkDaySnapshot {
  WorkDaySnapshot({
    required this.phase,
    required List<WorkDayCommand> availableCommands,
    required this.settings,
    required this.remainingInWorkWindow,
    required this.remainingPostponements,
    required List<WorkDayEvent> events,
    List<Exercise> exercises = const <Exercise>[],
    this.currentExercise,
    this.remainingExercise,
    this.nextExercise,
    this.startedAt,
    this.finishedAt,
    this.workWindowEndsAt,
    this.workIntervalStartedAt,
    this.restKind,
    this.restDuration,
    this.nextRestAt,
    this.untilNextRest,
    this.untilAutoStart,
    this.remainingRest,
    this.lastRestFinished,
  }) : availableCommands = List.unmodifiable(availableCommands),
       events = List.unmodifiable(events),
       exercises = List.unmodifiable(exercises);

  final WorkDayPhase phase;

  /// Действия, которые ядро сейчас примет; экран не решает это сам.
  final List<WorkDayCommand> availableCommands;

  /// Действующие настройки ритма и рабочего окна. Экран показывает их как есть
  /// и отправляет изменённые обратно в движок.
  final RhythmSettings settings;

  /// Сколько осталось до конца рабочего окна; никогда не отрицательно.
  final Duration remainingInWorkWindow;

  /// Момент начала текущего рабочего дня.
  final DateTime? startedAt;

  /// Момент завершения рабочего дня.
  final DateTime? finishedAt;

  /// Конец рабочего окна текущего рабочего дня.
  final DateTime? workWindowEndsAt;

  /// Начало текущего интервала работы: момент старта дня, конца отдыха или
  /// пропуска. На паузе не меняется, во время отдыха отсутствует.
  final DateTime? workIntervalStartedAt;

  /// Вид идущего или предложенного отдыха; null, если отдыха нет.
  final RestKind? restKind;

  /// Плановая длительность идущего или предложенного отдыха; null, если
  /// отдыха нет. Экран показывает её в предложении, не вычисляя сам.
  final Duration? restDuration;

  /// Момент следующего отдыха по часам; null, если следующий отдых ещё не
  /// запланирован (отдых предложен или идёт) или не наступит в этом рабочем
  /// дне. На паузе момент не сдвигается — сдвиг происходит при возобновлении.
  final DateTime? nextRestAt;

  /// Сколько осталось до следующего отдыха по счётчику ритма; на паузе
  /// замирает, у предложенного отдыха равен нулю. Null, если отдых не
  /// запланирован или уже идёт. Никогда не отрицательно.
  final Duration? untilNextRest;

  /// Сколько осталось до автоматического начала предложенного отдыха.
  /// Заполнено только видимым предложением при действующем строгом режиме;
  /// на паузе и вне предложения — null. Никогда не отрицательно: экран
  /// показывает по нему отсчёт, сам ничего не вычисляя.
  final Duration? untilAutoStart;

  /// Сколько осталось от идущего отдыха; null, если отдых не идёт.
  /// Никогда не отрицательно.
  final Duration? remainingRest;

  /// Сколько отложений ещё доступно для текущего предложения отдыха. Лимит
  /// один на цепочку предложений: сбрасывается, когда отдых начался,
  /// пропущен или завершён. Вне предложения равен полному лимиту.
  final int remainingPostponements;

  /// Полный план ротации текущего отдыха: короткий и длинный отдых
  /// ротируются весь отдых, обед — первые 5 минут (или весь обед, если он
  /// короче). Вне отдыха список пуст. Ротация проигрывает план по времени от
  /// начала отдыха; экран показывает по нему текущее упражнение, остаток и
  /// следующее.
  final List<Exercise> exercises;

  /// Упражнение, которое ротация показывает сейчас: слот плана, в который
  /// попадает время, прошедшее от начала отдыха до момента снимка. Null вне
  /// отдыха и после конца ротации; экран не заводит свой таймер, поэтому
  /// снимок, открытый посреди отдыха или после перезапуска, показывает
  /// правильное упражнение.
  final Exercise? currentExercise;

  /// Сколько осталось текущему упражнению ([currentExercise]) до смены; null,
  /// когда текущего упражнения нет. Никогда не отрицательно. В отличие от
  /// [remainingRest], относится к слоту плана: последнее упражнение может
  /// закончиться раньше отдыха.
  final Duration? remainingExercise;

  /// Следующее упражнение плана после [currentExercise]; null, если текущее
  /// последнее или ротации нет.
  final Exercise? nextExercise;

  /// Событие о завершении последнего отдыха текущего рабочего дня с причиной
  /// и плановой/фактической длительностью; null, пока отдых не завершался.
  final WorkDayEvent? lastRestFinished;

  /// Журнал событий рабочего дня.
  final List<WorkDayEvent> events;

  /// Последнее событие предложения отдыха и его индекс в журнале; null —
  /// предложений не было.
  ({int index, WorkDayEvent event})? get latestRestOffered =>
      findLatestRestOffered(events);
}
