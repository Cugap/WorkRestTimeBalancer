import 'dart:async';

import 'package:flutter/material.dart';

import '../notifications/reminder_status.dart';

/// Строки о разрешениях напоминаний и строгого режима.
///
/// Отдельный виджет: экран настроек не должен меняться из-за каждой новой
/// подписи или разрешения. Состояние перечитывается после возврата из
/// диагностики, потому что человек мог выдать разрешение, пока экран был
/// закрыт.
class ReminderPermissionsSection extends StatefulWidget {
  const ReminderPermissionsSection({super.key, required this.source});

  final ReminderStatusSource source;

  @override
  State<ReminderPermissionsSection> createState() =>
      ReminderPermissionsSectionState();
}

class ReminderPermissionsSectionState
    extends State<ReminderPermissionsSection> {
  ReminderStatus? _status;

  @override
  void initState() {
    super.initState();
    unawaited(refresh());
  }

  /// Перечитать разрешения.
  Future<void> refresh() async {
    final status = await widget.source.read();
    if (!mounted) {
      return;
    }
    setState(() => _status = status);
  }

  Future<void> _requestExactAlarms() async {
    final status = await widget.source.requestExactAlarms();
    if (!mounted) {
      return;
    }
    setState(() => _status = status);
  }

  Future<void> _requestFullScreenIntent() async {
    final status = await widget.source.requestFullScreenIntent();
    if (!mounted) {
      return;
    }
    setState(() => _status = status);
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final status = _status;
    if (status == null) {
      return const SizedBox.shrink();
    }
    // На Linux напоминаний после выхода приложения нет, поэтому обещать
    // точный системный будильник и показывать запросы разрешений Android
    // нечестно: платформа сообщает об этом флагом onlyWhileRunning.
    final onlyWhileRunning = status.onlyWhileRunning;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          onlyWhileRunning
              ? 'Напоминания приходят, пока приложение запущено: после выхода '
                    'приложения оно не напомнит'
              : status.exactAlarms
              ? 'Напоминания точные: система будит приложение в назначенную минуту'
              : 'Напоминания неточные: нет разрешения на точные будильники, '
                    'система может задержать их на несколько минут',
          key: const ValueKey('settings-exact-alarms'),
          style: theme.textTheme.bodyMedium,
        ),
        if (!onlyWhileRunning) ...[
          if (!status.notificationsAllowed) ...[
            const SizedBox(height: 4),
            Text(
              'Уведомления приложения запрещены в системе',
              key: const ValueKey('settings-notifications-blocked'),
              style: theme.textTheme.bodyMedium?.copyWith(
                color: theme.colorScheme.error,
              ),
            ),
          ],
          if (status.fullScreenIntent.explanation != null) ...[
            const SizedBox(height: 4),
            Text(
              status.fullScreenIntent.explanation!,
              key: const ValueKey('settings-full-screen-intent'),
              style: status.fullScreenIntent.isGranted
                  ? theme.textTheme.bodyMedium
                  : theme.textTheme.bodyMedium?.copyWith(
                      color: theme.colorScheme.error,
                    ),
            ),
          ],
          if (status.fullScreenIntent.isDenied) ...[
            const SizedBox(height: 4),
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton(
                key: const ValueKey('settings-request-full-screen-intent'),
                onPressed: _requestFullScreenIntent,
                child: const Text('Разрешить полноэкранные уведомления'),
              ),
            ),
          ],
          if (!status.exactAlarms) ...[
            const SizedBox(height: 4),
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton(
                key: const ValueKey('settings-request-exact-alarms'),
                onPressed: _requestExactAlarms,
                child: const Text('Разрешить точные напоминания'),
              ),
            ),
          ],
          if (status.batteryOptimizationsIgnored != null) ...[
            const SizedBox(height: 4),
            Text(
              status.batteryOptimizationsIgnored!
                  ? 'Оптимизация батареи отключена: система не замораживает '
                        'приложение в фоне'
                  : 'Оптимизация батареи включена: система может заморозить '
                        'приложение в фоне, и отдых не начнётся сам. Настройки → '
                        'Батарея → Без ограничений',
              key: const ValueKey('settings-battery-optimization'),
              style: status.batteryOptimizationsIgnored!
                  ? theme.textTheme.bodyMedium
                  : theme.textTheme.bodyMedium?.copyWith(
                      color: theme.colorScheme.error,
                    ),
            ),
          ],
          if (status.oemBackgroundHint) ...[
            const SizedBox(height: 4),
            Text(
              'На realme, Xiaomi и других прошивках отдельно разрешите '
              'автозапуск, фоновую активность и показ уведомлений на экране '
              'блокировки.',
              key: const ValueKey('settings-oem-background-hint'),
              style: theme.textTheme.bodyMedium,
            ),
          ],
        ],
      ],
    );
  }
}
