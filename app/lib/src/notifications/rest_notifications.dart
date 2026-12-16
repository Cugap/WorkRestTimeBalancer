import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:timezone/data/latest_all.dart' as tzdata;
import 'package:work_rest_core/work_rest_core.dart';

import '../diagnostics/diagnostics_log.dart';
import '../labels.dart';
import 'linux_rest_notification_platform.dart';
import 'reminder_status.dart';
import 'rest_notification_platform.dart';

/// Payload напоминания: нажатие на любое напоминание открывает экран отдыха.
const String restReminderPayload = 'rest:offer';

/// Платформа напоминаний по умолчанию для текущей ОС: на Linux таймеры живут
/// в процессе, а Android и Windows планируют уведомления через плагин.
RestNotificationPlatform defaultRestNotificationPlatform() =>
    defaultTargetPlatform == TargetPlatform.linux
    ? LinuxRestNotificationPlatform()
    : PluginRestNotificationPlatform();

/// Напоминания средствами платформы: адаптер порта ядра
/// [RestReminderPort] на `flutter_local_notifications`.
///
/// Ядро присылает раскладку целиком, поэтому адаптер заменяет прежнюю
/// планировку новой и снимает напоминание, на которое человек ответил.
/// Раскладка запоминает точность, с которой она фактически записана, чтобы её
/// можно было переписать, когда разрешение на точные будильники выдадут позже.
/// Без разрешения используется неточный режим, а состояние разрешений
/// показывает экран настроек.
final class RestNotifications
    implements RestReminderPort, ReminderStatusSource {
  RestNotifications({RestNotificationPlatform? platform, this.diagnostics})
    : _platform = platform ?? defaultRestNotificationPlatform();

  final RestNotificationPlatform _platform;

  /// Журнал диагностики: планирование, снятие и запуск из уведомления. Null —
  /// журнал не ведётся (тесты без диагностики).
  final DiagnosticsLog? diagnostics;

  /// Плагин готов планировать.
  bool get isReady => _platform.isReady;

  /// Запланированные этим запуском напоминания: номер и срок.
  Map<int, DateTime> get scheduledReminders => _platform.scheduledReminders;

  /// Точность последней записанной раскладки; null — раскладки ещё не было.
  bool? get plannedExactAlarms => _plannedExactAlarms;

  /// Нажатие на напоминание: оболочка открывает экран отдыха.
  VoidCallback? onOpenRequested;

  /// Инициализация плагина: часовой пояс, настройки платформ и обработчик
  /// нажатия. Без инициализации планировать напоминания нельзя.
  ///
  /// Раскладка прошлого запуска снимается здесь же. Если приложение запущено
  /// напоминанием, показанное уведомление не трогается: оно ещё нужно
  /// человеку и исчезнет, когда он ответит на отдых. Номер этого уведомления
  /// запоминается: после догона предложение может получить другой номер, и
  /// ответ должен снять именно запустившее уведомление.
  Future<void> initialize() async {
    tzdata.initializeTimeZones();
    await _platform.initialize(onOpen: () => onOpenRequested?.call());
    final launchedId = await _guarded<int?>(
      _platform.launchedReminderId,
      fallback: null,
    );
    _launchedReminderId = launchedId;
    diagnostics?.record(
      'напоминания инициализированы, запуск из уведомления: '
      '${launchedId ?? 'нет'}',
    );
    await _platform.clearPreviousRun(keepId: launchedId);
  }

  /// Приложение запущено нажатием на напоминание: обработчик ответа для такого
  /// нажатия не вызывается, экран отдыха нужно открыть отдельно.
  Future<bool> launchedFromNotification() =>
      _guarded(_platform.launchedFromNotification, fallback: false);

  /// Попросить разрешения у системы: показывать уведомления, а на Android —
  /// ещё и точные будильники, если их нет.
  Future<ReminderStatus> requestPermissions() =>
      _guarded(_platform.requestPermissions, fallback: _unknownStatus);

  @override
  Future<ReminderStatus> read() =>
      _guarded(_platform.readStatus, fallback: _unknownStatus);

  /// Точность, с которой записана последняя раскладка: её возвращает платформа
  /// при фактической записи, а не отдельное чтение разрешения. Null — раскладки
  /// нет или она ещё не записана этим запуском.
  bool? _plannedExactAlarms;

  /// Текущее разрешение на точные будильники разошлось с той точностью, с
  /// которой записана раскладка. Значит, её нужно переписать в новом режиме.
  Future<bool> planPrecisionChanged() async {
    final planned = _plannedExactAlarms;
    if (planned == null) {
      return false;
    }
    return (await read()).exactAlarms != planned;
  }

  @override
  Future<ReminderStatus> requestExactAlarms() =>
      _guarded(_platform.requestExactAlarms, fallback: _unknownStatus);

  @override
  Future<ReminderStatus> requestFullScreenIntent() =>
      _guarded(_platform.requestFullScreenIntent, fallback: _unknownStatus);

  static const String _offerTitle = 'Пора отдохнуть';

  String _offerBody(RestReminder reminder) =>
      '${restKindLabel(reminder.kind)} · '
      '${formatHoursMinutes(reminder.duration)}';

  @override
  Future<void> schedule(RestReminder reminder) async {
    final exact = await _guarded<bool?>(
      () => _platform.schedule(
        id: _reminderId(reminder),
        title: _offerTitle,
        body: _offerBody(reminder),
        at: reminder.at,
        details: detailsFor(reminder),
        payload: restReminderPayload,
      ),
      fallback: null,
    );
    if (exact != null) {
      _plannedExactAlarms = exact;
    }
    diagnostics?.record(
      'запланировано ${reminder.kind.name} на '
      '${reminder.at.toIso8601String()} — '
      '${exact == true
          ? 'точное'
          : exact == false
          ? 'неточное'
          : 'не записано'}',
    );
  }

  /// Показать предложение через раннер с полноэкранным намерением, которое
  /// явно разрешает фоновый запуск Activity. Запланированный будильник этого
  /// предложения снимается, чтобы не было дубля. Нужно на Android: после
  /// долгого фона уведомление плагина не поднимает Activity.
  Future<void> showOffer(RestReminder reminder) async {
    if (!_platform.supportsNativeOffer) {
      return;
    }
    final id = _reminderId(reminder);
    final channel = restNotificationChannel(reminder.kind);
    await _ignoreFailures(() => _platform.cancel(id: id));
    final shown = await _guarded<bool>(
      () => _platform.showOfferNotification(
        id: id,
        channelId: channel.id,
        title: _offerTitle,
        body: _offerBody(reminder),
        playSound: reminder.playSound,
      ),
      fallback: false,
    );
    diagnostics?.record(
      'предложение показано нативно: ${shown ? 'да' : 'нет'}',
    );
  }

  /// Номер тестового уведомления: не пересекается с номерами раскладки.
  static const int testNotificationId = 990001;

  /// Тестовое уведомление с полноэкранным намерением. Нужно, чтобы проверить
  /// пробуждение экрана, не дожидаясь отдыха: нажмите в диагностике,
  /// заблокируйте телефон и дождитесь уведомления.
  ///
  /// На Android тест идёт тем же нативным путём, что настоящее предложение
  /// строгого режима. Плагинное уведомление здесь проверяло бы другой
  /// PendingIntent, и зелёный тест не отличал бы ошибку ритма от ограничения
  /// прошивки.
  Future<void> scheduleTestNotification({
    Duration delay = const Duration(seconds: 10),
  }) async {
    final at = DateTime.now().add(delay);
    const title = 'Проверка напоминания';
    const body =
        'Заблокируйте телефон: экран должен загореться и открыть '
        'приложение.';
    final channel = shortRestChannel;
    if (_platform.supportsNativeOffer) {
      final scheduled = await _guarded<bool>(
        () => _platform.scheduleTestOfferNotification(
          id: testNotificationId,
          channelId: channel.id,
          title: title,
          body: body,
          playSound: true,
          delay: delay,
        ),
        fallback: false,
      );
      diagnostics?.record(
        'тестовое уведомление '
        '${scheduled ? 'запланировано нативно' : 'не запланировано'} на '
        '${at.toIso8601String()}',
      );
      return;
    }
    diagnostics?.record(
      'тестовое уведомление запланировано на ${at.toIso8601String()}',
    );
    await _guarded<bool?>(
      () => _platform.schedule(
        id: testNotificationId,
        title: title,
        body: body,
        at: at,
        details: detailsFor(
          RestReminder(
            at: at,
            kind: RestKind.short,
            duration: const Duration(minutes: 3),
          ),
        ),
        payload: restReminderPayload,
      ),
      fallback: null,
    );
  }

  @override
  Future<void> cancelAll({RestReminder? keep}) async {
    // Новая раскладка ещё не записана: её точность станет известна из ответа
    // платформы на schedule.
    _plannedExactAlarms = null;
    final keepId = keep == null ? null : _reminderId(keep);
    diagnostics?.record(
      'раскладка отменена${keepId == null ? '' : ', сохранено $keepId'}',
    );
    await _ignoreFailures(() => _platform.cancelAll(keepId: keepId));
  }

  /// Снять напоминание, на которое человек ответил в приложении: платформа
  /// отменяет его по номеру, включая уже показанное уведомление. Если
  /// приложение было запущено напоминанием, снимается и оно — даже когда
  /// после догона у предложения оказался другой номер.
  @override
  Future<void> dismiss(RestReminder reminder) async {
    final offeredId = _reminderId(reminder);
    diagnostics?.record('снято напоминание $offeredId');
    await _ignoreFailures(() => _platform.cancel(id: offeredId));
    final launchedId = _launchedReminderId;
    _launchedReminderId = null;
    if (launchedId != null && launchedId != offeredId) {
      await _ignoreFailures(() => _platform.cancel(id: launchedId));
    }
  }

  /// Номер уведомления, которым запустили приложение; null — обычный запуск.
  int? _launchedReminderId;

  /// Детали уведомления для Android, Windows и Linux. Звук задаётся отдельно
  /// на каждой платформе: на Android он глушится на уровне самого уведомления
  /// (канал создан со звуком), на Windows — элементом `<audio silent="true">`,
  /// на Linux — подсказкой `suppress-sound`.
  @visibleForTesting
  NotificationDetails detailsFor(RestReminder reminder) {
    final channel = restNotificationChannel(reminder.kind);
    return NotificationDetails(
      android: AndroidNotificationDetails(
        channel.id,
        channel.name,
        channelDescription: channel.description,
        importance: Importance.high,
        priority: Priority.high,
        category: AndroidNotificationCategory.reminder,
        // Напоминание должно быть видно и на заблокированном экране, а
        // полноэкранное намерение поднимает экран отдыха поверх замка
        // (спецификация: «уведомление с full-screen intent на Android»).
        fullScreenIntent: true,
        visibility: NotificationVisibility.public,
        // Канал создан со звуком: «тихое» напоминание глушится на уровне
        // самого уведомления, иначе звук канала не отключить.
        playSound: reminder.playSound,
        enableVibration: reminder.playSound,
        silent: !reminder.playSound,
        autoCancel: true,
      ),
      windows: WindowsNotificationDetails(
        // Без звука toast молчит; со звуком остаётся звук по умолчанию.
        audio: reminder.playSound ? null : WindowsNotificationAudio.silent(),
      ),
      linux: LinuxNotificationDetails(suppressSound: !reminder.playSound),
    );
  }

  /// Идентификатор уведомления: минута дня и вид отдыха. Раскладка не выходит
  /// за текущий рабочий день, поэтому совпадений быть не может, а номер
  /// остаётся прежним при повторном планировании той же точки.
  int _reminderId(RestReminder reminder) =>
      (reminder.at.hour * 60 + reminder.at.minute) * 10 + reminder.kind.index;

  static const ReminderStatus _unknownStatus = ReminderStatus(
    exactAlarms: true,
    notificationsAllowed: true,
  );

  /// Платформенные ошибки не должны срывать ритм: напоминания — украшение, а
  /// не условие работы приложения.
  Future<T> _guarded<T>(
    Future<T> Function() body, {
    required T fallback,
  }) async {
    try {
      return await body();
    } on PlatformException {
      return fallback;
    } on MissingPluginException {
      return fallback;
    } on UnimplementedError {
      return fallback;
    }
  }

  Future<void> _ignoreFailures(Future<void> Function() body) async {
    try {
      await body();
    } on PlatformException catch (error) {
      // Платформа не дала отменить или создать: следующая раскладка повторит.
      debugPrint('rest reminders: platform error: $error');
    } on MissingPluginException catch (error) {
      // Плагина нет на этой платформе.
      debugPrint('rest reminders: plugin missing: $error');
    } on UnimplementedError catch (error) {
      // Платформа не поддерживает операцию.
      debugPrint('rest reminders: not implemented: $error');
    }
  }
}
