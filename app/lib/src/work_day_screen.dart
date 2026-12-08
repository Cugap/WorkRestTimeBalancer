import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:work_rest_core/work_rest_core.dart';

import 'clock.dart';
import 'diagnostics/diagnostics_controller.dart';
import 'labels.dart';
import 'desktop/desktop_shell.dart';
import 'notifications/reminder_status.dart';
import 'rest_screen.dart';
import 'screen_ticker.dart';
import 'settings_screen.dart';

/// Главный экран: показывает снимок ядра и отправляет команды.
class WorkDayScreen extends StatefulWidget {
  const WorkDayScreen({
    super.key,
    required this.engine,
    required this.clock,
    required this.transfer,
    this.onStateChanged,
    this.onRestScreenOpened,
    this.onRestScreenClosed,
    this.reminderStatus,
    this.desktop,
    this.strictHoldSupported = false,
    this.diagnostics,
  });

  final WorkDayEngine engine;
  final Clock clock;

  /// Экспорт и импорт документа; экран настроек открывает их оттуда.
  final DocumentTransfer transfer;

  /// Вызывается после каждого принятого изменения состояния: оболочка
  /// сохраняет документ ядра. Экран о хранилище ничего не знает.
  final VoidCallback? onStateChanged;

  /// Экран отдыха открыт этим маршрутом: оболочка перестаёт считать, что его
  /// нужно открыть тикером, и не переоткрывает его после закрытия.
  final VoidCallback? onRestScreenOpened;

  /// Маршрут экрана отдыха закрыт. Оболочка снова считает экран закрытым и
  /// сверяет удержание экрана с новой фазой, даже если отдых закончился сам
  /// и команд не было.
  final VoidCallback? onRestScreenClosed;

  /// Источник состояния разрешений напоминаний: экран настроек показывает его
  /// как есть. Null — платформа без напоминаний.
  final ReminderStatusSource? reminderStatus;

  /// Возможности Windows: трей и автозапуск. Null — платформа без них.
  final DesktopPreferences? desktop;

  /// Платформа удерживает окно на строгом отдыхе (Windows). Тогда экран,
  /// открытый при действующем строгом режиме, блокирует закрытие, пока идёт
  /// отдых.
  final bool strictHoldSupported;

  /// Встроенная диагностика напоминаний; null — экран настроек без неё.
  final DiagnosticsController? diagnostics;

  @override
  State<WorkDayScreen> createState() => _WorkDayScreenState();
}

