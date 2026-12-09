import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:timezone/timezone.dart' as tz;
import 'package:work_rest_core/work_rest_core.dart';

import 'reminder_status.dart';

/// Канал уведомлений одного вида отдыха. Каналы неизменяемы после создания,
/// поэтому их ровно три и они создаются при запуске, а не первым уведомлением.
final class RestNotificationChannel {
  const RestNotificationChannel(this.id, this.name, this.description);

  final String id;
  final String name;
  final String description;
}

const shortRestChannel = RestNotificationChannel(
  'rest_short',
  'Короткий отдых',
  'Напоминания о коротком отдыхе',
);
const longRestChannel = RestNotificationChannel(
  'rest_long',
  'Длинный отдых',
  'Напоминания о длинном отдыхе',
);
const mealRestChannel = RestNotificationChannel(
  'rest_meal',
  'Обед',
  'Напоминания об обеде',
);

RestNotificationChannel restNotificationChannel(RestKind kind) =>
    switch (kind) {
      RestKind.short => shortRestChannel,
      RestKind.long => longRestChannel,
      RestKind.meal => mealRestChannel,
    };

/// Платформенные операции, которые нужны напоминаниям: инициализация плагина,
/// планирование и отмена, разрешения, нажатие на уведомление.
///
/// Отдельный шов: на Android и Windows разрешения и нажатия устроены по-разному,
/// а на машине без устройства проверить их можно только подменой платформы.
abstract interface class RestNotificationPlatform {
  /// Инициализировать плагин с обработчиком нажатия.
  Future<void> initialize({required VoidCallback onOpen});

  /// Снять раскладку прошлого запуска.
  ///
  /// [keepId] — номер показанного напоминания, которым запустили приложение:
  /// оно ещё нужно человеку, остальные показанные напоминания прошлого запуска
  /// снимаются. Null — обычный запуск, снимается всё.
  Future<void> clearPreviousRun({required int? keepId});

  /// Идентификатор показанного напоминания, которым запустили приложение;
  /// null — обычный запуск.
  Future<int?> launchedReminderId();

  /// Приложение запущено нажатием на уведомление: обработчик такого нажатия
  /// не вызывается, экран отдыха открывается отдельно.
  Future<bool> launchedFromNotification();

  Future<ReminderStatus> readStatus();

  Future<ReminderStatus> requestPermissions();

  Future<ReminderStatus> requestExactAlarms();

  /// Попросить разрешение на полноэкранные уведомления и вернуть обновлённое
  /// состояние. На платформах без такого разрешения ничего не меняет.
  Future<ReminderStatus> requestFullScreenIntent();

  /// Отменить все ещё не показанные напоминания, кроме [keepId].
  ///
  /// Без [keepId] снимаются только ещё не показанные напоминания: доставленное
  /// остаётся, пока человек на него не ответит. С [keepId] известные точки
  /// раскладки отменяются по номерам, а [keepId] остаётся; показанные
  /// уведомления остальных точек не трогаются — их снимает только ответ
  /// человека или перезапуск приложения.
  ///
  /// [keepId] — напоминание о предложенном отдыхе: его будильник может
  /// сработать в тот же миг, когда ядро заменяет раскладку пустой, и отменять
  /// его нельзя — иначе уведомление о предложении теряется.
  Future<void> cancelAll({int? keepId});

  /// Снять одно напоминание по номеру: показанное и ещё запланированное.
  Future<void> cancel({required int id});

  /// Плагин инициализирован и готов планировать. Нужен диагностике: если
  /// инициализация не удалась, ни одно напоминание не появится.
  bool get isReady;

  /// Запланированные этим запуском напоминания: номер и срок. Нужны
  /// диагностике, чтобы видеть, что именно записано в системе.
  Map<int, DateTime> get scheduledReminders;

  /// Платформа умеет сама показать напоминание с полноэкранным намерением,
  /// которое явно разрешает фоновый запуск Activity. Сейчас это Android:
  /// запланированное уведомление после долгого фона не поднимает Activity.
  bool get supportsNativeOffer;

