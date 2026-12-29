namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Настройки ритма и рабочего окна. Модель принадлежит ядру: оболочка только
/// показывает значения из снимка и отправляет изменённые обратно в движок, не
/// зная ни диапазонов, ни правил ритма.
/// </summary>
/// <remarks>
/// Конструктор значения не проверяет: через него проходят доверенные настройки
/// — значения по умолчанию и настройки, восстановленные из хранилища. Ввод
/// пользователя проходит через <see cref="WorkDayEngine.UpdateSettings"/>, где
/// диапазоны проверяет <see cref="SettingsValidation"/>.
/// </remarks>
public sealed record RhythmSettings
{
    public RhythmSettings(
        ClockTime? workStart = null,
        ClockTime? workEnd = null,
        TimeSpan? shortRestInterval = null,
        TimeSpan? shortRestDuration = null,
        TimeSpan? longRestInterval = null,
        TimeSpan? longRestDuration = null,
        ClockTime? mealStart = null,
        TimeSpan? mealDuration = null,
        bool notificationsEnabled = true,
        bool soundEnabled = true,
        bool strictMode = false,
        bool minimizeToTray = false,
        bool launchAtStartup = false)
    {
        WorkStart = workStart ?? new ClockTime(9, 0);
        WorkEnd = workEnd ?? new ClockTime(18, 0);
        ShortRestInterval = shortRestInterval ?? TimeSpan.FromMinutes(25);
        ShortRestDuration = shortRestDuration ?? TimeSpan.FromMinutes(3);
        LongRestInterval = longRestInterval ?? TimeSpan.FromMinutes(90);
        LongRestDuration = longRestDuration ?? TimeSpan.FromMinutes(10);
        MealStart = mealStart ?? new ClockTime(13, 0);
        MealDuration = mealDuration ?? TimeSpan.FromMinutes(60);
        NotificationsEnabled = notificationsEnabled;
        SoundEnabled = soundEnabled;
        StrictMode = strictMode;
        MinimizeToTray = minimizeToTray;
        LaunchAtStartup = launchAtStartup;
    }

    /// <summary>
    /// Значения по умолчанию из спецификации: 09:00–18:00, короткий отдых
    /// каждые 25 минут по 3 минуты, длинный каждые 90 минут по 10 минут,
    /// обед в 13:00 на 60 минут.
    /// </summary>
    public static RhythmSettings Defaults { get; } = new();

    /// <summary>Минимальный интервал короткого отдыха.</summary>
    public static TimeSpan MinShortRestInterval { get; } = TimeSpan.FromMinutes(20);

    /// <summary>Максимальный интервал короткого отдыха.</summary>
    public static TimeSpan MaxShortRestInterval { get; } = TimeSpan.FromMinutes(30);

    /// <summary>Минимальная длительность короткого отдыха.</summary>
    public static TimeSpan MinShortRestDuration { get; } = TimeSpan.FromSeconds(20);

    /// <summary>Максимальная длительность короткого отдыха.</summary>
    public static TimeSpan MaxShortRestDuration { get; } = TimeSpan.FromMinutes(5);

    /// <summary>Минимальный интервал длинного отдыха.</summary>
    public static TimeSpan MinLongRestInterval { get; } = TimeSpan.FromHours(1);

    /// <summary>Максимальный интервал длинного отдыха.</summary>
    public static TimeSpan MaxLongRestInterval { get; } = TimeSpan.FromHours(2);

    /// <summary>Минимальная длительность длинного отдыха.</summary>
    public static TimeSpan MinLongRestDuration { get; } = TimeSpan.FromMinutes(5);

    /// <summary>Максимальная длительность длинного отдыха.</summary>
    public static TimeSpan MaxLongRestDuration { get; } = TimeSpan.FromMinutes(15);

    /// <summary>Начало рабочего окна в настенном времени.</summary>
    public ClockTime WorkStart { get; init; }

    /// <summary>Конец рабочего окна в настенном времени; всегда позже начала в пределах одних суток.</summary>
    public ClockTime WorkEnd { get; init; }

    /// <summary>Интервал работы между короткими отдыхами.</summary>
    public TimeSpan ShortRestInterval { get; init; }

    /// <summary>Плановая длительность короткого отдыха.</summary>
    public TimeSpan ShortRestDuration { get; init; }

    /// <summary>Интервал работы между длинными отдыхами.</summary>
    public TimeSpan LongRestInterval { get; init; }

    /// <summary>Плановая длительность длинного отдыха.</summary>
    public TimeSpan LongRestDuration { get; init; }

    /// <summary>Время суток, когда предлагается обед.</summary>
    public ClockTime MealStart { get; init; }

    /// <summary>Плановая длительность обеда.</summary>
    public TimeSpan MealDuration { get; init; }

    /// <summary>Напоминания включены. Ядро хранит только флаг, реализация — в оболочке.</summary>
    public bool NotificationsEnabled { get; init; }

    /// <summary>Звук напоминаний включён. Ядро хранит только флаг.</summary>
    public bool SoundEnabled { get; init; }

    /// <summary>
    /// Строгий режим включён: предложенный отдых начинается сам через 15 секунд,
    /// а оболочка удерживает внимание на отдыхе. Сам флаг ничего не запускает —
    /// правило автостарта живёт в движке.
    /// </summary>
    public bool StrictMode { get; init; }

    /// <summary>
    /// Действующий строгий режим: строгий режим — усиленное напоминание, поэтому
    /// без включённых напоминаний он не действует. Им пользуются и ядро, и
    /// оболочка.
    /// </summary>
    public bool StrictModeActive => StrictMode && NotificationsEnabled;

    /// <summary>
    /// Окно сворачивается в системный трей вместо закрытия. Ядро хранит только
    /// пользовательскую настройку: поведением окна управляет оболочка.
    /// </summary>
    public bool MinimizeToTray { get; init; }

    /// <summary>
    /// Приложение запускается вместе с системой. Ядро хранит только настройку;
    /// запись в системе делает оболочка.
    /// </summary>
    public bool LaunchAtStartup { get; init; }

    /// <summary>
    /// Рабочее окно для расчёта ритма; null, если начало не раньше конца.
    /// Движок хранит только допустимые настройки, поэтому у него окно всегда есть.
    /// </summary>
    public WorkWindow? WorkWindow =>
        WorkStart.CompareTo(WorkEnd) < 0 ? new WorkWindow(WorkStart, WorkEnd) : null;

    public override string ToString() =>
        $"RhythmSettings({WorkStart}–{WorkEnd}, " +
        $"short {ShortRestInterval}/{ShortRestDuration}, " +
        $"long {LongRestInterval}/{LongRestDuration}, " +
        $"meal {MealStart}/{MealDuration}, " +
        $"notifications {BoolText(NotificationsEnabled)}, sound {BoolText(SoundEnabled)}, " +
        $"strict {BoolText(StrictMode)}, tray {BoolText(MinimizeToTray)}, " +
        $"autostart {BoolText(LaunchAtStartup)})";

    private static string BoolText(bool value) => value ? "true" : "false";
}
