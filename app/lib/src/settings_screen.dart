import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:work_rest_core/work_rest_core.dart';

import 'clock.dart';
import 'desktop/desktop_shell.dart';
import 'diagnostics/diagnostics_controller.dart';
import 'diagnostics/diagnostics_screen.dart';
import 'labels.dart';
import 'notifications/reminder_status.dart';

/// Поля экрана настроек. Ключи устойчивы: тесты ищут поля по ним, а не по
/// текстам.
enum _Field {
  workStart('work-start'),
  workEnd('work-end'),
  shortRestInterval('short-rest-interval'),
  shortRestDuration('short-rest-duration'),
  longRestInterval('long-rest-interval'),
  longRestDuration('long-rest-duration'),
  mealStart('meal-start'),
  mealDuration('meal-duration');

  const _Field(this.key);

  final String key;
}

/// Экран настроек. Показывает значения из снимка ядра и отправляет изменённые
/// обратно в движок: диапазоны и тексты отказов — правила ядра, экран их не
/// повторяет и сам ничего не вычисляет.
class SettingsScreen extends StatefulWidget {
  const SettingsScreen({
    super.key,
    required this.engine,
    required this.clock,
    required this.transfer,
    this.onStateChanged,
    this.reminderStatus,
    this.desktop,
    this.diagnostics,
  });

  final WorkDayEngine engine;
  final Clock clock;

  /// Экспорт и импорт документа: ядро решает, что попадает в файл, экран лишь
  /// спрашивает подтверждение и показывает причину отказа.
  final DocumentTransfer transfer;

  /// Вызывается после принятого изменения настроек, чтобы оболочка сохранила
  /// документ ядра.
  final VoidCallback? onStateChanged;

  /// Разрешения напоминаний на платформе. Null — платформа без напоминаний:
  /// переключатели остаются, а строки о разрешениях нет.
  final ReminderStatusSource? reminderStatus;

  /// Возможности Windows: трей и автозапуск. Null или не Windows — строк про
  /// трей нет: на других платформах таких настроек не существует.
  final DesktopPreferences? desktop;

  /// Встроенная диагностика напоминаний; null — кнопка не показывается.
  final DiagnosticsController? diagnostics;

  @override
  State<SettingsScreen> createState() => _SettingsScreenState();
}

class _SettingsScreenState extends State<SettingsScreen> {
  final Map<_Field, TextEditingController> _controllers = {
    for (final field in _Field.values) field: TextEditingController(),
  };

  _Field? _errorField;
  String? _errorText;
  String? _transferError;

  /// Нарушение правил в действующих настройках. Так бывает, если в приложение
  /// попал файл с настройками вне диапазонов: тогда любое сохранение формы
  /// отклоняется, и экран обязан сказать, почему и что с этим делать.
  RejectionReason? _currentViolation;
  bool _notificationsEnabled = true;
  bool _soundEnabled = true;
  bool _strictMode = false;
  bool _minimizeToTray = false;
  bool _launchAtStartup = false;
  String? _desktopError;
  ReminderStatus? _reminderStatus;

  @override
  void initState() {
    super.initState();
    final settings = widget.engine.snapshot(widget.clock.now()).settings;
    _fill(settings);
    _currentViolation = settingsViolation(settings);
    _notificationsEnabled = settings.notificationsEnabled;
    _soundEnabled = settings.soundEnabled;
    _strictMode = settings.strictMode;
    _minimizeToTray = settings.minimizeToTray;
    _launchAtStartup = settings.launchAtStartup;
    unawaited(_refreshReminderStatus());
  }

  /// Действующий строгий режим: без напоминаний он не действует, поэтому
  /// экран показывает не только сохранённый флаг, но и связку с ними.
  bool get _strictModeActive => _strictMode && _notificationsEnabled;

  @override
  void dispose() {
    for (final controller in _controllers.values) {
      controller.dispose();
    }
    super.dispose();
  }