  /// Показать напоминание о предложении через раннер. Платформа сама создаёт
  /// PendingIntent с разрешением фонового запуска и полноэкранным намерением.
  Future<bool> showOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
  });

  /// Запланировать одно напоминание. На Android режим точности выбирается
  /// здесь же: без разрешения на точные будильники напоминание планируется
  /// неточным.
  ///
  /// Возвращает точность, с которой напоминание записано: true — точный
  /// будильник, false — неточный, null — момент уже прошёл и запись не
  /// понадобилась. На платформах без точных будильников возвращает true —
  /// так же, как [readStatus].
  Future<bool?> schedule({
    required int id,
    required String title,
    required String body,
    required DateTime at,
    required NotificationDetails details,
    required String payload,
  });
}

/// Настоящая платформа: `flutter_local_notifications`.
final class PluginRestNotificationPlatform implements RestNotificationPlatform {
  PluginRestNotificationPlatform({FlutterLocalNotificationsPlugin? plugin})
    : _plugin = plugin ?? FlutterLocalNotificationsPlugin();

  final FlutterLocalNotificationsPlugin _plugin;

  /// Канал Android-раннера: плагин уведомлений умеет только просить
  /// full-screen intent, но не читать его состояние. Чтение делают нативные
  /// методы Activity.
  static const MethodChannel _androidChannel = MethodChannel(
    'work_rest/android',
  );

  /// Плагин инициализирован и готов планировать. На Windows `initialize`
  /// возвращает `false`, если не удалось зарегистрировать AUMID: без этого
  /// планирование бросает `StateError`, а приложение должно работать без
  /// напоминаний.
  bool _ready = false;

  /// Запланированные этим запуском напоминания: идентификатор и срок. Нужны,
  /// чтобы на Windows отменять по одному и не снимать toast, который вот-вот
  /// покажется, а диагностике — чтобы показать фактическую раскладку.
  final Map<int, DateTime> _scheduled = <int, DateTime>{};

  @override
  bool get isReady => _ready;

  @override
  Map<int, DateTime> get scheduledReminders =>
      Map<int, DateTime>.unmodifiable(_scheduled);

  @override
  bool get supportsNativeOffer => defaultTargetPlatform == TargetPlatform.android;

  @override
  Future<bool> showOfferNotification({
    required int id,
    required String channelId,
    required String title,
    required String body,
    required bool playSound,
  }) async {
    if (!supportsNativeOffer) {
      return false;
    }
    try {
      return await _androidChannel.invokeMethod<bool>(
            'showOfferNotification',
            <String, Object?>{
              'id': id,
              'channelId': channelId,
              'title': title,
              'body': body,
              'playSound': playSound,
            },
          ) ??
          false;
    } on MissingPluginException catch (error) {
      debugPrint('rest reminders: android channel unavailable: $error');
      return false;
    } on PlatformException catch (error) {
      debugPrint('rest reminders: native offer failed: $error');
      return false;
    }
  }

  /// Напоминание с таким запасом до срока считается показывающимся: Windows
  /// доставляет запланированный toast в свою секунду, а раскладка пустеет в
  /// момент предложения отдыха.
  static const Duration _dueWindow = Duration(seconds: 1);

  @override
  Future<void> initialize({required VoidCallback onOpen}) async {
    const windows = WindowsInitializationSettings(
      appName: 'WorkRestTimeBalancer',
      // AUMID — учётное имя приложения в центре уведомлений Windows. Плагин
      // регистрирует его в HKCU; для показа toast MSIX-идентичность не нужна,
      // но запланированный toast без ярлыка в меню «Пуск» система теряет —
      // ярлык создаёт раннер (app/windows/runner/notification_shortcut.cpp).
      appUserModelId: 'Com.Cugap.WorkRestTimeBalancer',
      // Идентифицирует обработчик нажатия на Windows; менять нельзя.
      guid: 'd49b0314-ee7a-4626-bf79-97cdb8a991bb',
    );
    _ready =
        await _initializePlugin(
          InitializationSettings(
            android: const AndroidInitializationSettings('app_icon'),
            windows: windows,
          ),
          onOpen,
        ) ??
        false;
    if (!_ready) {
      debugPrint('rest reminders: platform did not initialize');
      return;
    }
    await _createAndroidChannels();
  }

