import 'package:flutter/material.dart';
import 'package:work_rest_core/work_rest_core.dart';

import 'clock.dart';
import 'labels.dart';
import 'screen_ticker.dart';

/// Полноэкранный экран отдыха. Всё, что он показывает, берётся из снимка ядра:
/// таймером владеет ядро, поэтому закрытие экрана отдых не прерывает.
class RestScreen extends StatefulWidget {
  const RestScreen({
    super.key,
    required this.engine,
    required this.clock,
    this.onStateChanged,
    this.hold = false,
  });

  final WorkDayEngine engine;
  final Clock clock;

  /// Вызывается после каждого принятого изменения состояния, чтобы оболочка
  /// сохранила документ ядра.
  final VoidCallback? onStateChanged;

  /// Удержание экрана во время отдыха. Признак приходит снаружи: сама
  /// платформа экрану неизвестна, поэтому widget-тесты проверяют оба
  /// поведения. Пока удержание включено и отдых идёт, экран нельзя закрыть
  /// крестиком или системным возвратом; «Закончить сейчас» остаётся.
  final bool hold;

  @override
  State<RestScreen> createState() => _RestScreenState();
}

class _RestScreenState extends State<RestScreen> with ScreenTicker<RestScreen> {
  late WorkDaySnapshot _snapshot;
  RejectionReason? _rejection;

  /// Экран уже уходит: тик, пришедший во время анимации закрытия, не должен
  /// закрыть ещё и экран под ним.
  bool _leaving = false;

  @override
  void initState() {
    _snapshot = widget.engine.snapshot(widget.clock.now());
    super.initState();
  }

  static bool _isRestPhase(WorkDayPhase phase) =>
      phase == WorkDayPhase.resting || phase == WorkDayPhase.restOffered;

  /// Закрыть экран после того, как отдых кончился. `maybePop` уважает
  /// [PopScope] и не закрыл бы удержанный экран, поэтому завершение отдыха
  /// закрывает маршрут напрямую: запрет касается только возврата человеком.
  void _leaveAfterRest() {
    if (_leaving) {
      return;
    }
    final navigator = Navigator.of(context);
    if (!navigator.canPop()) {
      return;
    }
    _leaving = true;
    navigator.pop();
  }

  @override
  void refresh() {
    final snapshot = widget.engine.snapshot(widget.clock.now());
    if (!mounted) {
      return;
    }
    if (!_isRestPhase(snapshot.phase)) {
      // Отдых закончился — экрану нечего показывать, возвращаемся к работе.
      _leaveAfterRest();
      return;
    }
    setState(() => _snapshot = snapshot);
  }