  void _fill(RhythmSettings settings) {
    _controllers[_Field.workStart]!.text = settings.workStart.toString();
    _controllers[_Field.workEnd]!.text = settings.workEnd.toString();
    _controllers[_Field.shortRestInterval]!.text = _minutesText(
      settings.shortRestInterval,
    );
    _controllers[_Field.shortRestDuration]!.text = _secondsText(
      settings.shortRestDuration,
    );
    _controllers[_Field.longRestInterval]!.text = _minutesText(
      settings.longRestInterval,
    );
    _controllers[_Field.longRestDuration]!.text = _minutesText(
      settings.longRestDuration,
    );
    _controllers[_Field.mealStart]!.text = settings.mealStart.toString();
    _controllers[_Field.mealDuration]!.text = _minutesText(
      settings.mealDuration,
    );
  }

  String _text(_Field field) => _controllers[field]!.text;

  void _save() {
    final workStart = _parseClockTime(_text(_Field.workStart));
    if (workStart == null) {
      return _reportFormat(_Field.workStart);
    }
    final workEnd = _parseClockTime(_text(_Field.workEnd));
    if (workEnd == null) {
      return _reportFormat(_Field.workEnd);
    }
    final shortRestInterval = _parseMinutes(_text(_Field.shortRestInterval));
    if (shortRestInterval == null) {
      return _reportFormat(_Field.shortRestInterval);
    }
    final shortRestDuration = _parseSeconds(_text(_Field.shortRestDuration));
    if (shortRestDuration == null) {
      return _reportFormat(_Field.shortRestDuration);
    }
    final longRestInterval = _parseMinutes(_text(_Field.longRestInterval));
    if (longRestInterval == null) {
      return _reportFormat(_Field.longRestInterval);
    }
    final longRestDuration = _parseMinutes(_text(_Field.longRestDuration));
    if (longRestDuration == null) {
      return _reportFormat(_Field.longRestDuration);
    }
    final mealStart = _parseClockTime(_text(_Field.mealStart));
    if (mealStart == null) {
      return _reportFormat(_Field.mealStart);
    }
    final mealDuration = _parseMinutes(_text(_Field.mealDuration));
    if (mealDuration == null) {
      return _reportFormat(_Field.mealDuration);
    }

    final now = widget.clock.now();
    final current = widget.engine.snapshot(now).settings;
    // Формой правятся только ритм и окно, поэтому остальные настройки
    // переносятся из действующих: иначе сохранение формы молча сбросило бы
    // трей и автозапуск.
    final candidate = current.copyWith(
      workStart: workStart,
      workEnd: workEnd,
      shortRestInterval: shortRestInterval,
      shortRestDuration: shortRestDuration,
      longRestInterval: longRestInterval,
      longRestDuration: longRestDuration,
      mealStart: mealStart,
      mealDuration: mealDuration,
    );

    setState(() {
      _errorField = null;
      _errorText = null;
    });
    switch (widget.engine.updateSettings(now, candidate)) {
      case WorkDayCommandAccepted():
        widget.onStateChanged?.call();
        Navigator.of(context).pop();
      case WorkDayCommandRejected(:final reason):
        setState(() {
          _errorField = _fieldFor(reason);
          _errorText = rejectionText(reason);
        });
    }
  }

