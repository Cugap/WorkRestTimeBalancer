import 'dart:async';

import 'exercise.dart';
import 'exercise_catalog.dart';
import 'exercise_picker.dart';
import 'persisted_document.dart';
import 'reminder_plan.dart';
import 'rest_counters.dart';
import 'rest_kind.dart';
import 'rest_kind_profile.dart';
import 'rest_reminder.dart';
import 'rest_reminder_port.dart';
import 'rhythm_settings.dart';
import 'settings_validation.dart';
import 'work_day_command.dart';
import 'work_day_event.dart';
import 'work_day_snapshot.dart';
import 'work_window.dart';

/// Сколько ближайших точек отдыха ядро напоминает заранее по умолчанию.
const int defaultReminderLimit = 8;

/// Сколько времени человеку даётся на ответ предложением отдыха в действующем
/// строгом режиме: по истечении отдых начинается сам. Длительность не
/// настраивается.
const Duration strictGrace = Duration(seconds: 15);

/// Движок рабочего дня. Не читает системное время: каждый вызов получает момент
/// от оболочки, поэтому поведение полностью воспроизводимо в тестах.
///
/// Время внутри одного запуска обязано не убывать. Движок сам держит эту
/// границу: момент, который меньше последнего увиденного, считается тем же
/// последним моментом. Поэтому перевод системных часов назад — до или после
/// перезапуска — не отматывает ритм и не повторяет события.
final class WorkDayEngine {
  /// Настройки, переданные сюда, считаются доверенными: значения по умолчанию
  /// или восстановленные из хранилища. Диапазоны для ввода пользователя
  /// проверяет [updateSettings]; конструктор их не перепроверяет.
  WorkDayEngine({
    RhythmSettings settings = RhythmSettings.defaults,
    this.postponeDuration = const Duration(minutes: 5),
    this.maxPostponements = 2,
    this.catalog = exerciseCatalog,
    this.reminderLimit = defaultReminderLimit,
    RestReminderPort? reminders,
  }) : _settings = settings,
       _reminders = reminders;

  /// Восстановить движок из документа: настройки, журнал и, если он есть,
  /// текущий рабочий день. Состояние дня применяется как есть; отставание по
  /// времени разбирает первая синхронизация — как будто приложение было
  /// закрыто с момента [WorkDayState.lastObservedAt].
  factory WorkDayEngine.restore(
    PersistedDocument document, {
    Duration postponeDuration = const Duration(minutes: 5),
    int maxPostponements = 2,
    List<Exercise> catalog = exerciseCatalog,
    int reminderLimit = defaultReminderLimit,
    RestReminderPort? reminders,
  }) {
    final engine = WorkDayEngine(
      settings: document.settings,
      postponeDuration: postponeDuration,
      maxPostponements: maxPostponements,
      catalog: catalog,
      reminderLimit: reminderLimit,
      reminders: reminders,
    );
    engine._events.addAll(document.journal);
    final day = document.day;
    if (day != null) {
      engine._applyState(day);
    }
    return engine;
  }

  /// Действующие настройки ритма и рабочего окна.
  RhythmSettings _settings;

  /// На сколько сдвигается предложение отдыха при отложении.
  final Duration postponeDuration;

  /// Сколько отложений подряд допускается для одного предложения отдыха.
  final int maxPostponements;

  /// Набор упражнений, из которого ядро выбирает их по кругу.
  final List<Exercise> catalog;

  /// Сколько ближайших точек отдыха напоминать заранее. Небольшое окно —
  /// защитная граница: каждая смена состояния переписывает только актуальные
  /// напоминания, а раскладка не тянется на весь рабочий день. По умолчанию
  /// [defaultReminderLimit].
  final int reminderLimit;

  /// Порт напоминаний; null — ядро работает без напоминаний (тесты ядра и
  /// платформы без уведомлений).
  final RestReminderPort? _reminders;

  /// Рабочее окно из действующих настроек. Оно есть всегда: движок хранит
  /// только допустимые настройки.
  WorkWindow get _window => _settings.workWindow!;

  WorkDayPhase _phase = WorkDayPhase.notStarted;
  DateTime? _startedAt;
  DateTime? _finishedAt;
  DateTime? _runningSince;
  DateTime? _pausedAt;
  DateTime? _workWindowEndsAt;

  /// Момент следующего короткого отдыха по счётчику ритма.
  DateTime? _nextShortRestAt;

  /// Момент следующего длинного отдыха по счётчику ритма.
  DateTime? _nextLongRestAt;

  /// Момент предложения обеда в текущем рабочем дне с учётом отложений.
  DateTime? _nextMealAt;

  /// Обед в этом рабочем дне уже состоялся (начат или пропущен).
  bool _mealTaken = false;

  /// Момент ближайшего предложения отдыха: минимум из счётчиков и обеда или
  /// отложенный момент.
  DateTime? _nextRestAt;

  /// Вид отдыха, который будет предложен в [_nextRestAt]. Отложение его не
  /// меняет, поэтому отложенный длинный отдых остаётся длинным.
  RestKind? _offerKind;

  /// Вид предложенного или идущего отдыха.
  RestKind? _currentRestKind;

  bool _restOffered = false;

  /// Момент, когда движок впервые увидел текущее предложение. Живёт только в
  /// памяти: восстановление из документа начинает отсчёт заново, поэтому в
  /// [WorkDayState] его нет.
  DateTime? _restOfferedAt;

  /// Напоминание о показанном предложении — ровно то, что ушло в порт при
  /// предложении. Снимается, когда человек отвечает на отдых в приложении;
  /// хранится с длительностью и звуком на момент предложения, а не с новыми
  /// настройками.
  RestReminder? _openReminder;
  DateTime? _restEndsAt;
  DateTime? _restStartedAt;

  /// Плановая длительность идущего отдыха на момент его начала. Изменение
  /// настроек не переписывает идущий отдых.
  Duration? _restPlannedDuration;
  DateTime? _workIntervalStartedAt;
  int _postponesUsed = 0;
  List<Exercise> _restExercises = const <Exercise>[];
  WorkDayEvent? _lastRestFinished;
  int _nextExerciseIndex = 0;

  /// Курсор на первое упражнение плана идущего отдыха. При досрочном конце
  /// отдыха по нему видно, с какого упражнения начать следующий. Null — отдых
  /// не идёт или документ старый: тогда перемотка не применяется.
  int? _restExerciseStartIndex;
  final List<WorkDayEvent> _events = <WorkDayEvent>[];

  /// Последний момент, который движок уже обработал. Нижняя граница времени:
  /// всё, что раньше, считается этим моментом.
  DateTime? _lastObservedAt;

  /// Момент последнего наблюдения на сохранении: с него начинается разбор
  /// времени, прошедшего при закрытом приложении. Живёт только до первой
  /// синхронизации после восстановления.
  DateTime? _closedSince;

  /// Собрать документ из текущего состояния. Состояние дня отсутствует, пока
  /// рабочий день не начат; журнал и настройки сохраняются всегда.
  PersistedDocument document() => PersistedDocument(
    settings: _settings,
    journal: _events,
    day: _phase == WorkDayPhase.notStarted ? null : _state(),
  );