  void _dispatchCommand(WorkDayCommand command) {
    final now = widget.clock.now();
    final result = switch (command) {
      WorkDayCommand.startRest => widget.engine.startRest(now),
      WorkDayCommand.finishRest => widget.engine.finishRest(now),
      WorkDayCommand.skipRest => widget.engine.skipRest(now),
      WorkDayCommand.postponeRest => widget.engine.postponeRest(now),
      WorkDayCommand.startMeal => widget.engine.startMeal(now),
      WorkDayCommand.pause => widget.engine.pause(now),
      WorkDayCommand.resume => widget.engine.resume(now),
      WorkDayCommand.finish => widget.engine.finishWorkDay(now),
      WorkDayCommand.start => widget.engine.startWorkDay(now),
    };

    final snapshot = widget.engine.snapshot(now);
    if (result is WorkDayCommandAccepted) {
      widget.onStateChanged?.call();
    }
    if (!_isRestPhase(snapshot.phase)) {
      _leaveAfterRest();
      return;
    }

    setState(() {
      _rejection = switch (result) {
        WorkDayCommandAccepted() => null,
        WorkDayCommandRejected(:final reason) => reason,
      };
      _snapshot = snapshot;
    });
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final snapshot = _snapshot;
    final resting = snapshot.phase == WorkDayPhase.resting;
    final restKind = snapshot.restKind;
    // Удержание действует только на идущем отдыхе: в предложении человек
    // должен успевать начать, отложить или пропустить отдых.
    final heldResting = widget.hold && resting;

    return PopScope(
      // Возврат человеком запрещён только на удержанном отдыхе. Закрытие по
      // концу отдыха идёт через прямой Navigator.pop и запрет не встречает.
      canPop: !heldResting,
      child: Scaffold(
        appBar: AppBar(
          title: Text(resting ? 'Отдых' : 'Пора отдохнуть'),
          automaticallyImplyLeading: !heldResting,
          leading: heldResting
              ? null
              : IconButton(
                  key: const ValueKey('rest-screen-close'),
                  icon: const Icon(Icons.close),
                  tooltip: 'Закрыть',
                  onPressed: () => Navigator.of(context).pop(),
                ),
        ),
        body: Center(
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 560),
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(24),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  if (restKind != null) ...[
                    Text(
                      restKindLabel(restKind),
                      key: const ValueKey('rest-screen-kind'),
                      style: theme.textTheme.titleMedium,
                      textAlign: TextAlign.center,
                    ),
                    if (!resting && snapshot.restDuration != null) ...[
                      const SizedBox(height: 8),
                      Text(
                        'Длительность: '
                        '${formatHoursMinutes(snapshot.restDuration!)}',
                        key: const ValueKey('rest-screen-duration'),
                        style: theme.textTheme.bodyLarge,
                        textAlign: TextAlign.center,
                      ),
                    ],
                    const SizedBox(height: 12),
                  ],
                  if (!resting && snapshot.untilAutoStart != null) ...[
                    Text(
                      'Строгий режим',
                      key: const ValueKey('rest-screen-strict-mode'),
                      style: theme.textTheme.titleMedium?.copyWith(
                        color: theme.colorScheme.primary,
                      ),
                      textAlign: TextAlign.center,
                    ),
                    const SizedBox(height: 8),
                    Text(
                      strictAutoStartText(snapshot.untilAutoStart!),
                      key: const ValueKey('rest-screen-strict-countdown'),
                      style: theme.textTheme.bodyLarge,
                      textAlign: TextAlign.center,
                    ),
                    const SizedBox(height: 12),
                  ],
                  if (resting) ...[
                    Text(
                      formatClock(snapshot.remainingRest ?? Duration.zero),
                      key: const ValueKey('rest-screen-countdown'),
                      style: theme.textTheme.displaySmall,
                      textAlign: TextAlign.center,
                    ),
                    const SizedBox(height: 32),
                    if (snapshot.currentExercise != null) ...[
                      _CurrentExerciseCard(
                        exercise: snapshot.currentExercise!,
                        remaining: snapshot.remainingExercise ?? Duration.zero,
                      ),
                      if (snapshot.nextExercise != null) ...[
                        const SizedBox(height: 12),
                        Text(
                          'Далее: ${snapshot.nextExercise!.name} · '
                          '${formatExerciseDuration(snapshot.nextExercise!.duration)}',
                          key: const ValueKey('exercise-next'),
                          style: theme.textTheme.bodyLarge,
                          textAlign: TextAlign.center,
                        ),
                      ],
                    ] else
                      Text(
                        restKind == RestKind.meal
                            ? 'Разминка закончена — время отдохнуть и поесть'
                            : 'Разминка закончена — можно отдохнуть',
                        key: const ValueKey('rest-rotation-finished'),
                        style: theme.textTheme.titleMedium,
                        textAlign: TextAlign.center,
                      ),
                    const SizedBox(height: 32),
                    FilledButton(
                      key: const ValueKey('rest-command-finishRest'),
                      onPressed: () =>
                          _dispatchCommand(WorkDayCommand.finishRest),
                      child: const Text('Закончить сейчас'),
                    ),
                  ] else ...[
                    const SizedBox(height: 16),
                    Wrap(
                      spacing: 12,
                      runSpacing: 12,
                      alignment: WrapAlignment.center,
                      children: [
                        for (final command in snapshot.availableCommands)
                          if (command == WorkDayCommand.startRest ||
                              command == WorkDayCommand.skipRest ||
                              command == WorkDayCommand.postponeRest)
                            FilledButton(
                              key: ValueKey('rest-command-${command.name}'),
                              onPressed: () => _dispatchCommand(command),
                              child: Text(
                                commandLabel(
                                  command,
                                  snapshot.phase,
                                  restKind: snapshot.restKind,
                                ),
                              ),
                            ),
                      ],
                    ),
                  ],
                  if (_rejection != null) ...[
                    const SizedBox(height: 24),
                    Text(
                      rejectionText(_rejection!),
                      style: theme.textTheme.bodyMedium?.copyWith(
                        color: theme.colorScheme.error,
                      ),
                      textAlign: TextAlign.center,
                    ),
                  ],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Карточка текущего упражнения ротации: название, описание, категория,
/// длительность и отсчёт до смены. Отсчёт приходит из снимка ядра, поэтому
/// экран не заводит собственный таймер.
class _CurrentExerciseCard extends StatelessWidget {
  const _CurrentExerciseCard({required this.exercise, required this.remaining});

  final Exercise exercise;
  final Duration remaining;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Card(
      key: const ValueKey('exercise-current'),
      child: Padding(
        padding: const EdgeInsets.all(20),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              exercise.name,
              key: const ValueKey('exercise-current-name'),
              style: theme.textTheme.headlineSmall,
            ),
            const SizedBox(height: 12),
            Text(
              exercise.description,
              key: const ValueKey('exercise-current-description'),
              style: theme.textTheme.bodyLarge,
            ),
            const SizedBox(height: 12),
            Text(
              '${exerciseCategoryLabel(exercise.category)} · '
              '${formatExerciseDuration(exercise.duration)}',
              key: const ValueKey('exercise-current-duration'),
              style: theme.textTheme.titleSmall,
            ),
            const SizedBox(height: 16),
            Text(
              formatClock(remaining),
              key: const ValueKey('exercise-current-countdown'),
              style: theme.textTheme.displaySmall,
            ),
          ],
        ),
      ),
    );
  }
}