  Future<void> _reset() async {
    final now = widget.clock.now();
    switch (widget.engine.resetSettings(now)) {
      case WorkDayCommandAccepted():
        // «По умолчанию» возвращает и настройки оболочки: трей включён,
        // автозапуск выключен — приводим систему к тому же состоянию сразу.
        final settings = widget.engine.snapshot(now).settings;
        await widget.desktop?.setCloseToTray(settings.minimizeToTray);
        await widget.desktop?.setLaunchAtStartup(settings.launchAtStartup);
        if (!mounted) {
          return;
        }
        // Умолчания могли отличаться от текущих переключателей: экран не
        // должен показывать прежние значения, если пользователь вернётся.
        setState(() {
          _notificationsEnabled = settings.notificationsEnabled;
          _soundEnabled = settings.soundEnabled;
          _strictMode = settings.strictMode;
          _minimizeToTray = settings.minimizeToTray;
          _launchAtStartup = settings.launchAtStartup;
          _desktopError = null;
        });
        widget.onStateChanged?.call();
        Navigator.of(context).pop();
      case WorkDayCommandRejected(:final reason):
        setState(() {
          _errorField = null;
          _errorText = rejectionText(reason);
        });
    }
  }

  void _reportFormat(_Field field) {
    setState(() {
      _errorField = field;
      _errorText = 'Проверьте формат значения';
    });
  }

  Future<void> _export() async {
    final outcome = await widget.transfer.export(widget.clock.now());
    if (!mounted || outcome is! ExportSaved) {
      return;
    }
    setState(() => _transferError = null);
    // Событие экспорта уже в журнале — сохраняем его на устройстве.
    widget.onStateChanged?.call();
  }

  Future<void> _import() async {
    final selection = await widget.transfer.selectImport();
    if (!mounted) {
      return;
    }
    switch (selection) {
      case ImportCancelled():
        return;
      case ImportRejected(:final message):
        setState(() => _transferError = message);
        return;
      case ImportRead(:final document):
        final confirmed = await showDialog<bool>(
          context: context,
          builder: (context) => AlertDialog(
            key: const ValueKey('import-confirmation'),
            title: const Text('Импорт данных'),
            content: Text(
              'Заменить настройки и журнал событий данными из файла? '
              'В файле событий: ${document.journal.length}. '
              'Идущий рабочий день, отдых и предложение отдыха не изменятся.',
            ),
            actions: [
              TextButton(
                key: const ValueKey('import-cancel'),
                onPressed: () => Navigator.of(context).pop(false),
                child: const Text('Отмена'),
              ),
              FilledButton(
                key: const ValueKey('import-confirm'),
                onPressed: () => Navigator.of(context).pop(true),
                child: const Text('Заменить'),
              ),
            ],
          ),
        );
        if (confirmed != true || !mounted) {
          return;
        }
        switch (widget.transfer.applyImport(widget.clock.now(), document)) {
          case WorkDayCommandAccepted():
            var settings = widget.engine.snapshot(widget.clock.now()).settings;
            var traySatisfied = true;
            // Действующий строгий режим требует запущенного процесса: если
            // импорт его включил, сворачивание в трей применяется сразу.
            if (settings.strictModeActive) {
              traySatisfied = await _ensureTrayForStrictMode(
                settings,
                failureText:
                    'Система не разрешила свернуть окно в трей, '
                    'поэтому строгий режим выключен после импорта',
              );
              if (!mounted) {
                return;
              }
              if (traySatisfied && !settings.minimizeToTray) {
                // Ядро хранит настройку трея: без неё следующий запуск
                // снова открыл бы окно без сворачивания.
                final updated = widget.engine.updateSettings(
                  widget.clock.now(),
                  settings.copyWith(minimizeToTray: true),
                );
                if (updated is WorkDayCommandAccepted) {
                  settings = widget.engine
                      .snapshot(widget.clock.now())
                      .settings;
                }
              } else if (!traySatisfied) {
                // Импортированные настройки не должны молча нарушать
                // требование трея: действующий строгий режим без
                // сворачивания в трей не смог бы работать в фоне, поэтому
                // выключаем его одним обновлением. Напоминания остаются
                // такими, какими пришли в файле.
                final updated = widget.engine.updateSettings(
                  widget.clock.now(),
                  settings.copyWith(strictMode: false),
                );
                if (updated is WorkDayCommandAccepted) {
                  settings = widget.engine
                      .snapshot(widget.clock.now())
                      .settings;
                }
              }
            }
            _fill(settings);
            setState(() {
              _currentViolation = settingsViolation(settings);
              _transferError = null;
              // Импорт заменяет все настройки: локальные зеркала переключателей
              // должны показывать то же, что ядро.
              _notificationsEnabled = settings.notificationsEnabled;
              _soundEnabled = settings.soundEnabled;
              _strictMode = settings.strictMode;
              _minimizeToTray = settings.minimizeToTray;
              _launchAtStartup = settings.launchAtStartup;
              // Отказ уже показан помощником трея; успешный импорт убирает
              // прежнюю ошибку.
              if (traySatisfied) {
                _desktopError = null;
              }
            });
            widget.onStateChanged?.call();
          case WorkDayCommandRejected(:final reason):
            setState(() => _transferError = rejectionText(reason));
        }
    }
  }