  /// Отметить в журнале, что настройки и журнал сохранены в файл переноса.
  void recordExport(DateTime now) {
    _events.add(WorkDayEvent.dataExported(_syncWithClock(now)));
  }

  /// Заменить настройки и журнал импортированным документом с момента [now].
  ///
  /// Идущий рабочий день не трогается: фаза, начало интервала работы, идущий
  /// отдых и показанное предложение остаются прежними, а новые настройки лишь
  /// применяются к расчёту следующих отдыхов. Состояние дня из документа
  /// игнорируется — переносится только то, что спецификация называет данными.
  /// Момент импорта дописывается в конец нового журнала.
  ///
  /// Настройки проверяются теми же правилами, что и ввод на экране настроек:
  /// движок хранит только допустимые значения, иначе следующий же ввод в
  /// настройках перестал бы сохраняться. Отказ ничего не меняет — ни настроек,
  /// ни журнала, ни времени последнего наблюдения.
  WorkDayCommandResult applyImportedDocument(
    DateTime now,
    PersistedDocument imported,
  ) {
    final violation = settingsViolation(imported.settings);
    if (violation != null) {
      return WorkDayCommandRejected(violation);
    }

    now = _syncWithClock(now);

    final previous = _settings;
    _settings = imported.settings;
    _events
      ..clear()
      ..addAll(imported.journal)
      ..add(WorkDayEvent.dataImported(now));
    _lastRestFinished = _lastRestFinishedInJournal();
    _applySettingsToSchedule(now, previous);
    _applyStrictModeTransition(now, previous);
    return const WorkDayCommandAccepted();
  }

  WorkDayState _state() => WorkDayState(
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
    restExerciseStartIndex: _restExerciseStartIndex,
  );

  void _applyState(WorkDayState state) {
    _phase = state.phase;
    _startedAt = state.startedAt;
    _finishedAt = state.finishedAt;
    _runningSince = state.runningSince;
    _pausedAt = state.pausedAt;
    _workWindowEndsAt = state.workWindowEndsAt;
    _nextShortRestAt = state.nextShortRestAt;
    _nextLongRestAt = state.nextLongRestAt;
    _nextMealAt = state.nextMealAt;
    _mealTaken = state.mealTaken;
    _nextRestAt = state.nextRestAt;
    _offerKind = state.offerKind;
    _currentRestKind = state.currentRestKind;
    _restOffered = state.restOffered;
    // Показанное уведомление после перезапуска заново создаёт первая
    // синхронизация: платформа опознаёт напоминание по моменту и виду.
    _openReminder = null;
    // Момент предложения в документе не хранится: после восстановления
    // отсчёт автостарта начинается с первого наблюдения.
    _restOfferedAt = null;
    _restEndsAt = state.restEndsAt;
    _restStartedAt = state.restStartedAt;
    _restPlannedDuration = state.restPlannedDuration;
    _workIntervalStartedAt = state.workIntervalStartedAt;
    _postponesUsed = state.postponesUsed;
    _restExercises = state.restExercises;
    _nextExerciseIndex = state.nextExerciseIndex;
    _restExerciseStartIndex = state.restExerciseStartIndex;
    _lastObservedAt = state.lastObservedAt;
    _closedSince = state.lastObservedAt;
    _lastRestFinished = _lastRestFinishedInJournal();
  }

  /// Последнее завершение отдыха в журнале текущего рабочего дня: снимок
  /// восстанавливает его по журналу, а не хранит второй копией.
  WorkDayEvent? _lastRestFinishedInJournal() {
    for (final event in _events.reversed) {
      if (event.type == WorkDayEventType.restFinished) {
        return event;
      }
      if (event.type == WorkDayEventType.workDayStarted) {
        return null;
      }
    }
    return null;
  }

  /// Начать рабочий день.
  WorkDayCommandResult startWorkDay(DateTime now) =>
      _commanded(now, _startWorkDay);

  WorkDayCommandResult _startWorkDay(DateTime now) {
    if (_visiblePhase != WorkDayPhase.notStarted &&
        _visiblePhase != WorkDayPhase.finished) {
      return const WorkDayCommandRejected(
        RejectionReason.workDayAlreadyInProgress,
      );
    }
    if (!_window.contains(now)) {
      return const WorkDayCommandRejected(RejectionReason.outsideWorkWindow);
    }

    _phase = WorkDayPhase.running;
    _startedAt = now;
    _finishedAt = null;
    _runningSince = now;
    _workWindowEndsAt = _window.endOn(now);
    _nextShortRestAt = now.add(_settings.shortRestInterval);
    _nextLongRestAt = now.add(_settings.longRestInterval);
    _mealTaken = false;
    _nextMealAt = _initialMealAt(now);
    _scheduleNextOffer();
    _restOffered = false;
    _restOfferedAt = null;
    _currentRestKind = null;
    _openReminder = null;
    _restEndsAt = null;
    _restStartedAt = null;
    _restExercises = const <Exercise>[];
    _restExerciseStartIndex = null;
    _lastRestFinished = null;
    _workIntervalStartedAt = now;
    _pausedAt = null;
    _postponesUsed = 0;
    _events.add(WorkDayEvent.started(now));
    return const WorkDayCommandAccepted();
  }

  /// Начать предложенный отдых: работа замирает, идёт таймер отдыха.
  /// Упражнения выбираются по кругу один раз — на момент начала отдыха.
  WorkDayCommandResult startRest(DateTime now) => _commanded(now, _startRest);

  WorkDayCommandResult _startRest(DateTime now) {
    final rejection = _restCommandRejection;
    if (rejection != null) {
      return WorkDayCommandRejected(rejection);
    }

    _dismissOfferedReminder();
    _beginRest(now, _currentRestKind!);
    return const WorkDayCommandAccepted();
  }

  /// Начать обед вручную в любой момент идущего рабочего дня, даже раньше
  /// назначенного времени. Ручной обед считается состоявшимся: повторно в
  /// этом рабочем дне он не предлагается и не начинается.
  WorkDayCommandResult startMeal(DateTime now) => _commanded(now, _startMeal);

  WorkDayCommandResult _startMeal(DateTime now) {
    final rejection = switch (_phase) {
      WorkDayPhase.notStarted => RejectionReason.workDayNotStarted,
      WorkDayPhase.finished => RejectionReason.workDayAlreadyFinished,
      WorkDayPhase.paused => RejectionReason.workDayAlreadyPaused,
      WorkDayPhase.resting => RejectionReason.restInProgress,
      WorkDayPhase.running || WorkDayPhase.restOffered => null,
    };
    if (rejection != null) {
      return WorkDayCommandRejected(rejection);
    }
    if (_mealTaken) {
      return const WorkDayCommandRejected(RejectionReason.mealAlreadyTaken);
    }

    _dismissOfferedReminder();
    _beginRest(now, RestKind.meal);
    return const WorkDayCommandAccepted();
  }

