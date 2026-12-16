/// Разрешение на полноэкранные уведомления. На Android 14+ без него строгий
/// режим не разбудит заблокированный экран.
///
/// [unknown] — платформа не знает такого разрешения (например, Windows) или
/// прочитать его не удалось: экран настроек не показывает строку и ничего не
/// обещает.
enum FullScreenIntentPermission {
  unknown('неизвестно'),
  granted('разрешены'),
  denied('запрещены');

  const FullScreenIntentPermission(this.label);

  /// Короткая подпись для диагностики.
  final String label;

  /// Платформа знает состояние разрешения.
  bool get isKnown => this != unknown;

  /// Разрешение выдано.
  bool get isGranted => this == granted;

  /// Разрешение запрещено: его можно попросить.
  bool get isDenied => this == denied;

  /// Объяснение для экрана настроек; null — состояние неизвестно.
  String? get explanation => switch (this) {
    unknown => null,
    granted =>
      'Строгий режим сможет разбудить заблокированный экран: '
          'разрешение на полноэкранные уведомления выдано',
    denied =>
      'Строгий режим не сможет разбудить заблокированный экран: '
          'нет разрешения на полноэкранные уведомления',
  };
}

/// Разрешения, от которых зависят напоминания.
///
/// Ядро решает, когда напоминать, а платформа — можно ли это делать точно и
/// вообще. Экран настроек показывает состояние честно, чтобы неточные
/// напоминания не выглядели поломкой.
final class ReminderStatus {
  const ReminderStatus({
    required this.exactAlarms,
    required this.notificationsAllowed,
    this.fullScreenIntent = FullScreenIntentPermission.unknown,
    this.batteryOptimizationsIgnored,
    this.onlyWhileRunning = false,
    this.oemBackgroundHint = false,
  });

  /// Разрешены точные будильники: напоминание приходит в назначенную минуту.
  final bool exactAlarms;

  /// Система разрешает показывать уведомления приложения.
  final bool notificationsAllowed;

  /// Система разрешает полноэкранные уведомления: на Android 14+ без этого
  /// строгий режим не разбудит заблокированный экран.
  final FullScreenIntentPermission fullScreenIntent;

  /// Оптимизация батареи отключена для приложения. Null — платформа не знает
  /// (например, Windows) или прочитать не удалось. Включённая оптимизация
  /// может заморозить фоновый процесс, и строгий отдых не начнётся сам.
  final bool? batteryOptimizationsIgnored;

  /// Напоминания приходят, только пока приложение запущено: после выхода
  /// приложения система их не разбудит. По умолчанию false — как на Android и
  /// Windows, где напоминания планирует система.
  final bool onlyWhileRunning;

  /// Показывать подсказку про автозапуск, фоновую активность и показ на
  /// экране блокировки в прошивках Android (realme, Xiaomi и другие). На
  /// Windows и Linux таких настроек прошивки нет, поэтому по умолчанию false.
  final bool oemBackgroundHint;

  @override
  bool operator ==(Object other) =>
      other is ReminderStatus &&
      other.exactAlarms == exactAlarms &&
      other.notificationsAllowed == notificationsAllowed &&
      other.fullScreenIntent == fullScreenIntent &&
      other.batteryOptimizationsIgnored == batteryOptimizationsIgnored &&
      other.onlyWhileRunning == onlyWhileRunning &&
      other.oemBackgroundHint == oemBackgroundHint;

  @override
  int get hashCode => Object.hash(
    exactAlarms,
    notificationsAllowed,
    fullScreenIntent,
    batteryOptimizationsIgnored,
    onlyWhileRunning,
    oemBackgroundHint,
  );

  @override
  String toString() =>
      'ReminderStatus(exact: $exactAlarms, allowed: $notificationsAllowed, '
      'fullScreenIntent: $fullScreenIntent, '
      'batteryOptimizationsIgnored: $batteryOptimizationsIgnored, '
      'onlyWhileRunning: $onlyWhileRunning, '
      'oemBackgroundHint: $oemBackgroundHint)';
}

/// Источник состояния разрешений напоминаний. Экран настроек читает его и
/// просит систему выдать точные будильники; ядро об этом ничего не знает.
abstract interface class ReminderStatusSource {
  /// Текущее состояние разрешений.
  Future<ReminderStatus> read();

  /// Попросить разрешение на точные будильники, открыв системный экран.
  Future<ReminderStatus> requestExactAlarms();

  /// Попросить разрешение на полноэкранные уведомления: на Android без него
  /// строгий режим не разбудит заблокированный экран.
  Future<ReminderStatus> requestFullScreenIntent();
}

/// Доступ, которого не хватает действующему строгому режиму: что не так, к
/// чему приводит и как это исправить.
final class CapabilityProblem {
  const CapabilityProblem({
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

/// Знание о нехватке доступов живёт рядом с самим состоянием разрешений, а не
/// в экране: главный экран только показывает готовый список.
extension ReminderStatusCapabilities on ReminderStatus {
  /// Доступы, которых не хватает строгому режиму. Проверяются только те,
  /// которые приложение умеет читать; автозапуск и показ на замке остаются
  /// ручной проверкой.
  List<CapabilityProblem> capabilityProblems(ReminderStatusSource source) => [
    if (!notificationsAllowed)
      const CapabilityProblem(
        id: 'notifications',
        title: 'Уведомления запрещены',
        consequence:
            'Напоминания не приходят, поэтому строгий режим не сможет '
            'предложить отдых. Разрешите уведомления в настройках Android.',
      ),
    if (!exactAlarms)
      CapabilityProblem(
        id: 'exactAlarms',
        title: 'Нет точных будильников',
        consequence:
            'Система может задержать напоминание, и отдых начнётся не вовремя.',
        request: source.requestExactAlarms,
      ),
    if (fullScreenIntent.isDenied)
      CapabilityProblem(
        id: 'fullScreenIntent',
        title: 'Нет полноэкранных уведомлений',
        consequence:
            'Строгий режим не разбудит заблокированный экран: останется '
            'только обычное уведомление.',
        request: source.requestFullScreenIntent,
      ),
    if (batteryOptimizationsIgnored == false)
      const CapabilityProblem(
        id: 'battery',
        title: 'Включена оптимизация батареи',
        consequence:
            'Система может заморозить приложение в фоне, и отдых не начнётся '
            'сам. Отключите оптимизацию для приложения в настройках батареи.',
      ),
  ];
}