  /// Переключатели напоминаний действуют сразу, не дожидаясь «Сохранить»:
  /// ядро перепланирует напоминания в тот же момент.
  ///
  /// Строгий режим — усиленное напоминание, поэтому без напоминаний он не
  /// действует: выключение напоминаний выключает и его, одним обновлением.
  /// Обратное включение при уже сохранённом строгом режиме создаёт
  /// действующий режим, а он на Windows требует свёрнутого в трей окна.
  Future<void> _setNotificationsEnabled(bool value) async {
    final needTray = widget.desktop?.isSupported ?? false;
    final current = widget.engine.snapshot(widget.clock.now()).settings;
    if (value && current.strictMode) {
      final trayReady = await _ensureTrayForStrictMode(
        current.copyWith(notificationsEnabled: true),
        failureText:
            'Система не разрешила свернуть окно в трей, поэтому напоминания '
            'не включены и строгий режим не действует',
      );
      if (!trayReady) {
        // Отказ уже показан на экране: ядро и локальные зеркала не меняются.
        return;
      }
      // Напоминания и трей включаются одним обновлением, чтобы строгий режим
      // не оказался действующим без требуемого сворачивания.
      _applyImmediately(
        (settings) => needTray
            ? settings.copyWith(
                notificationsEnabled: true,
                minimizeToTray: true,
              )
            : settings.copyWith(notificationsEnabled: true),
        () {
          _notificationsEnabled = true;
          if (needTray) {
            _minimizeToTray = true;
          }
          _desktopError = null;
        },
      );
      return;
    }
    _applyImmediately(
      (settings) => value
          ? settings.copyWith(notificationsEnabled: true)
          : settings.copyWith(notificationsEnabled: false, strictMode: false),
      () {
        _notificationsEnabled = value;
        if (!value) {
          _strictMode = false;
        }
      },
    );
  }

  /// Требование трея для действующего строгого режима.
  ///
  /// Пока действует строгий режим, процесс должен пережить закрытие окна,
  /// поэтому окно сворачивается в трей. Правило живёт в одном месте: включение
  /// режима, включение напоминаний при сохранённом режиме и импорт проверяют
  /// его одинаково. Возвращает, выполнено ли требование; отказ показывается
  /// на экране.
  Future<bool> _ensureTrayForStrictMode(
    RhythmSettings settings, {
    required String failureText,
  }) async {
    if (!settings.strictModeActive) {
      return true;
    }
    final desktop = widget.desktop;
    if (!(desktop?.isSupported ?? false)) {
      return true;
    }
    final applied = await desktop!.setCloseToTray(true);
    if (!mounted) {
      return false;
    }
    if (!applied) {
      setState(() => _desktopError = failureText);
      return false;
    }
    return true;
  }

  void _setSoundEnabled(bool value) {
    _applyImmediately(
      (settings) => settings.copyWith(soundEnabled: value),
      () => _soundEnabled = value,
    );
  }