  /// Начать отдых [kind] с момента [now]: работа замирает, идёт таймер, а
  /// упражнения выбираются один раз на весь отдых. [cause] отличает начало
  /// человеком от автостарта строгого режима.
  void _beginRest(
    DateTime now,
    RestKind kind, {
    RestStartCause cause = RestStartCause.manual,
  }) {
    _runningSince = null;
    _phase = WorkDayPhase.resting;
    _currentRestKind = kind;
    _restPlannedDuration = restDuration(kind, _settings);
    _restEndsAt = now.add(_restPlannedDuration!);
    _restStartedAt = now;
    _restExercises = _planRotationFor(kind);
    _restOffered = false;
    _restOfferedAt = null;
    _openReminder = null;
    _nextRestAt = null;
    _offerKind = null;
    _workIntervalStartedAt = null;
    _postponesUsed = 0;
    if (kind == RestKind.meal) {
      _mealTaken = true;
      _nextMealAt = null;
    }
    _events.add(
      WorkDayEvent.restStarted(
        now,
        kind,
        plannedDuration: _restPlannedDuration,
        restStartCause: cause,
      ),
    );
  }

  /// Завершить идущий отдых досрочно: новый интервал работы начинается с этого
  /// момента, и ритм продолжается от него.
  WorkDayCommandResult finishRest(DateTime now) => _commanded(now, _finishRest);

  WorkDayCommandResult _finishRest(DateTime now) {
    if (_phase != WorkDayPhase.resting) {
      return const WorkDayCommandRejected(RejectionReason.restNotInProgress);
    }

    _endRest(now, RestFinishReason.early);
    return const WorkDayCommandAccepted();
  }

  /// Пропустить предложенный отдых: новый интервал работы начинается сразу
  /// с момента пропуска, долг за пропуск не копится.
  ///
  /// Счётчик короткого отдыха при пропуске начинается заново. Счётчик
  /// длинного отдыха пропуск не обнуляет: следующий длинный отдых наступает
  /// через интервал длинного отдыха от плановой точки пропущенного, а если
  /// пропуск случился позже этого срока — от момента пропуска. Так пропуск не
  /// создаёт ни долга, ни немедленного повторного предложения.
  WorkDayCommandResult skipRest(DateTime now) => _commanded(now, _skipRest);

  WorkDayCommandResult _skipRest(DateTime now) {
    final rejection = _restCommandRejection;
    if (rejection != null) {
      return WorkDayCommandRejected(rejection);
    }

    _skipAt(now, _currentRestKind!);
    return const WorkDayCommandAccepted();
  }

  /// Правила пропуска в момент [at] для отдыха [kind]. Пропуск не создаёт
  /// долга: счётчик короткого отдыха начинается заново, счётчик длинного не
  /// обнуляется, а новый интервал работы начинается с момента пропуска.
  void _skipAt(DateTime at, RestKind kind) {
    _dismissOfferedReminder();
    _restOffered = false;
    _restOfferedAt = null;
    _currentRestKind = null;
    final counters = countersAfterSkip(
      counters: (
        shortAt: _nextShortRestAt,
        longAt: _nextLongRestAt,
        mealAt: _mealCandidateAt,
      ),
      kind: kind,
      skippedAt: at,
      settings: _settings,
    );
    _nextShortRestAt = counters.shortAt;
    _nextLongRestAt = counters.longAt;
    if (kind == RestKind.meal) {
      // Пропущенный обед считается состоявшимся: повторно в этом рабочем дне
      // он не предлагается.
      _mealTaken = true;
      _nextMealAt = null;
    }
    _scheduleNextOffer();
    _workIntervalStartedAt = at;
    _postponesUsed = 0;
    _events.add(
      WorkDayEvent.restSkipped(
        at,
        kind,
        plannedDuration: restDuration(kind, _settings),
      ),
    );
  }

  /// Отложить предложенный отдых: предложение вернётся через
  /// [postponeDuration], а время работы продолжит идти. Допускается не больше
  /// [maxPostponements] отложений подряд.
  WorkDayCommandResult postponeRest(DateTime now) =>
      _commanded(now, _postponeRest);

  WorkDayCommandResult _postponeRest(DateTime now) {
    final rejection = _restCommandRejection;
    if (rejection != null) {
      return WorkDayCommandRejected(rejection);
    }
    if (_postponesUsed >= maxPostponements) {
      return const WorkDayCommandRejected(RejectionReason.postponeLimitReached);
    }

    _dismissOfferedReminder();
    _postponesUsed++;
    _restOffered = false;
    _restOfferedAt = null;
    final kind = _currentRestKind!;
    _currentRestKind = null;
    _nextRestAt = now.add(postponeDuration);
    if (kind == RestKind.meal) {
      _nextMealAt = _nextRestAt;
    }
    _events.add(
      WorkDayEvent.restPostponed(
        now,
        kind,
        plannedDuration: restDuration(kind, _settings),
      ),
    );
    return const WorkDayCommandAccepted();
  }

  /// Почему команда отдыха не может выполниться прямо сейчас.
  RejectionReason? get _restCommandRejection {
    if (_phase == WorkDayPhase.resting) {
      return RejectionReason.restInProgress;
    }
    if (_phase != WorkDayPhase.running || !_restOffered) {
      return RejectionReason.restNotOffered;
    }
    return null;
  }

  /// Поставить рабочий день на паузу: счёт рабочего времени замирает.
  /// Предложенный отдых на паузе ждёт возобновления.
  WorkDayCommandResult pause(DateTime now) => _commanded(now, _pause);

  WorkDayCommandResult _pause(DateTime now) {
    final rejection = switch (_visiblePhase) {
      WorkDayPhase.notStarted => RejectionReason.workDayNotStarted,
      WorkDayPhase.finished => RejectionReason.workDayAlreadyFinished,
      WorkDayPhase.paused => RejectionReason.workDayAlreadyPaused,
      WorkDayPhase.resting => RejectionReason.restInProgress,
      WorkDayPhase.running || WorkDayPhase.restOffered => null,
    };
    if (rejection != null) {
      return WorkDayCommandRejected(rejection);
    }

    _runningSince = null;
    _pausedAt = now;
    _phase = WorkDayPhase.paused;
    _events.add(WorkDayEvent.paused(now));
    return const WorkDayCommandAccepted();
  }

  /// Продолжить рабочий день после паузы: счёт идёт с того же места, а
  /// следующий отдых сдвигается на длительность паузы.
  WorkDayCommandResult resume(DateTime now) => _commanded(now, _resume);