  @override
  Future<bool> launchedFromNotification() async {
    final details = await _plugin.getNotificationAppLaunchDetails();
    return details?.didNotificationLaunchApp ?? false;
  }

  @override
  Future<int?> launchedReminderId() async {
    final details = await _plugin.getNotificationAppLaunchDetails();
    if (details == null || !details.didNotificationLaunchApp) {
      return null;
    }
    return details.notificationResponse?.id;
  }

  @override
  Future<void> clearPreviousRun({required int? keepId}) async {
    if (!_ready) {
      return;
    }
    if (keepId == null) {
      await _cancelEverything();
      return;
    }
    // Унаследованную раскладку снимаем, а из показанных напоминаний оставляем
    // только то, которым запустили приложение.
    await cancelAll();
    await _cancelShownExcept(keepId);
  }

  Future<void> _cancelShownExcept(int keepId) async {
    final shown = await _shownIds();
    if (shown == null) {
      return;
    }
    for (final id in shown) {
      if (id != keepId) {
        await _cancelOne(id);
      }
    }
  }

  /// Номера показанных уведомлений; null — прочитать не удалось.
  Future<Set<int>?> _shownIds() async {
    try {
      final shown = await _plugin.getActiveNotifications();
      return {
        for (final notification in shown)
          if (notification.id != null) notification.id!,
      };
    } on PlatformException catch (error) {
      debugPrint('rest reminders: platform error: $error');
      return null;
    } on MissingPluginException catch (error) {
      debugPrint('rest reminders: plugin missing: $error');
      return null;
    } on UnimplementedError catch (error) {
      debugPrint('rest reminders: not implemented: $error');
      return null;
    }
  }

  Future<bool?> _initializePlugin(
    InitializationSettings settings,
    VoidCallback onOpen,
  ) async {
    try {
      return await _plugin.initialize(
        settings: settings,
        onDidReceiveNotificationResponse: (_) => onOpen(),
      );
    } on PlatformException catch (error) {
      debugPrint('rest reminders: initialize failed: $error');
      return false;
    } on MissingPluginException catch (error) {
      debugPrint('rest reminders: plugin missing: $error');
      return false;
    } on UnimplementedError catch (error) {
      debugPrint('rest reminders: not implemented: $error');
      return false;
    }
  }

  /// Снять всё, включая уже показанные: используется при обычном запуске,
  /// чтобы не унаследовать устаревшие напоминания прошлого запуска.
  Future<void> _cancelEverything() async {
    try {
      await _plugin.cancelAll();
    } on PlatformException catch (error) {
      debugPrint('rest reminders: platform error: $error');
    } on MissingPluginException catch (error) {
      debugPrint('rest reminders: plugin missing: $error');
    } on UnimplementedError catch (error) {
      debugPrint('rest reminders: not implemented: $error');
    }
  }

  @override
  Future<ReminderStatus> readStatus() async {
    final android = _android;
    if (android != null) {
      return ReminderStatus(
        exactAlarms: await android.canScheduleExactNotifications() ?? false,
        notificationsAllowed: await android.areNotificationsEnabled() ?? true,
        fullScreenIntent: await _readFullScreenIntent(),
        batteryOptimizationsIgnored: await _readBatteryOptimizationsIgnored(),
      );
    }
    // На других платформах понятия полноэкранных уведомлений нет: unknown
    // означает «состояние неизвестно», а не «разрешено».
    return const ReminderStatus(exactAlarms: true, notificationsAllowed: true);
  }

  /// Прочитать разрешение на полноэкранные уведомления. Плагин не отдаёт
  /// геттер, читаем через канал раннера; ниже Android 14 раннер отвечает true.
  Future<FullScreenIntentPermission> _readFullScreenIntent() async {
    try {
      final allowed = await _androidChannel.invokeMethod<bool>(
        'canUseFullScreenIntent',
      );
      return switch (allowed) {
        true => FullScreenIntentPermission.granted,
        false => FullScreenIntentPermission.denied,
        null => FullScreenIntentPermission.unknown,
      };
    } on MissingPluginException catch (error) {
      debugPrint('rest reminders: android channel unavailable: $error');
      return FullScreenIntentPermission.unknown;
    } on PlatformException catch (error) {
      debugPrint('rest reminders: android channel failed: $error');
      return FullScreenIntentPermission.unknown;
    }
  }

