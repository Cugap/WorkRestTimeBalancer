using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Desktop;

/// <summary>
/// Результат согласования желаемых настроек с возможностями платформы:
/// скорректированные настройки и предупреждения для пользователя.
/// </summary>
public sealed record SettingsReconciliation(RhythmSettings Settings, IReadOnlyList<string> Warnings);

/// <summary>
/// Возможности платформы: вход — вид платформы и факты о трее (доступность,
/// результат пробы StatusNotifierHost). Модуль выводит доступность строгого
/// режима и трея, согласует настройки с возможностями и содержит платформенный
/// wording. Правило «строгий режим требует работающий трей на Linux и
/// отсутствует на macOS» записано здесь один раз (ADR-0013, ADR-0016).
/// </summary>
/// <param name="Platform">Вид платформы, переданный головой приложения.</param>
/// <param name="TrayAvailable">Факт о трее: поднят ли он (на Linux — результат пробы).</param>
public sealed record PlatformCapabilities(PlatformKind Platform, bool TrayAvailable)
{
    private const string StatusNotifierHostRequirement =
        "нужен хост StatusNotifierItem (расширение AppIndicator, например в GNOME)";

    public bool IsSupported =>
        Platform is PlatformKind.Windows or PlatformKind.Linux or PlatformKind.MacOS;

    public bool SupportsStrictMode =>
        Platform is PlatformKind.Windows or PlatformKind.Linux;

    public bool TrayNeedsStatusNotifierHost =>
        Platform == PlatformKind.Linux;

    public bool StrictModeAvailable =>
        SupportsStrictMode && (!TrayNeedsStatusNotifierHost || TrayAvailable);

    /// <summary>
    /// Показывать ли переключатель «Сворачивать в трей»: на macOS жизнь приложения
    /// держат Dock и значок в строке меню, поэтому переключателя там нет.
    /// </summary>
    public bool ShowsMinimizeToTrayToggle =>
        Platform != PlatformKind.MacOS;

    /// <summary>
    /// Живёт ли значок трея в строке меню: на macOS это так, и тексты настроек
    /// говорят о строке меню, а не о панели задач Windows.
    /// </summary>
    public bool TrayLivesInMenuBar =>
        Platform == PlatformKind.MacOS;

    /// <summary>
    /// Согласование «желаемые настройки + возможности → скорректированные
    /// настройки + предупреждения»: недоступные платформа настройки выключаются,
    /// и о каждом реальном выключении выдаётся общее предупреждение. Его
    /// используют путь старта и путь импорта, поэтому wording у них общий.
    /// </summary>
    public SettingsReconciliation Reconcile(RhythmSettings desired)
    {
        var settings = desired;
        var warnings = new List<string>();
        if (!StrictModeAvailable && settings.StrictMode)
        {
            settings = settings with { StrictMode = false };
            warnings.Add(StrictModeDisabledNotice);
        }

        if (!TrayAvailable && settings.MinimizeToTray)
        {
            settings = settings with { MinimizeToTray = false };
            warnings.Add(TrayDisabledNotice);
        }

        return new SettingsReconciliation(settings, warnings);
    }

    /// <summary>
    /// Interlock: строгий режим действует, только когда он доступен платформе
    /// и включён вместе с напоминаниями.
    /// </summary>
    public bool StrictModeActive(bool strictMode, bool notificationsEnabled) =>
        StrictModeAvailable && strictMode && notificationsEnabled;

    public string StrictModeSubtitle => StrictModeAvailable
        ? TrayNeedsStatusNotifierHost
            ? "Через 15 секунд предложенный отдых начнётся сам: окно выйдет на " +
              "весь экран и удержит внимание в пределах возможностей " +
              "рабочего окружения; на Wayland композитор может не дать " +
              "удержать окно поверх других"
            : "Через 15 секунд предложенный отдых начнётся сам: " +
              "приложение выйдет на передний план и удержит внимание " +
              "на отдыхе в пределах возможностей системы"
        : StrictModeUnavailableReason;

    public string TraySubtitle(bool strictModeActive)
    {
        if (!TrayAvailable)
        {
            return TrayNeedsStatusNotifierHost
                ? $"Трей недоступен: {StatusNotifierHostRequirement}. " +
                  "Пока его нет, окно закрывается как обычно"
                : "Трей недоступен: пока его нет, окно закрывается как обычно";
        }

        if (strictModeActive)
        {
            return "Строгому режиму нужен запущенный процесс, " +
                   "поэтому окно сворачивается в трей. Чтобы " +
                   "изменить, выключите строгий режим";
        }

        return TrayNeedsStatusNotifierHost
            ? "Выключено: крестик закрывает приложение. " +
              "Включено: свёрнутое или закрытое окно прячется в трей, " +
              "ритм и напоминания продолжаются, а значок живёт в области " +
              "уведомлений"
            : "Выключено: крестик закрывает приложение. " +
              "Включено: свёрнутое или закрытое окно " +
              "прячется в трей, ритм и напоминания " +
              "продолжаются, а значок живёт в области " +
              "уведомлений — если его не видно, откройте " +
              "«Показать скрытые значки» на панели задач";
    }

    public string LaunchAtStartupSubtitle
    {
        get
        {
            if (!StrictModeAvailable)
            {
                return "Приложение стартует автоматически при входе в систему. " +
                       "Без автозапуска после перезагрузки оно не запустится, " +
                       "пока его не откроют вручную";
            }

            return TrayNeedsStatusNotifierHost
                ? "Приложение стартует автоматически при входе в систему. " +
                  "Без автозапуска после перезагрузки строгий режим не " +
                  "работает, пока приложение не запустят вручную"
                : "Приложение стартует автоматически при входе в Windows. " +
                  "Без автозапуска после перезагрузки строгий режим не " +
                  "работает, пока приложение не запустят вручную";
        }
    }

    public string TrayFailureReason => TrayNeedsStatusNotifierHost
        ? $"Трей недоступен: {StatusNotifierHostRequirement}"
        : "Система не разрешила свернуть окно в трей";

    private string StrictModeDisabledNotice =>
        $"{StrictModeUnavailableReason}, поэтому он выключен";

    private string TrayDisabledNotice => TrayNeedsStatusNotifierHost
        ? $"Трей недоступен: {StatusNotifierHostRequirement}, поэтому сворачивание в трей выключено"
        : "Трей недоступен, поэтому сворачивание в трей выключено";

    private string StrictModeUnavailableReason => TrayLivesInMenuBar
        ? "На macOS строгий режим пока недоступен"
        : TrayNeedsStatusNotifierHost && SupportsStrictMode
            ? $"Строгий режим недоступен: {StatusNotifierHostRequirement}"
            : "Строгий режим на этой платформе пока недоступен";
}