  WorkDayCommandResult _resume(DateTime now) {
    final rejection = switch (_phase) {
      WorkDayPhase.notStarted => RejectionReason.workDayNotStarted,
      WorkDayPhase.finished => RejectionReason.workDayAlreadyFinished,
      WorkDayPhase.paused => null,
      WorkDayPhase.resting => RejectionReason.restInProgress,
      WorkDayPhase.running ||
      WorkDayPhase.restOffered => RejectionReason.workDayNotPaused,
    };
    if (rejection != null) {
      return WorkDayCommandRejected(rejection);
    }

    final pausedFor = now.difference(_pausedAt!);
    _nextShortRestAt = _nextShortRestAt?.add(pausedFor);
    _nextLongRestAt = _nextLongRestAt?.add(pausedFor);
    if (!_restOffered && _offerKind != RestKind.meal) {
      // Момент обеда — настенное время: пауза его не сдвигает. Обед,
      // наступивший на паузе, ждёт возобновления и предлагается сразу.
      _nextRestAt = _nextRestAt?.add(pausedFor);
    }
    _pausedAt = null;
    _runningSince = now;
    _phase = WorkDayPhase.running;
    if (_restOffered) {
      // Возобновление при ожидающем предложении начинает отсчёт заново:
      // на паузе автостарт не срабатывает, человек получает полные 15 секунд.
      _restOfferedAt = now;
    }
    _events.add(WorkDayEvent.resumed(now));
    return const WorkDayCommandAccepted();
  }

  /// Завершить рабочий день вручную. Идущий отдых при этом прерывается.
  WorkDayCommandResult finishWorkDay(DateTime now) =>
      _commanded(now, _finishWorkDay);

  WorkDayCommandResult _finishWorkDay(DateTime now) {
    final rejection = switch (_phase) {
      WorkDayPhase.notStarted => RejectionReason.workDayNotStarted,
      WorkDayPhase.finished => RejectionReason.workDayAlreadyFinished,
      WorkDayPhase.running ||
      WorkDayPhase.paused ||
      WorkDayPhase.restOffered ||
      WorkDayPhase.resting => null,
    };
    if (rejection != null) {
      return WorkDayCommandRejected(rejection);
    }

    _dismissOfferedReminder();
    if (_phase == WorkDayPhase.resting) {
      // Отдых прерван завершением дня: в журнале он считается завершённым.
      final restFinished = _restFinishedEvent(
        now,
        RestFinishReason.workDayEnded,
      );
      _lastRestFinished = restFinished;
      _rewindExerciseCursor(now);
      _clearRest();
      _events.add(restFinished);
    }

    if (_phase == WorkDayPhase.running) {
      _runningSince = null;
    }
    _phase = WorkDayPhase.finished;
    _finishedAt = now;
    _clearSchedule();
    _workIntervalStartedAt = null;
    _pausedAt = null;
    _postponesUsed = 0;
    _events.add(WorkDayEvent.finished(now, WorkDayFinishReason.manual));
    return const WorkDayCommandAccepted();
  }

  /// Применить новые настройки с момента [now].
  ///
  /// Недопустимые значения отклоняются целиком: ни настройки, ни ритм не
  /// меняются. Принятые настройки сразу влияют на расчёт следующего отдыха и
  /// пересчитывают конец рабочего окна текущего дня, но не прерывают идущий
  /// отдых, не отменяют показанное предложение и не завершают рабочий день.
  WorkDayCommandResult updateSettings(DateTime now, RhythmSettings candidate) =>
      _commanded(now, (at) => _updateSettings(at, candidate));

  WorkDayCommandResult _updateSettings(DateTime now, RhythmSettings candidate) {
    final violation = settingsViolation(candidate);
    if (violation != null) {
      return WorkDayCommandRejected(violation);
    }

    final previous = _settings;
    _settings = candidate;
    _applySettingsToSchedule(now, previous);
    _applyStrictModeTransition(now, previous);
    _events.add(WorkDayEvent.settingsChanged(now));
    return const WorkDayCommandAccepted();
  }

  /// Вернуть все настройки к значениям по умолчанию.
  WorkDayCommandResult resetSettings(DateTime now) =>
      _commanded(now, (at) => _updateSettings(at, RhythmSettings.defaults));

  /// Перенести действующие настройки на уже запланированный ритм.
  ///
  /// Счётчики пересчитываются от своей точки отсчёта: момент следующего отдыха
  /// уже равен «отсчёт + прежний интервал», поэтому достаточно заменить
  /// слагаемое. Идущий отдых и текущее предложение не трогаются — они
  /// доигрывают по прежним значениям, а новые интервалы применятся к расчёту
  /// следующего отдыха.
  void _applySettingsToSchedule(DateTime now, RhythmSettings previous) {
    if (_phase == WorkDayPhase.notStarted || _phase == WorkDayPhase.finished) {
      return;
    }

    _workWindowEndsAt = _window.endOn(_startedAt ?? now);

    if (_phase == WorkDayPhase.resting || _restOffered) {
      return;
    }

    _nextShortRestAt = _rebaseInterval(
      _nextShortRestAt,
      previous.shortRestInterval,
      _settings.shortRestInterval,
    );
    _nextLongRestAt = _rebaseInterval(
      _nextLongRestAt,
      previous.longRestInterval,
      _settings.longRestInterval,
    );
    if (!_mealTaken && _postponesUsed == 0) {
      // Отложенный обед сохраняет свой момент: отложение — часть текущего
      // предложения, а настройки меняют только базовое время обеда.
      _nextMealAt = _initialMealAt(now);
    }
    _scheduleNextOffer();
  }

  /// Сдвинуть момент, построенный как «отсчёт + [previous]», на [updated].
  DateTime? _rebaseInterval(
    DateTime? moment,
    Duration previous,
    Duration updated,
  ) => moment?.subtract(previous).add(updated);

  /// Переход действующего строгого режима. Включение при ожидающем
  /// предложении начинает отсчёт заново: человек получает полные 15 секунд с
  /// момента включения. Выключение отменяет автостарт, но оставляет
  /// предложение обычным.
  void _applyStrictModeTransition(DateTime now, RhythmSettings previous) {
    if (previous.strictModeActive == _settings.strictModeActive) {
      return;
    }
    if (_settings.strictModeActive) {
      if (_restOffered) {
        _restOfferedAt = now;
      }
    } else {
      _restOfferedAt = null;
    }
  }

  /// Текущее состояние на момент [now].
  WorkDaySnapshot snapshot(DateTime now) {
    now = _syncWithClock(now);
    final rotation = _rotationAt(now);

    final snapshot = WorkDaySnapshot(
      phase: _visiblePhase,
      availableCommands: _availableCommands(now),
      settings: _settings,
      remainingInWorkWindow: _remainingInWorkWindow(now),
      startedAt: _startedAt,
      finishedAt: _finishedAt,
      workWindowEndsAt: _workWindowEndsAt,
      workIntervalStartedAt: _workIntervalStartedAt,
      restKind: _restKind,
      restDuration: _restDuration,
      nextRestAt: _nextRestAtWithinWindow,
      untilNextRest: _untilNextRest(now),
      untilAutoStart: _untilAutoStart(now),
      remainingRest: _remainingRest(now),
      remainingPostponements: maxPostponements - _postponesUsed,
      exercises: _restExercises,
      currentExercise: rotation.current,
      remainingExercise: rotation.remaining,
      nextExercise: rotation.next,
      lastRestFinished: _lastRestFinished,
      events: _events,
    );

    _pushReminderPlan();
    return snapshot;
  }

