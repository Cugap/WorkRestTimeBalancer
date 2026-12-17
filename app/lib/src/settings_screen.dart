import 'package:flutter/material.dart';
import 'package:work_rest_core/work_rest_core.dart';

import 'clock.dart';
import 'desktop/desktop_shell.dart';
import 'diagnostics/diagnostics_controller.dart';
import 'diagnostics/diagnostics_screen.dart';
import 'labels.dart';
import 'notifications/reminder_status.dart';
import 'settings/reminder_permissions_section.dart';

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

/// Единая формулировка требования хоста StatusNotifierItem: подписи и
/// пояснения на экране настроек не должны расходиться.
const String _statusNotifierHostRequirement =
    'нужен хост StatusNotifierItem (расширение AppIndicator, например в GNOME)';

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

  /// Возможности оболочки: трей и автозапуск (Windows и Linux). Null или
  /// платформа без десктопных интеграций — строк про трей нет: там таких
  /// настроек не существует.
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
  List<String> _desktopNotices = const <String>[];

  /// Секция разрешений перечитывает состояние после возврата из диагностики.
  final GlobalKey<ReminderPermissionsSectionState> _permissionsKey =
      GlobalKey();

  @override
  void initState() {
    super.initState();
    final settings = _currentSettings();
    _fill(settings);
    _currentViolation = settingsViolation(settings);
    _notificationsEnabled = settings.notificationsEnabled;
    _soundEnabled = settings.soundEnabled;
    _strictMode = settings.strictMode;
    _minimizeToTray = settings.minimizeToTray;
    _launchAtStartup = settings.launchAtStartup;
  }

  RhythmSettings _settingsAt(DateTime now) =>
      widget.engine.snapshot(now).settings;

  RhythmSettings _currentSettings() => _settingsAt(widget.clock.now());

  /// Есть ли десктопная оболочка: на Windows и Linux — да, на Android и в
  /// тестах без неё — нет.
  bool get _hasDesktopSettings => widget.desktop?.isSupported ?? false;

  /// Строгий режим доступен на платформе. У десктопной оболочки это
  /// `supportsStrictMode` (Windows и Linux); Android без десктопных
  /// интеграций его поддерживает. Нужен только для различения текстов:
  /// недоступность из-за трея на Linux и недоступность платформы.
  bool get _strictModeSupported =>
      _hasDesktopSettings ? widget.desktop!.supportsStrictMode : true;

  /// Строгий режим доступен сейчас: у десктопной оболочки ответ даёт её
  /// возможность `strictModeAvailable` (на Linux нужен работающий трей). Без
  /// десктопных интеграций (Android, тесты без оболочки) режим доступен.
  bool get _strictModeAvailable =>
      _hasDesktopSettings ? widget.desktop!.strictModeAvailable : true;

  /// Подписи Linux-оболочки: область уведомлений и «вход в систему» вместо
  /// панели задач и входа в Windows, а объяснение трея называет
  /// StatusNotifierItem. Признак — явная возможность оболочки, а не вывод из
  /// отсутствия строгого режима.
  bool get _usesLinuxTexts =>
      _hasDesktopSettings && widget.desktop!.trayNeedsStatusNotifierHost;

  /// Трей доступен сейчас: на Windows всегда, на Linux — по проверке хоста
  /// StatusNotifierItem.
  bool get _trayAvailable => widget.desktop?.trayAvailable ?? false;

  /// Действующий строгий режим: без напоминаний он не действует, а без
  /// доступного трея на Linux не может работать, поэтому экран показывает не
  /// только сохранённый флаг, но и связку с ними.
  bool get _strictModeActive =>
      _strictModeAvailable && _strictMode && _notificationsEnabled;

  /// Причина отказа трея в подписи ошибки: на Linux — недоступность хоста
  /// StatusNotifierItem, на Windows — прежняя формулировка.
  String get _trayFailureReason => _usesLinuxTexts
      ? 'Трей недоступен: $_statusNotifierHostRequirement'
      : 'Система не разрешила свернуть окно в трей';

  String get _strictModeSubtitle {
    if (!_strictModeAvailable) {
      return _usesLinuxTexts && _strictModeSupported
          ? 'Строгий режим недоступен: $_statusNotifierHostRequirement'
          : 'Строгий режим на этой платформе пока недоступен';
    }
    return _usesLinuxTexts
        ? 'Через 15 секунд предложенный отдых начнётся сам: окно выйдет на '
              'весь экран и удержит внимание в пределах возможностей '
              'рабочего окружения; на Wayland композитор может не дать '
              'удержать окно поверх других'
        : 'Через 15 секунд предложенный отдых начнётся сам: '
              'приложение выйдет на передний план и удержит внимание '
              'на отдыхе в пределах возможностей системы';
  }

  String get _traySubtitle {
    if (!_trayAvailable) {
      return _usesLinuxTexts
          ? 'Трей недоступен: $_statusNotifierHostRequirement. '
                'Пока его нет, окно закрывается как обычно'
          : 'Трей недоступен: пока его нет, окно закрывается как обычно';
    }
    if (_strictModeActive) {
      return 'Строгому режиму нужен запущенный процесс, '
          'поэтому окно сворачивается в трей. Чтобы '
          'изменить, выключите строгий режим';
    }
    if (_usesLinuxTexts) {
      return 'Выключено: крестик закрывает приложение. '
          'Включено: свёрнутое или закрытое окно прячется в трей, '
          'ритм и напоминания продолжаются, а значок живёт в области '
          'уведомлений';
    }
    return 'Выключено: крестик закрывает приложение. '
        'Включено: свёрнутое или закрытое окно '
        'прячется в трей, ритм и напоминания '
        'продолжаются, а значок живёт в области '
        'уведомлений — если его не видно, откройте '
        '«Показать скрытые значки» на панели задач';
  }

  String get _launchAtStartupSubtitle {
    if (!_strictModeAvailable) {
      return 'Приложение стартует автоматически при входе в систему. '
          'Без автозапуска после перезагрузки оно не запустится, '
          'пока его не откроют вручную';
    }
    if (_usesLinuxTexts) {
      return 'Приложение стартует автоматически при входе в систему. '
          'Без автозапуска после перезагрузки строгий режим не '
          'работает, пока приложение не запустят вручную';
    }
    return 'Приложение стартует автоматически при входе в Windows. '
        'Без автозапуска после перезагрузки строгий режим не '
        'работает, пока приложение не запустят вручную';
  }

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
    final current = _settingsAt(now);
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
        final settings = _settingsAt(now);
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
          _desktopNotices = const <String>[];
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
        final now = widget.clock.now();
        switch (widget.transfer.applyImport(now, document)) {
          case WorkDayCommandAccepted():
            var settings = _currentSettings();
            final notices = <String>[];
            // На Linux без хоста StatusNotifierItem и на платформах без
            // строгого режима выключаем его в ядре, чтобы импорт не оставил
            // неработающую настройку.
            if (!_strictModeAvailable && settings.strictMode) {
              settings = settings.copyWith(strictMode: false);
              notices.add(
                _usesLinuxTexts
                    ? 'Строгий режим на Linux недоступен: '
                          '$_statusNotifierHostRequirement, поэтому он '
                          'выключен после импорта'
                    : 'Строгий режим на этой платформе пока недоступен, '
                          'поэтому он выключен после импорта',
              );
            }
            if (_hasDesktopSettings &&
                !_trayAvailable &&
                settings.minimizeToTray) {
              settings = settings.copyWith(minimizeToTray: false);
              notices.add(
                _usesLinuxTexts
                    ? 'Трей недоступен: $_statusNotifierHostRequirement, '
                          'поэтому сворачивание в трей выключено после импорта'
                    : 'Трей недоступен, поэтому сворачивание в трей выключено '
                          'после импорта',
              );
            }
            if (notices.isNotEmpty) {
              final updated = _updateSettings(now, settings);
              if (updated != null) {
                settings = updated;
              } else {
                notices.clear();
              }
            }
            var traySatisfied = true;
            // Действующий строгий режим требует запущенного процесса: если
            // импорт его включил, сворачивание в трей применяется сразу.
            if (settings.strictModeActive) {
              traySatisfied = await _ensureTrayForStrictMode(
                settings,
                failureText:
                    '$_trayFailureReason, поэтому строгий режим выключен '
                    'после импорта',
              );
              if (!mounted) {
                return;
              }
              if (traySatisfied && !settings.minimizeToTray) {
                // Ядро хранит настройку трея: без неё следующий запуск
                // снова открыл бы окно без сворачивания.
                settings =
                    _updateSettings(
                      now,
                      settings.copyWith(minimizeToTray: true),
                    ) ??
                    settings;
              } else if (!traySatisfied) {
                // Импортированные настройки не должны молча нарушать
                // требование трея: действующий строгий режим без
                // сворачивания в трей не смог бы работать в фоне, поэтому
                // выключаем его одним обновлением. Напоминания остаются
                // такими, какими пришли в файле.
                settings =
                    _updateSettings(
                      now,
                      settings.copyWith(strictMode: false),
                    ) ??
                    settings;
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
              // Пояснения о выключенных настройках остаются: человек должен
              // знать, почему импортированный выбор не остался. Отказ трея уже
              // показан отдельной ошибкой и не затирается пояснениями.
              _desktopNotices = notices;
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
  /// действующий режим, а действующий строгий режим требует свёрнутого в трей
  /// окна.
  Future<void> _setNotificationsEnabled(bool value) async {
    final needTray = _strictModeAvailable && _hasDesktopSettings;
    final current = _currentSettings();
    if (value && current.strictMode && _strictModeAvailable) {
      final trayReady = await _ensureTrayForStrictMode(
        current.copyWith(notificationsEnabled: true),
        failureText:
            '$_trayFailureReason, поэтому напоминания не включены и '
            'строгий режим не действует',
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
          _desktopNotices = const <String>[];
        },
      );
      return;
    }
    _applyImmediately(
      (settings) => value
          ? settings.copyWith(
              notificationsEnabled: true,
              strictMode: _strictModeAvailable ? settings.strictMode : false,
            )
          : settings.copyWith(notificationsEnabled: false, strictMode: false),
      () {
        _notificationsEnabled = value;
        if (!value || !_strictModeAvailable) {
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
    if (!settings.strictModeActive || !_strictModeAvailable) {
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
      setState(() {
        _desktopError = failureText;
        _desktopNotices = const <String>[];
      });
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
  /// Windows и Linux ещё и сворачивание в трей. Сворачивание сначала
  /// применяется к системе: если она отказала, режим молча не включится —
  /// экран покажет ошибку. Выключение напоминаний и звук на этот переключатель
  /// не влияют. На платформе без поддержки и на Linux без трея переключатель
  /// неактивен.
  Future<void> _setStrictMode(bool value) async {
    if (!_strictModeAvailable) {
      return;
    }
    if (!value) {
      _applyImmediately(
        (settings) => settings.copyWith(strictMode: false),
        () => _strictMode = false,
      );
      return;
    }

    final needTray = _hasDesktopSettings;
    // Включение режима включает и напоминания, поэтому требование трея
    // проверяется по настройкам, которые вот-вот станут действующими.
    final trayReady = await _ensureTrayForStrictMode(
      _currentSettings().copyWith(strictMode: true, notificationsEnabled: true),
      failureText: '$_trayFailureReason, поэтому строгий режим не включён',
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
        _desktopNotices = const <String>[];
      },
    );
  }

  /// Трей и автозапуск: настройка живёт в ядре, а оболочка применяет её сразу.
  /// Если система не дала применить (например, автозапуск запрещён политикой),
  /// экран говорит об этом честно, а настройка остаётся прежней. Без хоста
  /// трея переключатель сворачивания неактивен.
  Future<void> _setMinimizeToTray(bool value) async {
    if (!_trayAvailable) {
      return;
    }
    final applied = await widget.desktop!.setCloseToTray(value);
    if (!mounted) {
      return;
    }
    if (!applied) {
      setState(() {
        _desktopError = 'Не удалось изменить поведение окна';
        _desktopNotices = const <String>[];
      });
      return;
    }
    setState(() {
      _desktopError = null;
      _desktopNotices = const <String>[];
    });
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
      setState(() {
        _desktopError = value
            ? 'Система не разрешила автозапуск'
            : 'Система не разрешила отключить автозапуск';
        _desktopNotices = const <String>[];
      });
      return;
    }
    setState(() {
      _desktopError = null;
      _desktopNotices = const <String>[];
    });
    _applyImmediately(
      (settings) => settings.copyWith(launchAtStartup: value),
      () => _launchAtStartup = value,
    );
  }

  /// Применить настройки к ядру и вернуть фактическое состояние после
  /// обновления; null — ядро отклонило изменение, настройки остались прежними.
  RhythmSettings? _updateSettings(DateTime now, RhythmSettings candidate) {
    final result = widget.engine.updateSettings(now, candidate);
    return result is WorkDayCommandAccepted
        ? widget.engine.snapshot(now).settings
        : null;
  }

  void _applyImmediately(
    RhythmSettings Function(RhythmSettings current) change,
    void Function() applyLocal,
  ) {
    final now = widget.clock.now();
    final current = _settingsAt(now);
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
    // Человек мог выдать разрешение, пока экран диагностики был открыт.
    await _permissionsKey.currentState?.refresh();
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
                  subtitle: Text(_strictModeSubtitle),
                  value: _strictMode,
                  onChanged: _strictModeAvailable ? _setStrictMode : null,
                ),
                if (widget.reminderStatus != null)
                  ReminderPermissionsSection(
                    key: _permissionsKey,
                    source: widget.reminderStatus!,
                  ),
                if (widget.diagnostics != null) ...[
                  const SizedBox(height: 8),
                  OutlinedButton.icon(
                    key: const ValueKey('settings-diagnostics'),
                    onPressed: _openDiagnostics,
                    icon: const Icon(Icons.health_and_safety_outlined),
                    label: const Text('Диагностика напоминаний'),
                  ),
                ],
                if (_hasDesktopSettings) ...[
                  const Divider(),
                  SwitchListTile(
                    key: const ValueKey('settings-minimize-to-tray'),
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Сворачивать в трей'),
                    subtitle: Text(_traySubtitle),
                    value: _strictModeActive || _minimizeToTray,
                    onChanged: _strictModeActive || !_trayAvailable
                        ? null
                        : _setMinimizeToTray,
                  ),
                  SwitchListTile(
                    key: const ValueKey('settings-launch-at-startup'),
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Запускать вместе с системой'),
                    subtitle: Text(_launchAtStartupSubtitle),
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
                  if (_desktopNotices.isNotEmpty)
                    Text(
                      _desktopNotices.join(' '),
                      key: const ValueKey('settings-desktop-notice'),
                      style: theme.textTheme.bodyMedium,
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