  /// Строгий режим: включение одним обновлением включает напоминания, а на
  /// Windows ещё и сворачивание в трей. Сворачивание сначала применяется к
  /// системе: если она отказала, режим молча не включится — экран покажет
  /// ошибку. Выключение напоминаний и звук на этот переключатель не влияют.
  Future<void> _setStrictMode(bool value) async {
    if (!value) {
      _applyImmediately(
        (settings) => settings.copyWith(strictMode: false),
        () => _strictMode = false,
      );
      return;
    }

    final needTray = widget.desktop?.isSupported ?? false;
    // Включение режима включает и напоминания, поэтому требование трея
    // проверяется по настройкам, которые вот-вот станут действующими.
    final trayReady = await _ensureTrayForStrictMode(
      widget.engine
          .snapshot(widget.clock.now())
          .settings
          .copyWith(strictMode: true, notificationsEnabled: true),
      failureText:
          'Система не разрешила свернуть окно в трей, '
          'поэтому строгий режим не включён',
    );
    if (!trayReady) {
      return;
    }

    _applyImmediately(
      (settings) => needTray
          ? settings.copyWith(
              strictMode: true,
              notificationsEnabled: true,
              minimizeToTray: true,
            )
          : settings.copyWith(strictMode: true, notificationsEnabled: true),
      () {
        _strictMode = true;
        _notificationsEnabled = true;
        if (needTray) {
          _minimizeToTray = true;
        }
        _desktopError = null;
      },
    );
  }

  /// Трей и автозапуск: настройка живёт в ядре, а оболочка применяет её сразу.
  /// Если система не дала применить (например, автозапуск запрещён политикой),
  /// экран говорит об этом честно, а настройка остаётся прежней.
  Future<void> _setMinimizeToTray(bool value) async {
    final applied = await widget.desktop!.setCloseToTray(value);
    if (!mounted) {
      return;
    }
    if (!applied) {
      setState(() => _desktopError = 'Не удалось изменить поведение окна');
      return;
    }
    setState(() => _desktopError = null);
    _applyImmediately(
      (settings) => settings.copyWith(minimizeToTray: value),
      () => _minimizeToTray = value,
    );
  }

  Future<void> _setLaunchAtStartup(bool value) async {
    final applied = await widget.desktop!.setLaunchAtStartup(value);
    if (!mounted) {
      return;
    }
    if (!applied) {
      setState(
        () => _desktopError = value
            ? 'Система не разрешила автозапуск'
            : 'Система не разрешила отключить автозапуск',
      );
      return;
    }
    setState(() => _desktopError = null);
    _applyImmediately(
      (settings) => settings.copyWith(launchAtStartup: value),
      () => _launchAtStartup = value,
    );
  }

  void _applyImmediately(
    RhythmSettings Function(RhythmSettings current) change,
    void Function() applyLocal,
  ) {
    final now = widget.clock.now();
    final current = widget.engine.snapshot(now).settings;
    switch (widget.engine.updateSettings(now, change(current))) {
      case WorkDayCommandAccepted():
        setState(() {
          applyLocal();
          _errorField = null;
          _errorText = null;
        });
        widget.onStateChanged?.call();
      case WorkDayCommandRejected(:final reason):
        setState(() {
          _errorField = null;
          _errorText = rejectionText(reason);
        });
    }
  }

  Future<void> _refreshReminderStatus() async {
    final source = widget.reminderStatus;
    if (source == null) {
      return;
    }
    final status = await source.read();
    if (!mounted) {
      return;
    }
    setState(() => _reminderStatus = status);
  }

  Future<void> _requestExactAlarms() async {
    final source = widget.reminderStatus;
    if (source == null) {
      return;
    }
    final status = await source.requestExactAlarms();
    if (!mounted) {
      return;
    }
    setState(() => _reminderStatus = status);
  }

  Future<void> _requestFullScreenIntent() async {
    final source = widget.reminderStatus;
    if (source == null) {
      return;
    }
    final status = await source.requestFullScreenIntent();
    if (!mounted) {
      return;
    }
    setState(() => _reminderStatus = status);
  }