  /// Выполнить команду и обновить напоминания. Время догоняется до [now] до
  /// команды, поэтому и отказ может изменить состояние — раскладка напоминаний
  /// обновляется при любом исходе команды.
  WorkDayCommandResult _commanded(
    DateTime now,
    WorkDayCommandResult Function(DateTime at) command,
  ) {
    final result = command(_syncWithClock(now));
    _pushReminderPlan();
    return result;
  }

  /// Последняя раскладка, переданная в порт: повторная передача того же
  /// списка не делается, иначе тик экрана переписывал бы уведомления каждую
  /// секунду.
  List<RestReminder> _pushedReminders = const <RestReminder>[];

  /// Напоминание, которое последняя запись раскладки попросила сохранить.
  /// Решение зависит от действующего строгого режима, а не только от списка:
  /// выключение напоминаний при пустой раскладке всё равно должно снять
  /// будильник предложения.
  RestReminder? _pushedKeep;

  /// Раскладки уходят в порт строго по очереди: поздняя не обгоняет раннюю.
  Future<void> _reminderWrites = Future<void>.value();

  /// Снять показанное напоминание о предложенном отдыхе: человек ответил на
  /// него в приложении. Платформа сама снимает только ещё не показанные
  /// напоминания, поэтому ей возвращается то же напоминание, что было
  /// предложено.
  void _dismissOfferedReminder() {
    final port = _reminders;
    final reminder = _openReminder;
    _openReminder = null;
    if (port == null || reminder == null) {
      return;
    }
    _reminderWrites = _reminderWrites
        .then((_) => port.dismiss(reminder))
        .catchError((Object _) {
          // Снятие — украшение: сбой платформы не должен ломать ритм.
        });
  }

  /// Перепланировать напоминания, даже если раскладка не изменилась.
  ///
  /// Разрешение на точные будильники могло появиться уже после того, как
  /// раскладка была записана неточной. Тогда тот же список точек нужно
  /// записать заново, иначе настройки говорят «точные», а будильники остаются
  /// неточными до следующей смены состояния.
  void replanReminders(DateTime now) {
    _syncWithClock(now);
    _pushReminderPlan(force: true);
  }

  void _pushReminderPlan({bool force = false}) {
    final port = _reminders;
    if (port == null) {
      return;
    }
    final plan = _reminderPlan();
    // В действующем строгом режиме показанное предложение остаётся
    // запланированным: фоновый тик мог заметить отдых, когда приложение не
    // показывает его, и уведомление — единственный триггер. В обычном режиме
    // предложение при видимом приложении уже на экране, и напоминание
    // по-прежнему снимается, чтобы не дублировать его.
    final keep = _settings.strictModeActive ? _openReminder : null;
    if (!force &&
        _sameReminders(plan, _pushedReminders) &&
        keep == _pushedKeep) {
      return;
    }
    _reminderWrites = _reminderWrites
        .then((_) async {
          await port.cancelAll(keep: keep);
          for (final reminder in plan) {
            await port.schedule(reminder);
          }
          // Раскладка считается переданной только после успешной записи:
          // иначе сбой платформы навсегда скрыл бы повторную попытку.
          _pushedReminders = plan;
          _pushedKeep = keep;
        })
        .catchError((Object _) {
          // Сбой платформенных напоминаний не должен ломать ритм: следующая
          // смена состояния повторит раскладку.
        });
  }

  bool _sameReminders(List<RestReminder> left, List<RestReminder> right) {
    if (left.length != right.length) {
      return false;
    }
    for (var index = 0; index < left.length; index++) {
      if (left[index] != right[index]) {
        return false;
      }
    }
    return true;
  }

  /// Напоминания на ближайшие точки отдыха: не больше [reminderLimit] штук и
  /// только внутри рабочего окна. Пустой список означает «отменить всё» — так
  /// ядро отвечает на паузу, конец рабочего дня, выключенные напоминания и уже
  /// показанное или идущее предложение.
  ///
  /// Саму раскладку строит [planReminders] по счётчикам и настройкам: правила
  /// продвижения счётчиков у неё общие с настоящим ритмом.
  List<RestReminder> _reminderPlan() {
    if (!_settings.notificationsEnabled) {
      return const <RestReminder>[];
    }
    final endsAt = _workWindowEndsAt;
    final start = _reminderCounters;
    if (endsAt == null || start == null) {
      return const <RestReminder>[];
    }
    return planReminders(
      counters: start.counters,
      from: start.from,
      workWindowEndsAt: endsAt,
      settings: _settings,
      limit: reminderLimit,
    );
  }

  /// Счётчики, от которых начинается проекция напоминаний, и момент, раньше
  /// которого точек отдыха уже нет. Null — напоминать сейчас не о чем: день не
  /// идёт, стоит на паузе, завершён или отдых уже предлагается.
  ({DateTime from, RestCounters counters})? get _reminderCounters {
    switch (_visiblePhase) {
      case WorkDayPhase.notStarted:
      case WorkDayPhase.finished:
      case WorkDayPhase.paused:
      case WorkDayPhase.restOffered:
        return null;
      case WorkDayPhase.running:
        final from = _lastObservedAt;
        if (from == null) {
          return null;
        }
        // Отложенное предложение вернётся в свой момент, а счётчик его вида
        // ещё показывает старую точку — берём момент возврата.
        final postponedAt = _postponesUsed > 0 ? _nextRestAt : null;
        return (
          from: from,
          counters: (
            shortAt: _offerKind == RestKind.short && postponedAt != null
                ? postponedAt
                : _nextShortRestAt,
            longAt: _offerKind == RestKind.long && postponedAt != null
                ? postponedAt
                : _nextLongRestAt,
            mealAt: _offerKind == RestKind.meal && postponedAt != null
                ? postponedAt
                : _mealCandidateAt,
          ),
        );
      case WorkDayPhase.resting:
        final endsAt = _restEndsAt;
        final kind = _currentRestKind;
        final windowEndsAt = _workWindowEndsAt;
        if (endsAt == null || kind == null || windowEndsAt == null) {
          return null;
        }
        if (!endsAt.isBefore(windowEndsAt)) {
          return null;
        }
        // Отдых доигрывает до планового конца: от него и продолжается ритм.
        return (
          from: endsAt,
          counters: countersAfterRest(
            counters: (
              shortAt: _nextShortRestAt,
              longAt: _nextLongRestAt,
              mealAt: _mealCandidateAt,
            ),
            kind: kind,
            endedAt: endsAt,
            settings: _settings,
            shortRestDuration: _restPlannedDuration ?? Duration.zero,
          ),
        );
    }
  }

  /// Фаза, которую видит оболочка: предложенный отдых — это идущий рабочий
  /// день с активным предложением.
  WorkDayPhase get _visiblePhase =>
      _phase == WorkDayPhase.running && _restOffered
      ? WorkDayPhase.restOffered
      : _phase;

  RestKind? get _restKind =>
      _phase == WorkDayPhase.resting || _restOffered ? _currentRestKind : null;