  /// Прочитать, отключена ли оптимизация батареи. Плагин уведомлений этого не
  /// умеет, поэтому спрашиваем раннер; null — прочитать не удалось.
  Future<bool?> _readBatteryOptimizationsIgnored() async {
    try {
      return await _androidChannel.invokeMethod<bool>(
        'isIgnoringBatteryOptimizations',
      );
    } on MissingPluginException catch (error) {
      debugPrint('rest reminders: android channel unavailable: $error');
      return null;
    } on PlatformException catch (error) {
      debugPrint('rest reminders: android channel failed: $error');
      return null;
    }
  }

  @override
  Future<ReminderStatus> requestPermissions() async {
    final android = _android;
    if (android != null) {
      await android.requestNotificationsPermission();
      if (!(await android.canScheduleExactNotifications() ?? false)) {
        await android.requestExactAlarmsPermission();
      }
      // На Android 14+ полноэкранное намерение требует отдельного согласия;
      // без него остаётся обычное heads-up напоминание.
      await android.requestFullScreenIntentPermission();
      return readStatus();
    }
    return readStatus();
  }

  @override
  Future<ReminderStatus> requestExactAlarms() async {
    await _android?.requestExactAlarmsPermission();
    return readStatus();
  }

  /// Плагин открывает системный экран разрешения; фактическое состояние
  /// после запроса читается заново, потому что ответ плагина — не источник
  /// истины на всех версиях Android.
  @override
  Future<ReminderStatus> requestFullScreenIntent() async {
    await _android?.requestFullScreenIntentPermission();
    return readStatus();
  }

  @override
  Future<void> cancelAll({int? keepId}) async {
    if (!_ready) {
      return;
    }
    final scheduled = Map<int, DateTime>.of(_scheduled);
    _scheduled.clear();
    if (defaultTargetPlatform == TargetPlatform.windows) {
      // Windows доставляет toast в свою секунду, а раскладка пустеет ровно в
      // момент доставки. Toast с наступившим сроком не отменяется: система
      // покажет его и оставит в центре уведомлений.
      await _cancelScheduledExcept(
        scheduled,
        keepId: keepId,
        keepDueAt: DateTime.now().add(_dueWindow),
      );
      return;
    }
    if (keepId != null) {
      // Раскладка заменяется ровно в момент, когда напоминание о предложении
      // вот-вот сработает (в строгом режиме — в ту же секунду). Отменяем
      // только остальные известные точки по номерам: общий
      // cancelAllPendingNotifications снял бы и этот будильник, и уведомление
      // о предложении потерялось бы. Показанные уведомления не трогаем: их
      // снимает только ответ человека или перезапуск.
      final shown = await _shownIds() ?? const <int>{};
      await _cancelScheduledExcept(
        scheduled,
        keepId: keepId,
        skipIds: shown,
      );
      return;
    }
    // Отменяются только ещё не показанные напоминания: доставленное
    // напоминание должно остаться на экране, пока человек на него не
    // отреагирует. Иначе пробуждение приложения в момент срабатывания сразу
    // снимало бы только что показанное уведомление.
    try {
      await _plugin.cancelAllPendingNotifications();
    } on MissingPluginException {
      // Не все платформы умеют отменять только запланированные.
      await _plugin.cancelAll();
    } on PlatformException {
      await _plugin.cancelAll();
    } on UnimplementedError {
      await _plugin.cancelAll();
    }
  }

  /// Снять одно напоминание по номеру, включая уже показанное: человек
  /// ответил на отдых в приложении, и напоминание о нём больше не актуально.
  @override
  Future<void> cancel({required int id}) async {
    if (!_ready) {
      return;
    }
    _scheduled.remove(id);
    await _cancelOne(id);
  }

  Future<void> _cancelOne(int id) async {
    try {
      await _plugin.cancel(id: id);
    } on PlatformException catch (error) {
      debugPrint('rest reminders: platform error: $error');
    } on MissingPluginException catch (error) {
      debugPrint('rest reminders: plugin missing: $error');
    } on UnimplementedError catch (error) {
      debugPrint('rest reminders: not implemented: $error');
    }
  }

