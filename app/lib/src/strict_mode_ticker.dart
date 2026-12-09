import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:work_rest_core/work_rest_core.dart';

import 'clock.dart';
import 'desktop/strict_hold.dart';

/// Секундный тик строгого режима.
///
/// В отличие от [ScreenTicker] экрана, он не останавливается, когда окно
/// скрыто или свёрнуто: строгий режим должен замечать предложение и начинать
/// отдых, пока приложение работает в трее. Тик идёт только пока действует
/// строгий режим и рабочий день активен — идёт, предложен отдых или идёт
/// отдых; на паузе и в завершённом дне он не нужен.
///
/// Каждый тик берёт снимок ядра часами оболочки: ядро само догоняет время,
/// предлагает отдых и запускает автостарт. Новые события журнала сообщаются
/// оболочке, чтобы документ сохранился, а меню трея пересобралось.
final class StrictModeTicker {
  StrictModeTicker({
    required this.engine,
    required this.clock,
    required this.onStateChanged,
    required this.onOpenRestScreen,
    bool Function()? isRestScreenOpen,
    StrictHoldPort? holdPort,
    this.holdsWindow = false,
    this.onSnapshot,
    this.onDiagnostic,
    this.onOffer,
  }) : isRestScreenOpen = isRestScreenOpen ?? _noRestScreen,
       _hold = holdPort == null ? null : StrictHoldController(holdPort),
       _seenEvents = engine.document().journal.length;

  final WorkDayEngine engine;
  final Clock clock;

  /// Вызывается, когда в журнале появились новые события: оболочка сохраняет
  /// документ и пересобирает меню трея.
  final VoidCallback onStateChanged;

  /// Открыть экран отдыха: тикер только решает, когда это нужно, а маршрут
  /// строит оболочка.
  final VoidCallback onOpenRestScreen;

  /// Открыт ли сейчас экран отдыха, неважно кем — тикером, уведомлением или
  /// кнопкой на главном экране. Открытый экран тикер не дублирует.
  final bool Function() isRestScreenOpen;

  /// Платформа удерживает окно на строгом отдыхе (Windows). Тогда экран
  /// отдыха обязателен: полноэкранное удержанное окно не должно показывать
  /// экран работы, даже если человек закрыл предложение.
  final bool holdsWindow;

  /// Удержание окна; null — удержания на платформе нет.
  final StrictHoldController? _hold;

  /// Каждый снимок тика, который нужен оболочке помимо удержания: например,
  /// Android-флаг «экран включён» из тикета 07. Это шов композиции тикетов
  /// 06 и 07: тикер не знает о флаге экрана, а оболочка подписывается на
  /// снимки. Контроллер сам решает, менять ли платформу, поэтому повторные
  /// вызовы ничего не переставляют.
  final void Function(WorkDaySnapshot snapshot)? onSnapshot;

  /// Диагностика: паузы тикера и события журнала. Null — журнал не ведётся.
  final void Function(String message)? onDiagnostic;

  /// Новое предложение отдыха. Оболочка показывает его нативно, чтобы
  /// уведомление с полноэкранным намерением подняло Activity и после долгого
  /// фона. Вызывается один раз на предложение.
  final void Function(WorkDaySnapshot snapshot, WorkDayEvent offer)? onOffer;

  Timer? _timer;

  /// Момент последнего тика или пересчёта: по разрыву видно, замораживала ли
  /// система приложение.
  DateTime? _lastTickAt;

  /// Последний момент, когда тикер просыпался. Нужен экрану диагностики.
  DateTime? get lastTickAt => _lastTickAt;

  /// Сколько событий журнала уже видел тикер. Первое наблюдение не считается
  /// изменением: приложение только что прочитало документ, и сохранять его
  /// незачем.
  int _seenEvents;

  /// Последнее предложение, для которого экран уже открывали. Сравнивается
  /// целиком, а не только фаза: второе предложение после отложения — другое
  /// событие журнала и должно открыть экран снова.
  ({int index, WorkDayEvent event})? _handledOffer;

  /// Идёт ли сейчас секундный тик. Нужен диагностике: по нему видно, работает
  /// ли строгий режим в фоне.
  bool get isRunning => _timer != null;

  /// Идёт ли сейчас секундный тик. Нужен тестам: тикер запускается и
  /// останавливается по настройке и фазе дня.
  @visibleForTesting
  bool get isTicking => isRunning;

  /// Пересчитать необходимость тика по текущему снимку ядра. Вызывается при
  /// старте приложения, смене настроек и возврате из фона.
  void recompute() {
    // Разрыв имеет смысл только если тикер уже шёл: иначе пауза ожидаема.
    if (_timer != null) {
      _noteTickGap(clock.now());
    }
    final snapshot = engine.snapshot(clock.now());
    _observe(snapshot);
    onSnapshot?.call(snapshot);
    _syncHold(snapshot);
    _syncTimer(snapshot);
  }