  /// Плановая длительность предложенного или идущего отдыха. У идущего отдыха
  /// она зафиксирована при начале, поэтому смена настроек его не переписывает.
  Duration? get _restDuration {
    final kind = _restKind;
    if (kind == null) {
      return null;
    }
    if (_phase == WorkDayPhase.resting) {
      return _restPlannedDuration ?? restDuration(kind, _settings);
    }
    return restDuration(kind, _settings);
  }

  /// Довести состояние до момента [now] и вернуть момент, который движок
  /// считает текущим: не раньше последнего увиденного.
  DateTime _syncWithClock(DateTime now) {
    final observed = _lastObservedAt;
    final effective = observed != null && now.isBefore(observed)
        ? observed
        : now;

    // Первая синхронизация после восстановления освобождает ожидающее
    // предложение от штрафа за закрытое приложение.
    final restored = _closedSince != null;
    final offerPendingAtEntry = _restOffered;
    final closedSince = _closedSince;
    _closedSince = null;
    if (closedSince != null) {
      _catchUpWhileClosed(closedSince, effective);
    }

    _completeRestIfDue(effective);
    _closeAtWorkWindowEndIfDue(effective);
    _offerRestIfDue(effective);

    if (restored) {
      if (_restOffered) {
        _recreateOpenReminderIfNeeded();
        _restOfferedAt = effective;
      }
    } else if (offerPendingAtEntry &&
        _restOffered &&
        observed != null &&
        effective.difference(observed) > strictGrace) {
      // Приложение не тикало дольше окна автостарта: отсчёт начинается
      // заново, а не срабатывает мгновенно.
      _restOfferedAt = effective;
    }

    _autoStartIfDue(effective);

    _lastObservedAt = effective;
    return effective;
  }

  /// Начать предложенный отдых автоматически, если действующий строгий режим
  /// уже дал человеку [strictGrace] на ответ. Идёт тем же путём, что и
  /// «Начать»: снимает показанное напоминание, выбирает упражнения и пишет
  /// событие с причиной [RestStartCause.strict].
  void _autoStartIfDue(DateTime now) {
    if (!_settings.strictModeActive ||
        !_restOffered ||
        _phase != WorkDayPhase.running) {
      return;
    }
    final offeredAt = _restOfferedAt;
    if (offeredAt == null || now.isBefore(offeredAt.add(strictGrace))) {
      return;
    }
    _dismissOfferedReminder();
    _beginRest(now, _currentRestKind!, cause: RestStartCause.strict);
  }

  /// Заново создать объект показанного напоминания после восстановления:
  /// автостарт и ручной ответ должны снять и уведомление, которым запустили
  /// приложение. Платформа опознаёт напоминание по моменту и виду, поэтому
  /// берём их из последнего события предложения, а если события нет — из
  /// сохранённой точки. Звук в документе не хранится: берём текущую настройку.
  void _recreateOpenReminderIfNeeded() {
    if (_openReminder != null) {
      return;
    }
    var at = _nextRestAt;
    var kind = _currentRestKind;
    Duration? duration;
    final offer = findLatestRestOffered(_events);
    if (offer != null) {
      at = offer.event.at;
      kind = offer.event.restKind ?? kind;
      duration = offer.event.plannedDuration;
    }
    if (at == null || kind == null) {
      return;
    }
    _openReminder = RestReminder(
      at: at,
      kind: kind,
      duration: duration ?? restDuration(kind, _settings),
      playSound: _settings.soundEnabled,
    );
  }

  /// Разобрать время, прошедшее при закрытом приложении, по порядку: идущий
  /// отдых доигрывает до своего конца, каждая прошедшая точка отдыха становится
  /// пропуском, конец рабочего окна закрывает день.
  ///
  /// Пропуски не создают долга: после разбора пользователю достаётся ровно один
  /// текущий отдых, а не очередь из пропущенных.
  void _catchUpWhileClosed(DateTime closedSince, DateTime now) {
    if (!now.isAfter(closedSince)) {
      return;
    }

    var missedRests = false;
    RestKind? repeatingKind;
    while (true) {
      final restEndsAt = _restEndsAt;
      if (_phase == WorkDayPhase.resting &&
          restEndsAt != null &&
          !restEndsAt.isAfter(now)) {
        _endRest(restEndsAt, RestFinishReason.natural);
        continue;
      }

      final offerAt = _phase == WorkDayPhase.running && !_restOffered
          ? _nextRestAtWithinWindow
          : null;
      final offerKind = _offerKind;
      if (offerAt != null && offerKind != null && !offerAt.isAfter(now)) {
        // Отложенное предложение возвращается как есть: отдых не пропущен,
        // просто приложение было закрыто в его момент. Счётчик отложений
        // остаётся израсходованным, иначе лимит обходился бы перезапуском.
        if (_postponesUsed > 0) {
          break;
        }
        _skipAt(offerAt, offerKind);
        missedRests = true;
        if (offerKind != RestKind.meal) {
          repeatingKind = offerKind;
        }
        continue;
      }

      final endsAt = _workWindowEndsAt;
      final windowDue =
          endsAt != null &&
          !endsAt.isAfter(now) &&
          (_phase == WorkDayPhase.running || _phase == WorkDayPhase.paused);
      if (windowDue) {
        _closeAtWorkWindowEndIfDue(now);
        continue;
      }

      break;
    }

    if (missedRests) {
      // Пропущенный обед не переносится: если за закрытие пропущено только его,
      // текущим отдыхом становится короткий.
      _offerAfterClosedInterval(now, repeatingKind ?? RestKind.short);
    }
  }

  /// Показать единственный текущий отдых после пропусков, накопившихся за время
  /// закрытия. Очереди нет: предложение одно, и оно сразу на экране.
  void _offerAfterClosedInterval(DateTime now, RestKind kind) {
    if (_phase != WorkDayPhase.running || _restOffered) {
      return;
    }
    final endsAt = _workWindowEndsAt;
    if (endsAt == null || !now.isBefore(endsAt)) {
      return;
    }
    _restOffered = true;
    _currentRestKind = kind;
    _restOfferedAt = now;
    _openReminder = RestReminder.planned(
      at: now,
      kind: kind,
      settings: _settings,
    );
    _events.add(
      WorkDayEvent.restOffered(
        now,
        kind,
        plannedDuration: restDuration(kind, _settings),
      ),
    );
  }

  /// Отдых заканчивается сам: новый интервал работы начинается с его конца.
  void _completeRestIfDue(DateTime now) {
    final endsAt = _restEndsAt;
    if (_phase != WorkDayPhase.resting ||
        endsAt == null ||
        now.isBefore(endsAt)) {
      return;
    }

    _endRest(endsAt, RestFinishReason.natural);
  }

