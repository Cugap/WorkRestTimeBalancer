import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../labels.dart';
import '../notifications/reminder_status.dart';
import 'diagnostics_controller.dart';

/// Встроенная диагностика напоминаний и строгого режима.
///
/// Экран нужен там, где нет adb и консоли: он показывает, что запланировано,
/// какие доступы выданы, просыпался ли фоновый тикер, и позволяет проверить
/// пробуждение экрана тестовым уведомлением. Журнал переживает перезапуск.
class DiagnosticsScreen extends StatefulWidget {
  const DiagnosticsScreen({super.key, required this.controller});

  final DiagnosticsController controller;

  @override
  State<DiagnosticsScreen> createState() => _DiagnosticsScreenState();
}

class _DiagnosticsScreenState extends State<DiagnosticsScreen> {
  DiagnosticsSnapshot? _snapshot;
  bool _loading = true;
  bool _testScheduled = false;

  @override
  void initState() {
    super.initState();
    _refresh();
  }

  Future<void> _refresh() async {
    if (mounted) {
      setState(() => _loading = true);
    }
    final snapshot = await widget.controller.snapshot();
    if (!mounted) {
      return;
    }
    setState(() {
      _snapshot = snapshot;
      _loading = false;
    });
  }

  Future<void> _scheduleTest(Duration delay) async {
    final scheduled = await widget.controller.scheduleTestNotification(
      delay: delay,
    );
    if (!mounted) {
      return;
    }
    setState(() => _testScheduled = scheduled);
    await _refresh();
    if (!mounted || !scheduled) {
      return;
    }
    final label = delay.inMinutes >= 1
        ? '${delay.inMinutes} мин'
        : '${delay.inSeconds} с';
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          'Уведомление через $label. Заблокируйте телефон и ждите.',
        ),
      ),
    );
  }

  Future<void> _copyLog() async {
    final text = [
      for (final entry in widget.controller.log.entries.reversed)
        '${_dateTime(entry.at)} ${entry.message}',
    ].join('\n');
    await Clipboard.setData(ClipboardData(text: text));
    if (!mounted) {
      return;
    }
    ScaffoldMessenger.of(context)
        .showSnackBar(const SnackBar(content: Text('Журнал скопирован')));
  }

  Future<void> _clearLog() async {
    await widget.controller.clearLog();
    await _refresh();
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final snapshot = _snapshot;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Диагностика'),
        actions: [
          IconButton(
            key: const ValueKey('diagnostics-refresh'),
            onPressed: _refresh,
            tooltip: 'Обновить',
            icon: const Icon(Icons.refresh),
          ),
        ],
      ),
      body: _loading && snapshot == null
          ? const Center(child: CircularProgressIndicator())
          : ListView(
              padding: const EdgeInsets.all(24),
              children: [
                if (snapshot == null)
                  const Text('Не удалось собрать состояние')
                else ...[
                  _section(theme, 'Состояние', [
                    _line(
                      theme,
                      'Фаза: ${phaseTitle(snapshot.day.phase)}',
                      key: const ValueKey('diagnostics-phase'),
                    ),
                    _line(
                      theme,
                      'Строгий режим: '
                      '${snapshot.day.settings.strictModeActive ? 'действует' : 'не действует'}',
                    ),
                    _line(
                      theme,
                      'Напоминания в приложении: '
                      '${snapshot.day.settings.notificationsEnabled ? 'включены' : 'выключены'}',
                    ),
                    if (snapshot.day.untilNextRest != null)
                      _line(
                        theme,
                        'До следующего отдыха: '
                        '${formatClock(snapshot.day.untilNextRest!)}',
                      ),
                    if (snapshot.day.untilAutoStart != null)
                      _line(
                        theme,
                        'До автостарта: '
                        '${formatClock(snapshot.day.untilAutoStart!)}',
                      ),
                  ]),
                  _section(theme, 'Доступы', [
                    ..._permissionLines(theme, snapshot.permissions),
                  ]),
                  _section(theme, 'Напоминания', [
                    _line(
                      theme,
                      'Плагин: '
                      '${snapshot.notificationsReady ? 'готов' : 'не готов'}',
                      key: const ValueKey('diagnostics-notifications-ready'),
                    ),
                    _line(
                      theme,
                      'Последняя раскладка: '
                      '${_precision(snapshot.plannedExactAlarms)}',
                    ),
                    _line(
                      theme,
                      'Запланировано сейчас: '
                      '${snapshot.scheduledReminders.length}',
                      key: const ValueKey('diagnostics-scheduled'),
                    ),
                    for (final entry
                        in snapshot.scheduledReminders.entries.toList()
                          ..sort((a, b) => a.value.compareTo(b.value)))
                      Padding(
                        padding: const EdgeInsets.only(left: 12, top: 2),
                        child: Text(
                          '${_dateTime(entry.value)} · номер ${entry.key}',
                          style: theme.textTheme.bodySmall,
                        ),
                      ),
                    const SizedBox(height: 4),
                    Text(
                      'Список относится к текущему запуску: после перезапуска '
                      'приложение заново записывает раскладку.',
                      style: theme.textTheme.bodySmall,
                    ),
                  ]),
                  _section(theme, 'Фоновый тикер', [
                    _line(
                      theme,
                      'Тикер: '
                      '${snapshot.tickerRunning ? 'работает' : 'не работает'}',
                      key: const ValueKey('diagnostics-ticker'),
                    ),
                    _line(
                      theme,
                      'Последний раз просыпался: '
                      '${_lastTickText(snapshot.lastTickAt)}',
                    ),
                    const SizedBox(height: 4),
                    Text(
                      'Если день идёт, а тикер не работает или последний раз '
                      'просыпался давно, система заморозила приложение: '
                      'строгий отдых сам не начнётся.',
                      style: theme.textTheme.bodySmall,
                    ),
                  ]),
                  _section(theme, 'Проверка пробуждения', [
                    const Text(
                      'Нажмите кнопку, заблокируйте телефон и дождитесь '
                      'уведомления. Экран должен загореться и показать '
                      'приложение поверх блокировки — так же, как на отдыхе. '
                      'Тест через 2 минуты проверяет случай, когда приложение '
                      'уже давно в фоне: оставьте строгий режим включённым.',
                    ),
                    const SizedBox(height: 8),
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        FilledButton(
                          key: const ValueKey('diagnostics-test-notification'),
                          onPressed: () =>
                              _scheduleTest(const Duration(seconds: 10)),
                          child: const Text('Через 10 секунд'),
                        ),
                        OutlinedButton(
                          key: const ValueKey(
                            'diagnostics-test-notification-long',
                          ),
                          onPressed: () =>
                              _scheduleTest(const Duration(minutes: 2)),
                          child: const Text('Через 2 минуты'),
                        ),
                      ],
                    ),
                    if (_testScheduled) ...[
                      const SizedBox(height: 8),
                      Text(
                        'Тест запланирован. Не меняйте состояние рабочего дня '
                        'до его срабатывания.',
                        key: const ValueKey('diagnostics-test-scheduled'),
                        style: theme.textTheme.bodyMedium,
                      ),
                    ],
                  ]),
                  _section(theme, 'Журнал', [
                    Row(
                      children: [
                        TextButton.icon(
                          key: const ValueKey('diagnostics-copy-log'),
                          onPressed: _copyLog,
                          icon: const Icon(Icons.copy),
                          label: const Text('Копировать'),
                        ),
                        TextButton.icon(
                          key: const ValueKey('diagnostics-clear-log'),
                          onPressed: _clearLog,
                          icon: const Icon(Icons.delete_outline),
                          label: const Text('Очистить'),
                        ),
                      ],
                    ),
                    if (snapshot.entries.isEmpty)
                      const Text('Записей пока нет.')
                    else
                      for (final entry in snapshot.entries.reversed)
                        Padding(
                          padding: const EdgeInsets.symmetric(vertical: 2),
                          child: Text(
                            '${_time(entry.at)}  ${entry.message}',
                            style: theme.textTheme.bodySmall,
                          ),
                        ),
                  ]),
                ],
              ],
            ),
    );
  }

  List<Widget> _permissionLines(ThemeData theme, ReminderStatus? status) {
    if (status == null) {
      return [_line(theme, 'Доступы: прочитать не удалось')];
    }
    final notifications = _line(
      theme,
      'Уведомления: '
      '${status.notificationsAllowed ? 'разрешены' : 'запрещены'}',
      key: const ValueKey('diagnostics-notifications'),
    );
    if (status.onlyWhileRunning) {
      // На Linux нет системных будильников и запросов разрешений Android:
      // «точные будильники: есть» здесь вводило бы в заблуждение.
      return [
        notifications,
        _line(
          theme,
          'Напоминания работают только при запущенном приложении',
          key: const ValueKey('diagnostics-only-while-running'),
        ),
      ];
    }
    return [
      notifications,
      _line(
        theme,
        'Точные будильники: '
        '${status.exactAlarms ? 'есть' : 'нет'}',
        key: const ValueKey('diagnostics-exact-alarms'),
      ),
      _line(
        theme,
        'Полноэкранные уведомления: ${status.fullScreenIntent.label}',
        key: const ValueKey('diagnostics-full-screen-intent'),
      ),
      _line(
        theme,
        'Оптимизация батареи: '
        '${switch (status.batteryOptimizationsIgnored) {
          true => 'отключена',
          false => 'включена',
          null => 'неизвестно',
        }}',
        key: const ValueKey('diagnostics-battery'),
      ),
    ];
  }

  Widget _section(ThemeData theme, String title, List<Widget> children) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 24),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(title, style: theme.textTheme.titleMedium),
          const SizedBox(height: 8),
          ...children,
        ],
      ),
    );
  }

  Widget _line(ThemeData theme, String text, {Key? key}) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 2),
    child: Text(text, key: key, style: theme.textTheme.bodyMedium),
  );

  static String _precision(bool? exact) => switch (exact) {
    true => 'точная',
    false => 'неточная',
    null => 'ещё не записана',
  };

  static String _lastTickText(DateTime? at) {
    if (at == null) {
      return 'ещё не просыпался';
    }
    final gap = DateTime.now().difference(at);
    final ago = gap.inMinutes >= 1
        ? '${gap.inMinutes} мин назад'
        : '${gap.inSeconds} с назад';
    return '${_dateTime(at)} ($ago)';
  }

  static String _time(DateTime at) =>
      '${_two(at.hour)}:${_two(at.minute)}:${_two(at.second)}';

  static String _dateTime(DateTime at) =>
      '${_two(at.day)}.${_two(at.month)} ${_time(at)}';

  static String _two(int value) => value.toString().padLeft(2, '0');
}