class _WorkDayScreenState extends State<WorkDayScreen>
    with ScreenTicker<WorkDayScreen> {
  late WorkDaySnapshot _snapshot;
  RejectionReason? _rejection;

  /// Разрешения и доступы напоминаний на момент последнего чтения.
  ReminderStatus? _reminderStatus;
  late final AppLifecycleListener _capabilityLifecycle;

  @override
  void initState() {
    _snapshot = widget.engine.snapshot(widget.clock.now());
    _seenEvents = _snapshot.events.length;
    super.initState();
    // Возврат из системных настроек — повод перечитать доступы: человек мог
    // выдать разрешение, пока приложение было в фоне.
    _capabilityLifecycle = AppLifecycleListener(
      onResume: () => unawaited(_loadReminderStatus()),
    );
    WidgetsBinding.instance.addPostFrameCallback((_) {
      unawaited(_loadReminderStatus());
    });
  }

  @override
  void dispose() {
    _capabilityLifecycle.dispose();
    super.dispose();
  }

  /// Прочитать доступы напоминаний: они нужны значку на главном экране.
  Future<void> _loadReminderStatus() async {
    final source = widget.reminderStatus;
    if (source == null) {
      return;
    }
    try {
      final status = await source.read();
      if (mounted) {
        setState(() => _reminderStatus = status);
      }
    } on Object catch (error) {
      debugPrint('work day: cannot read reminder status: $error');
    }
  }

  /// Сколько событий журнала уже сохранено: тик, дописавший событие, просит
  /// оболочку сохранить документ.
  late int _seenEvents;

  @override
  void refresh() {
    final snapshot = widget.engine.snapshot(widget.clock.now());
    if (snapshot.events.length != _seenEvents) {
      _seenEvents = snapshot.events.length;
      widget.onStateChanged?.call();
    }
    setState(() => _snapshot = snapshot);
  }

  void _dispatchCommand(WorkDayCommand command) {
    final now = widget.clock.now();
    final result = switch (command) {
      WorkDayCommand.start => widget.engine.startWorkDay(now),
      WorkDayCommand.pause => widget.engine.pause(now),
      WorkDayCommand.resume => widget.engine.resume(now),
      WorkDayCommand.finish => widget.engine.finishWorkDay(now),
      WorkDayCommand.startRest => widget.engine.startRest(now),
      WorkDayCommand.finishRest => widget.engine.finishRest(now),
      WorkDayCommand.skipRest => widget.engine.skipRest(now),
      WorkDayCommand.postponeRest => widget.engine.postponeRest(now),
      WorkDayCommand.startMeal => widget.engine.startMeal(now),
    };

    setState(() {
      _rejection = switch (result) {
        WorkDayCommandAccepted() => null,
        WorkDayCommandRejected(:final reason) => reason,
      };
      _snapshot = widget.engine.snapshot(now);
      _seenEvents = _snapshot.events.length;
    });
    if (result is WorkDayCommandAccepted) {
      widget.onStateChanged?.call();
    }
  }

  Future<void> _openRestScreen() async {
    // Свежий снимок: настройка могла включиться, пока экран показывал старые
    // данные. Признак удержания относится ко всему строгому предложению и
    // отдыху, а не только к идущему отдыху: экран, открытый в предложении,
    // станет удержанным, когда автостарт начнёт отдых.
    final snapshot = widget.engine.snapshot(widget.clock.now());
    widget.onRestScreenOpened?.call();
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => RestScreen(
          engine: widget.engine,
          clock: widget.clock,
          onStateChanged: widget.onStateChanged,
          hold:
              widget.strictHoldSupported &&
              snapshot.settings.strictModeActive,
        ),
      ),
    );
    if (mounted) {
      refresh();
    }
    widget.onRestScreenClosed?.call();
  }

  Future<void> _openSettingsScreen() async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => SettingsScreen(
          engine: widget.engine,
          clock: widget.clock,
          transfer: widget.transfer,
          onStateChanged: widget.onStateChanged,
          reminderStatus: widget.reminderStatus,
          desktop: widget.desktop,
          diagnostics: widget.diagnostics,
        ),
      ),
    );
    if (mounted) {
      refresh();
      unawaited(_loadReminderStatus());
    }
  }

  /// Доступы, которых не хватает действующему строгому режиму. Проверяются
  /// только те, которые приложение умеет читать; автозапуск и показ на замке
  /// остаются ручной проверкой.
  List<_CapabilityProblem> _capabilityProblems(WorkDaySnapshot snapshot) {
    final status = _reminderStatus;
    if (status == null || !snapshot.settings.strictModeActive) {
      return const <_CapabilityProblem>[];
    }
    final source = widget.reminderStatus;
    return [
      if (!status.notificationsAllowed)
        const _CapabilityProblem(
          id: 'notifications',
          title: 'Уведомления запрещены',
          consequence:
              'Напоминания не приходят, поэтому строгий режим не сможет '
              'предложить отдых. Разрешите уведомления в настройках Android.',
        ),
      if (!status.exactAlarms)
        _CapabilityProblem(
          id: 'exactAlarms',
          title: 'Нет точных будильников',
          consequence:
              'Система может задержать напоминание, и отдых начнётся не вовремя.',
          request: source?.requestExactAlarms,
        ),
      if (status.fullScreenIntent == FullScreenIntentPermission.denied)
        _CapabilityProblem(
          id: 'fullScreenIntent',
          title: 'Нет полноэкранных уведомлений',
          consequence:
              'Строгий режим не разбудит заблокированный экран: останется '
              'только обычное уведомление.',
          request: source?.requestFullScreenIntent,
        ),
      if (status.batteryOptimizationsIgnored == false)
        const _CapabilityProblem(
          id: 'battery',
          title: 'Включена оптимизация батареи',
          consequence:
              'Система может заморозить приложение в фоне, и отдых не начнётся '
              'сам. Отключите оптимизацию для приложения в настройках батареи.',
        ),
    ];
  }

  Future<void> _showCapabilityProblems(List<_CapabilityProblem> problems) {
    return showDialog<void>(
      context: context,
      builder: (dialogContext) {
        final theme = Theme.of(dialogContext);
        return AlertDialog(
          title: const Text('Строгому режиму не хватает доступов'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                for (final problem in problems) ...[
                  Text(problem.title, style: theme.textTheme.titleSmall),
                  const SizedBox(height: 4),
                  Text(problem.consequence, style: theme.textTheme.bodyMedium),
                  if (problem.request != null) ...[
                    const SizedBox(height: 4),
                    Align(
                      alignment: Alignment.centerLeft,
                      child: TextButton(
                        key: ValueKey('capability-request-${problem.id}'),
                        onPressed: () {
                          Navigator.of(dialogContext).pop();
                          unawaited(_requestCapability(problem.request!));
                        },
                        child: const Text('Разрешить'),
                      ),
                    ),
                  ],
                  const SizedBox(height: 16),
                ],
                if (defaultTargetPlatform == TargetPlatform.android) ...[
                  const Divider(),
                  const Text(
                    'Если разрешения выданы, проверьте на телефоне автозапуск и '
                    'фоновую активность, показ уведомлений на экране блокировки '
                    'и оптимизацию батареи: на realme, Xiaomi и других '
                    'прошивках это отдельные настройки.',
                    key: ValueKey('capability-oem-hint'),
                  ),
                ],
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(),
              child: const Text('Закрыть'),
            ),
          ],
        );
      },
    );
  }

  Future<void> _requestCapability(
    Future<ReminderStatus> Function() request,
  ) async {
    try {
      final status = await request();
      if (mounted) {
        setState(() => _reminderStatus = status);
      }
    } on Object catch (error) {
      debugPrint('work day: cannot request capability: $error');
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final snapshot = _snapshot;
    final problems = _capabilityProblems(snapshot);

    return Scaffold(
      appBar: AppBar(
        title: const Text('Рабочий день'),
        actions: [
          if (problems.isNotEmpty)
            IconButton(
              key: const ValueKey('strict-capability-warning'),
              onPressed: () => _showCapabilityProblems(problems),
              tooltip: 'Строгому режиму не хватает доступов',
              icon: Icon(
                Icons.warning_amber,
                color: theme.colorScheme.error,
              ),
            ),
          TextButton.icon(
            key: const ValueKey('open-settings-screen'),
            onPressed: _openSettingsScreen,
            icon: const Icon(Icons.tune),
            label: const Text('Настройки'),
          ),
        ],
      ),
      body: Center(
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 480),
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(
                  phaseTitle(snapshot.phase),
                  key: ValueKey('phase-${snapshot.phase.name}'),
                  style: theme.textTheme.headlineMedium,
                  textAlign: TextAlign.center,
                ),
                if (snapshot.restKind != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    restKindLabel(snapshot.restKind!),
                    key: const ValueKey('rest-kind'),
                    style: theme.textTheme.titleMedium,
                    textAlign: TextAlign.center,
                  ),
                ],
                if (snapshot.untilAutoStart != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    strictAutoStartText(snapshot.untilAutoStart!),
                    key: const ValueKey('strict-countdown'),
                    style: theme.textTheme.bodyLarge?.copyWith(
                      color: theme.colorScheme.primary,
                    ),
                    textAlign: TextAlign.center,
                  ),
                ],
                const SizedBox(height: 24),
                if (snapshot.remainingRest != null) ...[
                  Text(
                    formatClock(snapshot.remainingRest!),
                    key: const ValueKey('rest-countdown'),
                    style: theme.textTheme.displaySmall,
                    textAlign: TextAlign.center,
                  ),
                  const SizedBox(height: 16),
                ],
                if (snapshot.untilNextRest != null) ...[
                  Text(
                    'До следующего отдыха: '
                    '${formatClock(snapshot.untilNextRest!)}',
                    key: const ValueKey('next-rest-countdown'),
                    style: theme.textTheme.bodyLarge,
                  ),
                  const SizedBox(height: 8),
                ],
                if (snapshot.phase == WorkDayPhase.restOffered) ...[
                  Text(
                    snapshot.remainingPostponements == 0
                        ? 'Отложить отдых больше нельзя'
                        : 'Можно отложить ещё: '
                              '${snapshot.remainingPostponements}',
                    key: const ValueKey('postponements-left'),
                    style: theme.textTheme.bodyLarge,
                  ),
                  const SizedBox(height: 8),
                ],
                Text(
                  'До конца рабочего окна: '
                  '${formatHoursMinutes(snapshot.remainingInWorkWindow)}',
                  style: theme.textTheme.bodyLarge,
                ),
                const SizedBox(height: 8),
                Text(
                  'Отработано: '
                  '${formatHoursMinutes(snapshot.worked)}',
                  style: theme.textTheme.bodyLarge,
                ),
                const SizedBox(height: 32),
                Wrap(
                  spacing: 12,
                  runSpacing: 12,
                  alignment: WrapAlignment.center,
                  children: [
                    for (final command in snapshot.availableCommands)
                      FilledButton(
                        key: ValueKey('command-${command.name}'),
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
                if (snapshot.phase == WorkDayPhase.restOffered ||
                    snapshot.phase == WorkDayPhase.resting) ...[
                  const SizedBox(height: 16),
                  OutlinedButton.icon(
                    key: const ValueKey('open-rest-screen'),
                    onPressed: _openRestScreen,
                    icon: const Icon(Icons.self_improvement),
                    label: const Text('Экран отдыха'),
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
    );
  }
}

/// Одна нехватка доступа: что не так, к чему приводит и как это исправить.
final class _CapabilityProblem {
  const _CapabilityProblem({
    required this.id,
    required this.title,
    required this.consequence,
    this.request,
  });

  final String id;
  final String title;
  final String consequence;

  /// Запрос разрешения у системы; null — исправляется вручную.
  final Future<ReminderStatus> Function()? request;
}
