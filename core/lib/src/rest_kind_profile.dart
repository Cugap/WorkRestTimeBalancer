import 'rest_kind.dart';
import 'rhythm_settings.dart';

/// Предел ротации на обеде: обед — время поесть и отдохнуть, поэтому
/// упражнения идут только первые 5 минут (или весь обед, если он короче).
const Duration mealRotationDuration = Duration(minutes: 5);

/// Длительность ротации [kind] для плановой длительности отдыха
/// [plannedDuration]: короткий и длинный отдых ротируются целиком, обед — не
/// дольше [mealRotationDuration].
///
/// Единственное место, где плановая длительность отдыха превращается в
/// длительность ротации: профиль вида отдыха и движок спрашивают его, а не
/// повторяют правило обеда.
Duration restRotationDurationForPlanned(
  RestKind kind,
  Duration plannedDuration,
) => kind == RestKind.meal && plannedDuration > mealRotationDuration
    ? mealRotationDuration
    : plannedDuration;

/// Числа и правила вида отдыха для ритма.
///
/// Таблица ниже задаёт длительности и приоритет, а
/// [restRotationDurationForPlanned] — правило ротации. Остальной код
/// спрашивает их, а не повторяет `switch` по [RestKind]. Тексты экрана,
/// зависящие от вида отдыха, здесь не описываются.
final class RestKindProfile {
  const RestKindProfile({
    required this.duration,
    required this.rotationDuration,
    required this.priority,
  });

  /// Плановая длительность отдыха по действующим настройкам.
  final Duration Function(RhythmSettings settings) duration;

  /// Сколько длится ротация упражнений по действующим настройкам: короткий и
  /// длинный отдых ротируются целиком, обед — не дольше [mealRotationDuration].
  final Duration Function(RhythmSettings settings) rotationDuration;

  /// Порядок при совпадении моментов: меньше — важнее. Обед вытесняет длинный
  /// отдых, длинный — короткий, поэтому отдыхи не идут очередью.
  final int priority;
}

final Map<RestKind, RestKindProfile> _profiles = {
  RestKind.short: RestKindProfile(
    duration: (settings) => settings.shortRestDuration,
    rotationDuration: (settings) => restRotationDurationForPlanned(
      RestKind.short,
      settings.shortRestDuration,
    ),
    priority: 2,
  ),
  RestKind.long: RestKindProfile(
    duration: (settings) => settings.longRestDuration,
    rotationDuration: (settings) => restRotationDurationForPlanned(
      RestKind.long,
      settings.longRestDuration,
    ),
    priority: 1,
  ),
  RestKind.meal: RestKindProfile(
    duration: (settings) => settings.mealDuration,
    rotationDuration: (settings) =>
        restRotationDurationForPlanned(RestKind.meal, settings.mealDuration),
    priority: 0,
  ),
};

/// Свойства [kind]: длительности и приоритет.
RestKindProfile restKindProfile(RestKind kind) => _profiles[kind]!;

/// Плановая длительность [kind] по настройкам [settings].
Duration restDuration(RestKind kind, RhythmSettings settings) =>
    restKindProfile(kind).duration(settings);

/// Длительность ротации упражнений [kind] по настройкам [settings].
///
/// Профиль вида отдыха делегирует расчёт [restRotationDurationForPlanned].
Duration restRotationDuration(RestKind kind, RhythmSettings settings) =>
    restKindProfile(kind).rotationDuration(settings);

/// Порядок выбора [kind] при совпадении моментов: обед, длинный, короткий.
int restPriority(RestKind kind) => restKindProfile(kind).priority;