  Future<void> _openDiagnostics() async {
    final diagnostics = widget.diagnostics;
    if (diagnostics == null) {
      return;
    }
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => DiagnosticsScreen(controller: diagnostics),
      ),
    );
    if (mounted) {
      await _refreshReminderStatus();
    }
  }

  _Field? _fieldFor(RejectionReason reason) => switch (reason) {
    RejectionReason.workWindowStartNotBeforeEnd => _Field.workStart,
    RejectionReason.shortRestIntervalOutOfRange => _Field.shortRestInterval,
    RejectionReason.shortRestDurationOutOfRange => _Field.shortRestDuration,
    RejectionReason.longRestIntervalOutOfRange => _Field.longRestInterval,
    RejectionReason.longRestDurationOutOfRange => _Field.longRestDuration,
    RejectionReason.mealDurationNotPositive => _Field.mealDuration,
    RejectionReason.mealNotInsideWorkWindow => _Field.mealStart,
    _ => null,
  };

  String _label(_Field field) => switch (field) {
    _Field.workStart => 'Начало рабочего окна',
    _Field.workEnd => 'Конец рабочего окна',
    _Field.shortRestInterval => 'Короткий отдых, интервал, мин',
    _Field.shortRestDuration => 'Короткий отдых, длительность, с',
    _Field.longRestInterval => 'Длинный отдых, интервал, мин',
    _Field.longRestDuration => 'Длинный отдых, длительность, мин',
    _Field.mealStart => 'Обед, время',
    _Field.mealDuration => 'Обед, длительность, мин',
  };

  String _hint(_Field field) => switch (field) {
    _Field.workStart || _Field.workEnd || _Field.mealStart => 'ЧЧ:ММ',
    _Field.shortRestInterval => '20–30',
    // Длительность короткого отдыха вводится в секундах: нижняя граница
    // 20 секунд в минутах была бы дробным числом.
    _Field.shortRestDuration => '20–300',
    _Field.longRestInterval => '60–120',
    _Field.longRestDuration => '5–15',
    _Field.mealDuration => 'больше нуля',
  };

  String _minutesText(Duration duration) {
    final seconds = duration.inSeconds;
    if (seconds % Duration.secondsPerMinute == 0) {
      return '${seconds ~/ Duration.secondsPerMinute}';
    }
    final minutes = seconds / Duration.secondsPerMinute;
    return minutes
        .toStringAsFixed(2)
        .replaceFirst(RegExp(r'0+$'), '')
        .replaceFirst(RegExp(r'\.$'), '');
  }

  String _secondsText(Duration duration) {
    final milliseconds = duration.inMilliseconds;
    if (milliseconds % Duration.millisecondsPerSecond == 0) {
      return '${milliseconds ~/ Duration.millisecondsPerSecond}';
    }
    final seconds = milliseconds / Duration.millisecondsPerSecond;
    return seconds
        .toStringAsFixed(2)
        .replaceFirst(RegExp(r'0+$'), '')
        .replaceFirst(RegExp(r'\.$'), '');
  }

  ClockTime? _parseClockTime(String text) {
    final parts = text.trim().split(':');
    if (parts.length != 2) {
      return null;
    }
    final hour = int.tryParse(parts[0]);
    final minute = int.tryParse(parts[1]);
    if (hour == null || minute == null) {
      return null;
    }
    if (hour < 0 || hour > 23 || minute < 0 || minute > 59) {
      return null;
    }
    return ClockTime(hour, minute);
  }

  Duration? _parseMinutes(String text) {
    final minutes = double.tryParse(text.trim().replaceAll(',', '.'));
    if (minutes == null || !minutes.isFinite || minutes.abs() > 1e6) {
      return null;
    }
    return Duration(
      milliseconds: (minutes * Duration.millisecondsPerMinute).round(),
    );
  }

  Duration? _parseSeconds(String text) {
    final seconds = double.tryParse(text.trim().replaceAll(',', '.'));
    if (seconds == null || !seconds.isFinite || seconds.abs() > 1e6) {
      return null;
    }
    return Duration(
      milliseconds: (seconds * Duration.millisecondsPerSecond).round(),
    );
  }

  /// Строки о разрешениях напоминаний: экран честно показывает, что точные
  /// напоминания недоступны, и даёт попросить разрешение.
  List<Widget> _reminderStatusChildren(ThemeData theme) {
    final status = _reminderStatus;
    if (widget.reminderStatus == null || status == null) {
      return const <Widget>[];
    }
    return [
      Text(
        status.exactAlarms
            ? 'Напоминания точные: система будит приложение в назначенную минуту'
            : 'Напоминания неточные: нет разрешения на точные будильники, '
                  'система может задержать их на несколько минут',
        key: const ValueKey('settings-exact-alarms'),
        style: theme.textTheme.bodyMedium,
      ),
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
      if (status.fullScreenIntent != FullScreenIntentPermission.unknown) ...[
        const SizedBox(height: 4),
        Text(
          status.fullScreenIntent == FullScreenIntentPermission.granted
              ? 'Строгий режим сможет разбудить заблокированный экран: '
                    'разрешение на полноэкранные уведомления выдано'
              : 'Строгий режим не сможет разбудить заблокированный экран: '
                    'нет разрешения на полноэкранные уведомления',
          key: const ValueKey('settings-full-screen-intent'),
          style:
              status.fullScreenIntent == FullScreenIntentPermission.granted
              ? theme.textTheme.bodyMedium
              : theme.textTheme.bodyMedium?.copyWith(
                  color: theme.colorScheme.error,
                ),
        ),
      ],
      if (status.fullScreenIntent == FullScreenIntentPermission.denied) ...[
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
      if (defaultTargetPlatform == TargetPlatform.android) ...[
        const SizedBox(height: 4),
        Text(
          'На realme, Xiaomi и других прошивках отдельно разрешите автозапуск, '
          'фоновую активность и показ уведомлений на экране блокировки.',
          key: const ValueKey('settings-oem-background-hint'),
          style: theme.textTheme.bodyMedium,
        ),
      ],
    ];
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Scaffold(
      appBar: AppBar(title: const Text('Настройки')),
      body: Center(
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 480),
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (_currentViolation != null) ...[
                  Text(
                    'Текущие настройки недопустимы: '
                    '${rejectionText(_currentViolation!)}. '
                    'Пока значение не исправлено, сохранение отклоняется; '
                    '«По умолчанию» вернёт исходные значения.',
                    key: const ValueKey('settings-current-invalid'),
                    style: theme.textTheme.bodyMedium?.copyWith(
                      color: theme.colorScheme.error,
                    ),
                  ),
                  const SizedBox(height: 16),
                ],
                SwitchListTile(
                  key: const ValueKey('settings-notifications'),
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Напоминания'),
                  subtitle: const Text('Уведомление, когда пора отдохнуть'),
                  value: _notificationsEnabled,
                  onChanged: _setNotificationsEnabled,
                ),
                SwitchListTile(
                  key: const ValueKey('settings-sound'),
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Звук напоминаний'),
                  subtitle: const Text('Выключенный звук не мешает окружающим'),
                  value: _soundEnabled,
                  onChanged: _setSoundEnabled,
                ),
                SwitchListTile(
                  key: const ValueKey('settings-strict-mode'),
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Строгий режим'),
                  subtitle: const Text(
                    'Через 15 секунд предложенный отдых начнётся сам: '
                    'приложение выйдет на передний план и удержит внимание '
                    'на отдыхе в пределах возможностей системы',
                  ),
                  value: _strictMode,
                  onChanged: _setStrictMode,
                ),
                ..._reminderStatusChildren(theme),
                if (widget.diagnostics != null) ...[
                  const SizedBox(height: 8),
                  OutlinedButton.icon(
                    key: const ValueKey('settings-diagnostics'),
                    onPressed: _openDiagnostics,
                    icon: const Icon(Icons.health_and_safety_outlined),
                    label: const Text('Диагностика напоминаний'),
                  ),
                ],
                if (widget.desktop?.isSupported ?? false) ...[
                  const Divider(),
                  SwitchListTile(
                    key: const ValueKey('settings-minimize-to-tray'),
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Сворачивать в трей'),
                    subtitle: Text(
                      _strictModeActive
                          ? 'Строгому режиму нужен запущенный процесс, '
                                'поэтому окно сворачивается в трей. Чтобы '
                                'изменить, выключите строгий режим'
                          : 'Выключено: крестик закрывает приложение. '
                                'Включено: свёрнутое или закрытое окно '
                                'прячется в трей, ритм и напоминания '
                                'продолжаются, а значок живёт в области '
                                'уведомлений — если его не видно, откройте '
                                '«Показать скрытые значки» на панели задач',
                    ),
                    value: _strictModeActive || _minimizeToTray,
                    onChanged: _strictModeActive ? null : _setMinimizeToTray,
                  ),
                  SwitchListTile(
                    key: const ValueKey('settings-launch-at-startup'),
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Запускать вместе с системой'),
                    subtitle: const Text(
                      'Приложение стартует автоматически при входе в Windows. '
                      'Без автозапуска после перезагрузки строгий режим не '
                      'работает, пока приложение не запустят вручную',
                    ),
                    value: _launchAtStartup,
                    onChanged: _setLaunchAtStartup,
                  ),
                  if (_desktopError != null)
                    Text(
                      _desktopError!,
                      key: const ValueKey('settings-desktop-error'),
                      style: theme.textTheme.bodyMedium?.copyWith(
                        color: theme.colorScheme.error,
                      ),
                    ),
                ],
                const SizedBox(height: 16),
                for (final field in _Field.values) ...[
                  TextField(
                    key: ValueKey('settings-${field.key}'),
                    controller: _controllers[field],
                    decoration: InputDecoration(
                      labelText: _label(field),
                      helperText: _hint(field),
                    ),
                  ),
                  if (_errorField == field) ...[
                    const SizedBox(height: 4),
                    Text(
                      _errorText!,
                      key: ValueKey('settings-error-${field.key}'),
                      style: theme.textTheme.bodyMedium?.copyWith(
                        color: theme.colorScheme.error,
                      ),
                    ),
                  ],
                  const SizedBox(height: 16),
                ],
                if (_errorField == null && _errorText != null) ...[
                  Text(
                    _errorText!,
                    key: const ValueKey('settings-error'),
                    style: theme.textTheme.bodyMedium?.copyWith(
                      color: theme.colorScheme.error,
                    ),
                  ),
                  const SizedBox(height: 16),
                ],
                FilledButton(
                  key: const ValueKey('settings-save'),
                  onPressed: _save,
                  child: const Text('Сохранить'),
                ),
                const SizedBox(height: 12),
                OutlinedButton(
                  key: const ValueKey('settings-defaults'),
                  onPressed: _reset,
                  child: const Text('По умолчанию'),
                ),
                const SizedBox(height: 24),
                Text('Данные', style: theme.textTheme.titleMedium),
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  key: const ValueKey('settings-export'),
                  onPressed: _export,
                  icon: const Icon(Icons.upload_file),
                  label: const Text('Экспорт в файл'),
                ),
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  key: const ValueKey('settings-import'),
                  onPressed: _import,
                  icon: const Icon(Icons.download),
                  label: const Text('Импорт из файла'),
                ),
                if (_transferError != null) ...[
                  const SizedBox(height: 12),
                  Text(
                    _transferError!,
                    key: const ValueKey('settings-transfer-error'),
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