  /// Остановить тик: экран приложения закрывается.
  void dispose() {
    _timer?.cancel();
    _timer = null;
    final hold = _hold;
    if (hold != null) {
      unawaited(hold.release());
    }
  }

  void _syncTimer(WorkDaySnapshot snapshot) {
    if (_shouldTick(snapshot)) {
      _timer ??= Timer.periodic(const Duration(seconds: 1), (_) => _tick());
      return;
    }
    _timer?.cancel();
    _timer = null;
  }

  bool _shouldTick(WorkDaySnapshot snapshot) =>
      snapshot.settings.strictModeActive &&
      switch (snapshot.phase) {
        WorkDayPhase.running ||
        WorkDayPhase.restOffered ||
        WorkDayPhase.resting => true,
        WorkDayPhase.notStarted ||
        WorkDayPhase.paused ||
        WorkDayPhase.finished => false,
      };

  void _tick() {
    _noteTickGap(clock.now());
    final snapshot = engine.snapshot(clock.now());
    _observe(snapshot);
    onSnapshot?.call(snapshot);
    _openOfferScreenIfNeeded(snapshot);
    _syncHold(snapshot);
    _syncTimer(snapshot);
  }

  /// Удержание ведёт контроллер тикета 05: он сам сравнивает желаемое
  /// состояние с текущим и зовёт порт только на переходах.
  void _syncHold(WorkDaySnapshot snapshot) {
    final hold = _hold;
    if (hold != null) {
      unawaited(hold.sync(snapshot));
    }
  }

  /// Сообщить оболочке, что журнал вырос: документ нужно сохранить, а меню
  /// трея — пересобрать. Первое наблюдение молча запоминает размер журнала.
  void _observe(WorkDaySnapshot snapshot) {
    if (snapshot.events.length == _seenEvents) {
      return;
    }
    _seenEvents = snapshot.events.length;
    final last = snapshot.events.last;
    onDiagnostic?.call(
      'событие: ${last.type.name} в ${last.at.toIso8601String()}',
    );
    onStateChanged();
  }

  /// Заметить, что тикер не просыпался дольше пары секунд. В строгом режиме
  /// это значит, что система заморозила процесс: автостарт мог не сработать.
  void _noteTickGap(DateTime now) {
    final last = _lastTickAt;
    if (last != null) {
      final gap = now.difference(last);
      if (gap > const Duration(seconds: 2)) {
        final value = gap.inMinutes >= 1
            ? '${gap.inMinutes} мин'
            : '${gap.inSeconds} с';
        onDiagnostic?.call('тикер не тикал $value');
      }
    }
    _lastTickAt = now;
  }

  /// Открыть экран отдыха на новом предложении. Предложение опознаётся по
  /// последнему событию журнала: экран, открытый уведомлением, не дублируется,
  /// а закрытый человеком не открывается повторно, пока отдых не предложат
  /// заново (например, после отложения).
  void _openOfferScreenIfNeeded(WorkDaySnapshot snapshot) {
    final offer = _currentOffer(snapshot);
    if (offer == null) {
      return;
    }
    if (snapshot.phase == WorkDayPhase.restOffered) {
      if (offer == _handledOffer) {
        return;
      }
      // Отметка ставится до открытия: следующий тик не должен открыть второй
      // экран, даже если маршрут уже строится.
      _handledOffer = offer;
      onOffer?.call(snapshot, offer.event);
      if (isRestScreenOpen()) {
        return;
      }
      onDiagnostic?.call('открыт экран предложения');
      onOpenRestScreen();
      return;
    }
    // Удержанное окно Windows на отдыхе обязано показывать экран отдыха, а не
    // работу: даже если человек закрыл предложение на разрешённой платформе,
    // на первом же тике отдыха экран открывается заново.
    if (snapshot.phase == WorkDayPhase.resting &&
        holdsWindow &&
        !isRestScreenOpen()) {
      _handledOffer = offer;
      onOpenRestScreen();
    }
  }

  /// Запомнить текущее предложение как показанное. Оболочка зовёт это, когда
  /// экран отдыха открыт уведомлением или кнопкой: закрытый человеком экран
  /// не должен открываться тикером заново в том же предложении.
  void markCurrentOfferHandled() {
    markOfferHandled(engine.snapshot(clock.now()));
  }

  /// То же по уже взятому снимку: оболочка не берёт второй снимок ради метки.
  void markOfferHandled(WorkDaySnapshot snapshot) {
    final offer = _currentOffer(snapshot);
    if (offer != null) {
      _handledOffer = offer;
    }
  }

  ({int index, WorkDayEvent event})? _currentOffer(WorkDaySnapshot snapshot) {
    final events = snapshot.events;
    for (var index = events.length - 1; index >= 0; index--) {
      if (events[index].type == WorkDayEventType.restOffered) {
        return (index: index, event: events[index]);
      }
    }
    return null;
  }
}

bool _noRestScreen() => false;