  /// Закончить идущий отдых в момент [endedAt]. За концом рабочего окна работа
  /// уже не начинается: день закрывается по концу окна.
  void _endRest(DateTime endedAt, RestFinishReason reason) {
    final kind = _currentRestKind!;
    final actualDuration = endedAt.difference(_restStartedAt ?? endedAt);
    final restFinished = _restFinishedEvent(endedAt, reason);
    _rewindExerciseCursor(endedAt);
    _clearRest();
    _lastRestFinished = restFinished;

    // Ритм продолжается от конца отдыха по общим правилам вида отдыха: для
    // короткого отдыха счётчик длинного сдвигается на фактическую длительность,
    // даже если отдых закончили досрочно.
    final counters = countersAfterRest(
      counters: (
        shortAt: _nextShortRestAt,
        longAt: _nextLongRestAt,
        mealAt: _mealCandidateAt,
      ),
      kind: kind,
      endedAt: endedAt,
      settings: _settings,
      shortRestDuration: actualDuration,
    );
    _nextShortRestAt = counters.shortAt;
    _nextLongRestAt = counters.longAt;

    final windowEndsAt = _workWindowEndsAt;
    if (windowEndsAt != null && !endedAt.isBefore(windowEndsAt)) {
      _phase = WorkDayPhase.finished;
      _finishedAt = windowEndsAt;
      _clearSchedule();
      _workIntervalStartedAt = null;
      _postponesUsed = 0;
      _pausedAt = null;
      _events.add(
        WorkDayEvent.finished(
          windowEndsAt,
          WorkDayFinishReason.workWindowEnded,
        ),
      );
      _events.add(restFinished);
      return;
    }

    _phase = WorkDayPhase.running;
    _runningSince = endedAt;
    _scheduleNextOffer();
    _workIntervalStartedAt = endedAt;
    _postponesUsed = 0;
    _events.add(restFinished);
  }

  WorkDayEvent _restFinishedEvent(DateTime endedAt, RestFinishReason reason) {
    final kind = _currentRestKind ?? RestKind.short;
    return WorkDayEvent.restFinished(
      endedAt,
      kind,
      restFinishReason: reason,
      plannedDuration: _restPlannedDuration ?? restDuration(kind, _settings),
      actualDuration: endedAt.difference(_restStartedAt ?? endedAt),
    );
  }

  void _clearRest() {
    _restEndsAt = null;
    _restStartedAt = null;
    _restPlannedDuration = null;
    _restExercises = const <Exercise>[];
    _restExerciseStartIndex = null;
    _currentRestKind = null;
  }

  /// Убрать все запланированные отдыхи: день завершён.
  void _clearSchedule() {
    _nextShortRestAt = null;
    _nextLongRestAt = null;
    _nextMealAt = null;
    _nextRestAt = null;
    _offerKind = null;
    _restOffered = false;
    _restOfferedAt = null;
    _openReminder = null;
  }

  void _closeAtWorkWindowEndIfDue(DateTime now) {
    final endsAt = _workWindowEndsAt;
    if (endsAt == null || now.isBefore(endsAt)) {
      return;
    }
    if (_phase != WorkDayPhase.running && _phase != WorkDayPhase.paused) {
      return;
    }

    _dismissOfferedReminder();
    if (_phase == WorkDayPhase.running) {
      _runningSince = null;
    }
    _phase = WorkDayPhase.finished;
    _finishedAt = endsAt;
    _clearSchedule();
    _workIntervalStartedAt = null;
    _pausedAt = null;
    _postponesUsed = 0;
    _events.add(
      WorkDayEvent.finished(endsAt, WorkDayFinishReason.workWindowEnded),
    );
  }

  /// Предложить отдых, момент которого наступил. Когда счётчики совпадают или
  /// длинный наступил раньше, предлагается длинный: отдыхи не идут очередью.
  void _offerRestIfDue(DateTime now) {
    if (_phase != WorkDayPhase.running || _restOffered) {
      return;
    }
    final next = _nextRestAtWithinWindow;
    final kind = _offerKind;
    if (next == null || kind == null || now.isBefore(next)) {
      return;
    }
    _restOffered = true;
    _currentRestKind = kind;
    // Отсчёт автостарта привязан к наблюдению, а не к плановой точке: если
    // тик опоздал, человек всё равно получает свои 15 секунд.
    _restOfferedAt = now;
    _openReminder = RestReminder.planned(
      at: next,
      kind: kind,
      settings: _settings,
    );
    _events.add(
      WorkDayEvent.restOffered(
        next,
        kind,
        plannedDuration: restDuration(kind, _settings),
      ),
    );
  }

  /// Запланировать ближайшее предложение отдыха по двум счётчикам и обеду.
  /// При совпадении моментов обед важнее повторяющегося отдыха, а длинный
  /// отдых — важнее короткого: обед не теряется, а отдыхи не идут очередью.
  void _scheduleNextOffer() {
    final point = nearestRestPoint((
      shortAt: _nextShortRestAt,
      longAt: _nextLongRestAt,
      mealAt: _mealCandidateAt,
    ));
    _nextRestAt = point?.$1;
    _offerKind = point?.$2;
  }

  /// Момент обеда, если он ещё не состоялся в этом рабочем дне. Попадание за
  /// конец окна отсекает [_nextRestAtWithinWindow].
  DateTime? get _mealCandidateAt => _mealTaken ? null : _nextMealAt;

  /// Момент обеда в начале рабочего дня. Обед предлагается только в своё
  /// время: если к старту дня оно уже прошло, автоматического предложения не
  /// будет — начать обед можно вручную. Обед ровно на конце рабочего окна или
  /// позже не предлагается.
  DateTime? _initialMealAt(DateTime now) {
    final scheduled = DateTime(
      now.year,
      now.month,
      now.day,
      _settings.mealStart.hour,
      _settings.mealStart.minute,
    );
    if (scheduled.isBefore(now) || !scheduled.isBefore(_window.endOn(now))) {
      return null;
    }
    return scheduled;
  }

  /// Момент следующего отдыха, только если он ещё может наступить внутри
  /// рабочего окна: отдых за концом окна не предлагается. Пока отдых предложен
  /// или идёт, следующего момента ещё нет.
  DateTime? get _nextRestAtWithinWindow {
    if (_restOffered) {
      return null;
    }
    final next = _nextRestAt;
    final endsAt = _workWindowEndsAt;
    if (next == null || endsAt == null || !next.isBefore(endsAt)) {
      return null;
    }
    return next;
  }

  Duration? _untilNextRest(DateTime now) {
    if (_restOffered) {
      return Duration.zero;
    }
    if (_phase != WorkDayPhase.running && _phase != WorkDayPhase.paused) {
      return null;
    }
    final next = _nextRestAtWithinWindow;
    if (next == null) {
      return null;
    }
    final reference = _phase == WorkDayPhase.paused ? _pausedAt! : now;
    final remaining = next.difference(reference);
    return remaining.isNegative ? Duration.zero : remaining;
  }

  /// Остаток до автостарта: заполнен только видимым предложением при
  /// действующем строгом режиме. На паузе отсчёт приостановлен, поэтому null.
  /// Никогда не отрицателен.
  Duration? _untilAutoStart(DateTime now) {
    if (_visiblePhase != WorkDayPhase.restOffered ||
        !_settings.strictModeActive) {
      return null;
    }
    final offeredAt = _restOfferedAt;
    if (offeredAt == null) {
      return null;
    }
    final remaining = offeredAt.add(strictGrace).difference(now);
    return remaining.isNegative ? Duration.zero : remaining;
  }