  /// Снять запланированные точки по номерам, кроме [keepId] и [skipIds].
  ///
  /// [keepDueAt] — не трогать точки, срок которых не позже этого момента:
  /// Windows доставляет toast в свою секунду, а раскладка пустеет ровно в
  /// момент доставки. Общий `cancelAll` успевал снять toast из расписания до
  /// того, как система его покажет, и напоминание не видел никто. [skipIds] —
  /// показанные уведомления: их снимает только ответ человека или перезапуск.
  Future<void> _cancelScheduledExcept(
    Map<int, DateTime> scheduled, {
    int? keepId,
    DateTime? keepDueAt,
    Set<int> skipIds = const <int>{},
  }) async {
    for (final entry in scheduled.entries) {
      if (entry.key == keepId || skipIds.contains(entry.key)) {
        continue;
      }
      if (keepDueAt != null && !entry.value.isAfter(keepDueAt)) {
        continue;
      }
      await _cancelOne(entry.key);
    }
  }

  @override
  Future<bool?> schedule({
    required int id,
    required String title,
    required String body,
    required DateTime at,
    required NotificationDetails details,
    required String payload,
  }) async {
    if (!_ready) {
      return null;
    }
    // Точка отдыха могла наступить между расчётом раскладки и записью в порт:
    // плагин не планирует в прошлое, а прошедшее напоминание уже не нужно.
    if (!at.isAfter(DateTime.now())) {
      return null;
    }
    final (:mode, :exact) = await _scheduleMode();
    try {
      await _plan(
        id: id,
        title: title,
        body: body,
        at: at,
        details: details,
        payload: payload,
        mode: mode,
      );
      _scheduled[id] = at;
      return exact;
    } on PlatformException catch (error) {
      // Разрешение могли отозвать между проверкой и планированием: неточное
      // напоминание лучше пропущенного.
      debugPrint('rest reminders: exact schedule failed: $error');
      await _plan(
        id: id,
        title: title,
        body: body,
        at: at,
        details: details,
        payload: payload,
        mode: AndroidScheduleMode.inexactAllowWhileIdle,
      );
      _scheduled[id] = at;
      return false;
    } on ArgumentError catch (error) {
      debugPrint('rest reminders: schedule rejected: $error');
      return null;
    }
  }

  Future<void> _plan({
    required int id,
    required String title,
    required String body,
    required DateTime at,
    required NotificationDetails details,
    required String payload,
    required AndroidScheduleMode mode,
  }) => _plugin.zonedSchedule(
    id: id,
    title: title,
    body: body,
    // `TZDateTime.from` сохраняет момент времени: время срабатывания не
    // зависит от того, совпадает ли `tz.local` с часовым поясом устройства.
    scheduledDate: tz.TZDateTime.from(at, tz.local),
    notificationDetails: details,
    androidScheduleMode: mode,
    payload: payload,
  );

  Future<({AndroidScheduleMode mode, bool exact})> _scheduleMode() async {
    final android = _android;
    if (android == null) {
      // Windows: понятия точных будильников нет, readStatus сообщает «точные».
      return (mode: AndroidScheduleMode.inexactAllowWhileIdle, exact: true);
    }
    final exact = await android.canScheduleExactNotifications() ?? false;
    return (
      mode: exact
          ? AndroidScheduleMode.exactAllowWhileIdle
          : AndroidScheduleMode.inexactAllowWhileIdle,
      exact: exact,
    );
  }

  Future<void> _createAndroidChannels() async {
    final android = _android;
    if (android == null) {
      return;
    }
    for (final channel in const [
      shortRestChannel,
      longRestChannel,
      mealRestChannel,
    ]) {
      await android.createNotificationChannel(
        AndroidNotificationChannel(
          channel.id,
          channel.name,
          description: channel.description,
          importance: Importance.high,
          playSound: true,
        ),
      );
    }
  }

  AndroidFlutterLocalNotificationsPlugin? get _android =>
      defaultTargetPlatform == TargetPlatform.android
      ? _plugin
            .resolvePlatformSpecificImplementation<
              AndroidFlutterLocalNotificationsPlugin
            >()
      : null;
}