  Duration? _remainingRest(DateTime now) {
    final endsAt = _restEndsAt;
    if (_phase != WorkDayPhase.resting || endsAt == null) {
      return null;
    }
    final remaining = endsAt.difference(now);
    return remaining.isNegative ? Duration.zero : remaining;
  }

  /// Конец ротации от начала отдыха, зафиксированный при его старте. Короткий
  /// и длинный отдых ротируются целиком, обед — первые [mealRotationDuration].
  /// У старого документа без плановой длительности берётся расчёт по текущим
  /// настройкам.
  Duration? get _restRotationLimit {
    final kind = _currentRestKind;
    if (kind == null) {
      return null;
    }
    final planned = _restPlannedDuration ?? restDuration(kind, _settings);
    return restRotationDurationForPlanned(kind, planned);
  }

  /// Время от [start] до [moment], не отрицательное: момент раньше начала
  /// считается началом.
  static Duration _elapsedSince(DateTime start, DateTime moment) {
    final elapsed = moment.difference(start);
    return elapsed.isNegative ? Duration.zero : elapsed;
  }

  /// Текущее упражнение ротации на момент [now], остаток до его смены и
  /// следующее упражнение плана. Считается по времени от начала отдыха, а не
  /// по тикам экрана: снимок посреди отдыха или после перезапуска показывает то
  /// же упражнение. Последнее упражнение обрезается концом ротации. Вне отдыха
  /// и после конца ротации — null.
  ({Exercise? current, Duration? remaining, Exercise? next}) _rotationAt(
    DateTime now,
  ) {
    if (_phase != WorkDayPhase.resting) {
      return (current: null, remaining: null, next: null);
    }
    final startedAt = _restStartedAt;
    final rotation = _restRotationLimit;
    if (startedAt == null || rotation == null || _restExercises.isEmpty) {
      return (current: null, remaining: null, next: null);
    }
    final elapsed = _elapsedSince(startedAt, now);
    if (elapsed >= rotation) {
      return (current: null, remaining: null, next: null);
    }
    final slot = _rotationSlotAt(elapsed);
    if (slot == null) {
      return (current: null, remaining: null, next: null);
    }
    // Последнее упражнение плана может выйти за конец ротации: остаток
    // считается до её границы, а не до полной длительности упражнения.
    final end = slot.end > rotation ? rotation : slot.end;
    return (
      current: _restExercises[slot.index],
      remaining: end - elapsed,
      next: slot.index + 1 < _restExercises.length
          ? _restExercises[slot.index + 1]
          : null,
    );
  }

  /// Слот плана ротации, в который попадает [elapsed] от начала отдыха:
  /// индекс упражнения, начало и конец слота. Null — [elapsed] за концом плана
  /// или план пуст.
  ({int index, Duration start, Duration end})? _rotationSlotAt(
    Duration elapsed,
  ) {
    var slotStart = Duration.zero;
    for (var index = 0; index < _restExercises.length; index++) {
      final slotEnd = slotStart + _restExercises[index].duration;
      if (elapsed < slotEnd) {
        return (index: index, start: slotStart, end: slotEnd);
      }
      slotStart = slotEnd;
    }
    return null;
  }

  List<WorkDayCommand> _availableCommands(DateTime now) {
    return switch (_visiblePhase) {
      WorkDayPhase.notStarted =>
        _window.contains(now) ? const [WorkDayCommand.start] : const [],
      WorkDayPhase.running => [
        WorkDayCommand.pause,
        WorkDayCommand.finish,
        if (_canStartMealManually) WorkDayCommand.startMeal,
      ],
      WorkDayPhase.restOffered => [
        WorkDayCommand.startRest,
        WorkDayCommand.skipRest,
        if (_postponesUsed < maxPostponements) WorkDayCommand.postponeRest,
        WorkDayCommand.pause,
        WorkDayCommand.finish,
        if (_canStartMealManually) WorkDayCommand.startMeal,
      ],
      WorkDayPhase.paused => const [
        WorkDayCommand.resume,
        WorkDayCommand.finish,
      ],
      WorkDayPhase.resting => const [
        WorkDayCommand.finishRest,
        WorkDayCommand.finish,
      ],
      WorkDayPhase.finished =>
        _window.contains(now) ? const [WorkDayCommand.start] : const [],
    };
  }

  /// Обед ещё можно начать вручную: он не состоялся и сейчас не предложен сам
  /// (предложенный обед начинается командой «начать отдых»).
  bool get _canStartMealManually =>
      !_mealTaken && _currentRestKind != RestKind.meal;

  /// Построить план ротации для отдыха вида [kind]: упражнения идут подряд по
  /// каталогу от курсора, пока не покроют [restRotationDuration]. План
  /// фиксируется на момент начала отдыха, а курсор круга переходит за него,
  /// поэтому следующий отдых не начинается с уже показанного.
  List<Exercise> _planRotationFor(RestKind kind) {
    _restExerciseStartIndex = _nextExerciseIndex;
    final plan = planExercises(
      catalog: catalog,
      startIndex: _nextExerciseIndex,
      duration: restRotationDuration(kind, _settings),
    );
    _nextExerciseIndex = plan.nextIndex;
    return plan.exercises;
  }

  /// Перемотать курсор круга на первое непоказанное упражнение плана.
  ///
  /// [endedAt] — момент конца отдыха. Считается, сколько упражнений плана
  /// реально началось с [_restStartedAt]; следующее за последним начавшимся —
  /// первое непоказанное. При естественном конце это весь план, при досрочном
  /// — только показанная часть: один короткий отдых не съедает десятки
  /// непоказанных упражнений. Старый документ без [_restExerciseStartIndex]
  /// курсор не перематывает: сохранённое значение остаётся как есть.
  void _rewindExerciseCursor(DateTime endedAt) {
    final startIndex = _restExerciseStartIndex;
    final startedAt = _restStartedAt;
    if (startIndex == null || startedAt == null || catalog.isEmpty) {
      return;
    }
    final elapsed = _elapsedSince(startedAt, endedAt);
    // Началось столько упражнений, сколько слотов начинается раньше [elapsed].
    // Упражнение, чей слот начинается ровно в момент конца, человеку уже не
    // показывалось: оно остаётся первым непоказанным. За концом плана начались
    // все упражнения.
    final slot = _rotationSlotAt(elapsed);
    final startedCount = slot == null
        ? _restExercises.length
        : elapsed > slot.start
        ? slot.index + 1
        : slot.index;
    _nextExerciseIndex = (startIndex + startedCount) % catalog.length;
  }

  Duration _remainingInWorkWindow(DateTime now) {
    final endsAt = switch (_phase) {
      WorkDayPhase.running ||
      WorkDayPhase.paused ||
      WorkDayPhase.restOffered ||
      WorkDayPhase.resting => _workWindowEndsAt!,
      WorkDayPhase.notStarted || WorkDayPhase.finished => _window.endOn(now),
    };
    final remaining = endsAt.difference(now);
    return remaining.isNegative ? Duration.zero : remaining;
  }
}
