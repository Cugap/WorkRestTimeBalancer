using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.ViewModels;

public enum SettingsField
{
    WorkStart,
    WorkEnd,
    ShortRestInterval,
    ShortRestDuration,
    LongRestInterval,
    LongRestDuration,
    MealStart,
    MealDuration,
}

public static class SettingsFieldInfo
{
    private sealed record Definition(string Key, string Label, string Hint);

    private static readonly IReadOnlyDictionary<SettingsField, Definition> Definitions =
        new Dictionary<SettingsField, Definition>
        {
            [SettingsField.WorkStart] = new("work-start", "Начало рабочего окна", "ЧЧ:ММ"),
            [SettingsField.WorkEnd] = new("work-end", "Конец рабочего окна", "ЧЧ:ММ"),
            [SettingsField.ShortRestInterval] = new(
                "short-rest-interval", "Короткий отдых, интервал, мин", "20–30"),
            [SettingsField.ShortRestDuration] = new(
                "short-rest-duration", "Короткий отдых, длительность, с", "20–300"),
            [SettingsField.LongRestInterval] = new(
                "long-rest-interval", "Длинный отдых, интервал, мин", "60–120"),
            [SettingsField.LongRestDuration] = new(
                "long-rest-duration", "Длинный отдых, длительность, мин", "5–15"),
            [SettingsField.MealStart] = new("meal-start", "Обед, время", "ЧЧ:ММ"),
            [SettingsField.MealDuration] = new(
                "meal-duration", "Обед, длительность, мин", "больше нуля"),
        };

    private static Definition For(SettingsField field) =>
        Definitions.TryGetValue(field, out var definition)
            ? definition
            : throw new ArgumentOutOfRangeException(nameof(field));

    public static string Key(SettingsField field) => For(field).Key;

    public static string Label(SettingsField field) => For(field).Label;

    public static string Hint(SettingsField field) => For(field).Hint;
}

public sealed partial class SettingsFieldViewModel : ObservableObject
{
    [ObservableProperty]
    private string _text = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    public SettingsFieldViewModel(SettingsField field)
    {
        Field = field;
        Key = SettingsFieldInfo.Key(field);
    }

    public SettingsField Field { get; }

    public string Key { get; }

    public string Label => SettingsFieldInfo.Label(Field);

    public string Hint => SettingsFieldInfo.Hint(Field);

    public string ControlKey => $"settings-{Key}";

    public string ErrorKey => $"settings-error-{Key}";

    public bool HasError => ErrorMessage is not null;

    public void SetError(string? message)
    {
        ErrorMessage = message;
        OnPropertyChanged(nameof(HasError));
    }
}

/// <summary>Экран настроек: значения из снимка ядра и изменённые обратно в движок.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private const string StatusNotifierHostRequirement =
        "нужен хост StatusNotifierItem (расширение AppIndicator, например в GNOME)";

    private readonly WorkDayEngine _engine;
    private readonly IClock _clock;
    private readonly DocumentTransfer _transfer;
    private readonly Action _onStateChanged;
    private readonly Action _onClose;
    private readonly IReminderStatusSource? _reminderStatus;
    private readonly IDesktopPreferences? _desktop;
    private readonly DiagnosticsController? _diagnostics;
    private readonly Func<Task>? _openDiagnostics;
    private readonly Action<string>? _log;
    private readonly ObservableCollection<SettingsFieldViewModel> _fields;
    private readonly Dictionary<SettingsField, SettingsFieldViewModel> _fieldByValue;

    private SettingsField? _errorField;
    private string? _errorText;
    private string? _transferError;
    private RejectionReason? _currentViolation;
    private string? _desktopError;
    private List<string> _desktopNotices = new();
    private PersistedDocument? _pendingImport;

    private bool _notificationsEnabled = true;
    private bool _soundEnabled = true;
    private bool _strictMode;
    private bool _minimizeToTray;
    private bool _launchAtStartup;

    [ObservableProperty]
    private bool _isImportConfirmationOpen;

    public SettingsViewModel(
        WorkDayEngine engine,
        IClock clock,
        DocumentTransfer transfer,
        Action? onStateChanged = null,
        Action? onClose = null,
        IReminderStatusSource? reminderStatus = null,
        IDesktopPreferences? desktop = null,
        DiagnosticsController? diagnostics = null,
        Func<Task>? openDiagnostics = null,
        Action<string>? log = null)
    {
        _engine = engine;
        _clock = clock;
        _transfer = transfer;
        _onStateChanged = onStateChanged ?? (() => { });
        _onClose = onClose ?? (() => { });
        _reminderStatus = reminderStatus;
        _desktop = desktop;
        _diagnostics = diagnostics;
        _openDiagnostics = openDiagnostics;
        _log = log;

        _fields = new ObservableCollection<SettingsFieldViewModel>();
        _fieldByValue = new Dictionary<SettingsField, SettingsFieldViewModel>();
        foreach (var field in Enum.GetValues<SettingsField>())
        {
            var viewModel = new SettingsFieldViewModel(field);
            _fields.Add(viewModel);
            _fieldByValue[field] = viewModel;
        }

        Permissions = reminderStatus is null ? null : new ReminderPermissionsViewModel(reminderStatus);
        var settings = CurrentSettings();
        Fill(settings);
        _currentViolation = SettingsValidation.Violation(settings);
        FillSwitchMirrors(settings);
    }

    public IReadOnlyList<SettingsFieldViewModel> Fields => _fields;

    public ReminderPermissionsViewModel? Permissions { get; }

    public bool HasReminderStatus => Permissions is not null;

    public bool HasDiagnostics => _diagnostics is not null;

    public bool HasDesktopSettings => _desktop?.IsSupported ?? false;

    public string ImportConfirmationText =>
        "Заменить настройки и журнал событий данными из файла? " +
        $"В файле событий: {_pendingImport?.Journal.Count ?? 0}. " +
        "Идущий рабочий день, отдых и предложение отдыха не изменятся.";

    public bool HasCurrentViolation => _currentViolation is not null;

    public string CurrentViolationText => _currentViolation is { } violation
        ? "Текущие настройки недопустимы: " +
          $"{Labels.RejectionText(violation)}. " +
          "Пока значение не исправлено, сохранение отклоняется; " +
          "«По умолчанию» вернёт исходные значения."
        : string.Empty;

    public bool HasGeneralError => _errorField is null && _errorText is not null;

    public string GeneralErrorText => _errorText ?? string.Empty;

    public bool HasTransferError => _transferError is not null;

    public string TransferErrorText => _transferError ?? string.Empty;

    public bool HasDesktopError => _desktopError is not null;

    public string DesktopErrorText => _desktopError ?? string.Empty;

    public bool HasDesktopNotice => _desktopNotices.Count > 0;

    public string DesktopNoticeText => string.Join(" ", _desktopNotices);

    public string StrictModeSubtitle
    {
        get
        {
            if (!StrictModeAvailable)
            {
                if (UsesMacOsTexts)
                {
                    return "На macOS строгий режим пока недоступен";
                }

                return UsesLinuxTexts && StrictModeSupported
                    ? $"Строгий режим недоступен: {StatusNotifierHostRequirement}"
                    : "Строгий режим на этой платформе пока недоступен";
            }

            return UsesLinuxTexts
                ? "Через 15 секунд предложенный отдых начнётся сам: окно выйдет на " +
                  "весь экран и удержит внимание в пределах возможностей " +
                  "рабочего окружения; на Wayland композитор может не дать " +
                  "удержать окно поверх других"
                : "Через 15 секунд предложенный отдых начнётся сам: " +
                  "приложение выйдет на передний план и удержит внимание " +
                  "на отдыхе в пределах возможностей системы";
        }
    }

    public string TraySubtitle
    {
        get
        {
            if (!TrayAvailable)
            {
                return UsesLinuxTexts
                    ? $"Трей недоступен: {StatusNotifierHostRequirement}. " +
                      "Пока его нет, окно закрывается как обычно"
                    : "Трей недоступен: пока его нет, окно закрывается как обычно";
            }

            if (StrictModeActive)
            {
                return "Строгому режиму нужен запущенный процесс, " +
                       "поэтому окно сворачивается в трей. Чтобы " +
                       "изменить, выключите строгий режим";
            }

            if (UsesLinuxTexts)
            {
                return "Выключено: крестик закрывает приложение. " +
                       "Включено: свёрнутое или закрытое окно прячется в трей, " +
                       "ритм и напоминания продолжаются, а значок живёт в области " +
                       "уведомлений";
            }

            if (UsesMacOsTexts)
            {
                return "Выключено: крестик закрывает приложение. " +
                       "Включено: свёрнутое или закрытое окно прячется в трей, " +
                       "ритм и напоминания продолжаются, а значок живёт " +
                       "в строке меню";
            }

            return "Выключено: крестик закрывает приложение. " +
                   "Включено: свёрнутое или закрытое окно " +
                   "прячется в трей, ритм и напоминания " +
                   "продолжаются, а значок живёт в области " +
                   "уведомлений — если его не видно, откройте " +
                   "«Показать скрытые значки» на панели задач";
        }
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

            if (UsesLinuxTexts)
            {
                return "Приложение стартует автоматически при входе в систему. " +
                       "Без автозапуска после перезагрузки строгий режим не " +
                       "работает, пока приложение не запустят вручную";
            }

            return "Приложение стартует автоматически при входе в Windows. " +
                   "Без автозапуска после перезагрузки строгий режим не " +
                   "работает, пока приложение не запустят вручную";
        }
    }

    public bool NotificationsEnabled => _notificationsEnabled;

    public bool SoundEnabled => _soundEnabled;

    public bool StrictMode => _strictMode;

    public bool MinimizeToTray => _minimizeToTray;

    public bool LaunchAtStartup => _launchAtStartup;

    public bool StrictModeSwitchEnabled => StrictModeAvailable;

    public bool MinimizeToTraySwitchValue => StrictModeActive || MinimizeToTray;

    public bool MinimizeToTraySwitchEnabled => !StrictModeActive && TrayAvailable;

    /// <summary>Строка «Сворачивать в трей»: на macOS её нет — приложение держат Dock и значок в строке меню.</summary>
    public bool MinimizeToTrayRowVisible =>
        HasDesktopSettings && (_desktop?.ShowsMinimizeToTrayToggle ?? true);

    public bool LaunchAtStartupSwitchEnabled => true;

    public string NotificationsTitle => "Напоминания";

    public string NotificationsSubtitle => "Уведомление, когда пора отдохнуть";

    public string SoundTitle => "Звук напоминаний";

    public string SoundSubtitle => "Выключенный звук не мешает окружающим";

    public string StrictModeTitle => "Строгий режим";

    public string MinimizeToTrayTitle => "Сворачивать в трей";

    public string LaunchAtStartupTitle => "Запускать вместе с системой";

    public string DiagnosticsButtonLabel => "Диагностика напоминаний";

    public string SaveLabel => "Сохранить";

    public string DefaultsLabel => "По умолчанию";

    public string DataSectionTitle => "Данные";

    public string ExportLabel => "Экспорт в файл";

    public string ImportLabel => "Импорт из файла";

    public string ImportDialogTitle => "Импорт данных";

    public string ImportCancelLabel => "Отмена";

    public string ImportConfirmLabel => "Заменить";

    public string CurrentFormatErrorText => "Проверьте формат значения";

    private bool UsesLinuxTexts =>
        HasDesktopSettings && (_desktop?.TrayNeedsStatusNotifierHost ?? false);

    private bool UsesMacOsTexts =>
        HasDesktopSettings && (_desktop?.TrayLivesInMenuBar ?? false);

    private bool StrictModeSupported =>
        HasDesktopSettings ? _desktop!.SupportsStrictMode : true;

    private bool StrictModeAvailable =>
        HasDesktopSettings ? _desktop!.StrictModeAvailable : true;

    private bool TrayAvailable => _desktop?.TrayAvailable ?? false;

    private bool StrictModeActive =>
        StrictModeAvailable && StrictMode && NotificationsEnabled;

    private string TrayFailureReason => UsesLinuxTexts
        ? $"Трей недоступен: {StatusNotifierHostRequirement}"
        : "Система не разрешила свернуть окно в трей";

    [RelayCommand]
    private void Back() => _onClose();

    [RelayCommand]
    public void Save()
    {
        var workStart = ParseClockTime(Text(SettingsField.WorkStart));
        if (workStart is null)
        {
            ReportFormat(SettingsField.WorkStart);
            return;
        }

        var workEnd = ParseClockTime(Text(SettingsField.WorkEnd));
        if (workEnd is null)
        {
            ReportFormat(SettingsField.WorkEnd);
            return;
        }

        var shortRestInterval = ParseMinutes(Text(SettingsField.ShortRestInterval));
        if (shortRestInterval is null)
        {
            ReportFormat(SettingsField.ShortRestInterval);
            return;
        }

        var shortRestDuration = ParseSeconds(Text(SettingsField.ShortRestDuration));
        if (shortRestDuration is null)
        {
            ReportFormat(SettingsField.ShortRestDuration);
            return;
        }

        var longRestInterval = ParseMinutes(Text(SettingsField.LongRestInterval));
        if (longRestInterval is null)
        {
            ReportFormat(SettingsField.LongRestInterval);
            return;
        }

        var longRestDuration = ParseMinutes(Text(SettingsField.LongRestDuration));
        if (longRestDuration is null)
        {
            ReportFormat(SettingsField.LongRestDuration);
            return;
        }

        var mealStart = ParseClockTime(Text(SettingsField.MealStart));
        if (mealStart is null)
        {
            ReportFormat(SettingsField.MealStart);
            return;
        }

        var mealDuration = ParseMinutes(Text(SettingsField.MealDuration));
        if (mealDuration is null)
        {
            ReportFormat(SettingsField.MealDuration);
            return;
        }

        var now = _clock.Now();
        var current = SettingsAt(now);
        var candidate = current with
        {
            WorkStart = workStart,
            WorkEnd = workEnd,
            ShortRestInterval = shortRestInterval.Value,
            ShortRestDuration = shortRestDuration.Value,
            LongRestInterval = longRestInterval.Value,
            LongRestDuration = longRestDuration.Value,
            MealStart = mealStart,
            MealDuration = mealDuration.Value,
        };

        ClearErrors();
        switch (_engine.UpdateSettings(now, candidate))
        {
            case WorkDayCommandAccepted:
                _onStateChanged();
                _onClose();
                break;
            case WorkDayCommandRejected rejected:
                SetFieldError(FieldFor(rejected.Reason), Labels.RejectionText(rejected.Reason));
                break;
        }
    }

    [RelayCommand]
    public async Task ResetAsync()
    {
        var now = _clock.Now();
        switch (_engine.ResetSettings(now))
        {
            case WorkDayCommandAccepted:
                var settings = SettingsAt(now);
                if (_desktop is not null)
                {
                    await _desktop.SetCloseToTrayAsync(settings.MinimizeToTray).ConfigureAwait(true);
                    await _desktop.SetLaunchAtStartupAsync(settings.LaunchAtStartup).ConfigureAwait(true);
                }

                FillSwitchMirrors(settings);
                _desktopError = null;
                _desktopNotices = new List<string>();
                NotifyAll();
                _onStateChanged();
                _onClose();
                break;
            case WorkDayCommandRejected rejected:
                SetGeneralError(Labels.RejectionText(rejected.Reason));
                break;
        }
    }

    [RelayCommand]
    public async Task ExportAsync()
    {
        var outcome = await _transfer.ExportAsync(_clock.Now()).ConfigureAwait(true);
        if (outcome is not ExportSaved)
        {
            return;
        }

        _transferError = null;
        NotifyAll();
        _onStateChanged();
    }

    [RelayCommand]
    public async Task ImportAsync()
    {
        var selection = await _transfer.SelectImportAsync().ConfigureAwait(true);
        switch (selection)
        {
            case ImportCancelled:
                return;
            case ImportRejected rejected:
                _transferError = rejected.Message;
                NotifyAll();
                return;
            case ImportRead read:
                _pendingImport = read.Document;
                IsImportConfirmationOpen = true;
                NotifyAll();
                return;
        }
    }

    [RelayCommand]
    public void CancelImport()
    {
        IsImportConfirmationOpen = false;
        _pendingImport = null;
        NotifyAll();
    }

    [RelayCommand]
    public async Task ConfirmImportAsync()
    {
        if (!IsImportConfirmationOpen || _pendingImport is null)
        {
            return;
        }

        var document = _pendingImport;
        _pendingImport = null;
        IsImportConfirmationOpen = false;
        var now = _clock.Now();
        switch (_transfer.ApplyImport(now, document))
        {
            case WorkDayCommandAccepted:
                var settings = CurrentSettings();
                var notices = new List<string>();
                if (!StrictModeAvailable && settings.StrictMode)
                {
                    settings = settings with { StrictMode = false };
                    notices.Add(UsesMacOsTexts
                        ? "На macOS строгий режим пока недоступен, " +
                          "поэтому он выключен после импорта"
                        : UsesLinuxTexts
                            ? $"Строгий режим на Linux недоступен: " +
                              $"{StatusNotifierHostRequirement}, поэтому он " +
                              "выключен после импорта"
                            : "Строгий режим на этой платформе пока недоступен, " +
                              "поэтому он выключен после импорта");
                }

                if (HasDesktopSettings && !TrayAvailable && settings.MinimizeToTray)
                {
                    settings = settings with { MinimizeToTray = false };
                    notices.Add(UsesLinuxTexts
                        ? $"Трей недоступен: {StatusNotifierHostRequirement}, " +
                          "поэтому сворачивание в трей выключено после импорта"
                        : "Трей недоступен, поэтому сворачивание в трей выключено " +
                          "после импорта");
                }

                if (notices.Count > 0)
                {
                    var updated = UpdateSettings(now, settings);
                    if (updated is not null)
                    {
                        settings = updated;
                    }
                    else
                    {
                        notices.Clear();
                    }
                }

                var traySatisfied = true;
                if (settings.StrictModeActive)
                {
                    traySatisfied = await EnsureTrayForStrictModeAsync(
                        settings,
                        failureText: $"{TrayFailureReason}, поэтому строгий режим выключен " +
                                     "после импорта").ConfigureAwait(true);
                    if (traySatisfied && !settings.MinimizeToTray)
                    {
                        settings = UpdateSettings(now, settings with { MinimizeToTray = true })
                            ?? settings;
                    }
                    else if (!traySatisfied)
                    {
                        settings = UpdateSettings(now, settings with { StrictMode = false })
                            ?? settings;
                    }
                }

                Fill(settings);
                _currentViolation = SettingsValidation.Violation(settings);
                _transferError = null;
                FillSwitchMirrors(settings);
                _desktopNotices = notices;
                if (traySatisfied)
                {
                    _desktopError = null;
                }

                NotifyAll();
                _onStateChanged();
                break;
            case WorkDayCommandRejected rejected:
                _transferError = Labels.RejectionText(rejected.Reason);
                NotifyAll();
                break;
        }
    }

    [RelayCommand]
    public async Task OpenDiagnosticsAsync()
    {
        if (_diagnostics is null || _openDiagnostics is null)
        {
            return;
        }

        await _openDiagnostics().ConfigureAwait(true);
    }

    public Task RefreshPermissionsAsync() =>
        Permissions is null ? Task.CompletedTask : Permissions.RefreshAsync();

    public async Task SetNotificationsEnabledAsync(bool value)
    {
        var needTray = StrictModeAvailable && HasDesktopSettings;
        var current = CurrentSettings();
        if (value && current.StrictMode && StrictModeAvailable)
        {
            var trayReady = await EnsureTrayForStrictModeAsync(
                current with { NotificationsEnabled = true },
                failureText: $"{TrayFailureReason}, поэтому напоминания не включены и " +
                             "строгий режим не действует").ConfigureAwait(true);
            if (!trayReady)
            {
                return;
            }

            ApplyImmediately(
                settings => needTray
                    ? settings with { NotificationsEnabled = true, MinimizeToTray = true }
                    : settings with { NotificationsEnabled = true },
                () =>
                {
                    _notificationsEnabled = true;
                    if (needTray)
                    {
                        _minimizeToTray = true;
                    }

                    _desktopError = null;
                    _desktopNotices = new List<string>();
                });
            return;
        }

        ApplyImmediately(
            settings => value
                ? settings with
                {
                    NotificationsEnabled = true,
                    StrictMode = StrictModeAvailable ? settings.StrictMode : false,
                }
                : settings with { NotificationsEnabled = false, StrictMode = false },
            () =>
            {
                _notificationsEnabled = value;
                if (!value || !StrictModeAvailable)
                {
                    _strictMode = false;
                }
            });
    }

    public Task SetSoundEnabledAsync(bool value)
    {
        ApplyImmediately(
            settings => settings with { SoundEnabled = value },
            () => _soundEnabled = value);
        return Task.CompletedTask;
    }

    public async Task SetStrictModeAsync(bool value)
    {
        if (!StrictModeAvailable)
        {
            return;
        }

        if (!value)
        {
            ApplyImmediately(
                settings => settings with { StrictMode = false },
                () => _strictMode = false);
            return;
        }

        var needTray = HasDesktopSettings;
        var trayReady = await EnsureTrayForStrictModeAsync(
            CurrentSettings() with { StrictMode = true, NotificationsEnabled = true },
            failureText: $"{TrayFailureReason}, поэтому строгий режим не включён").ConfigureAwait(true);
        if (!trayReady)
        {
            return;
        }

        ApplyImmediately(
            settings => needTray
                ? settings with
                {
                    StrictMode = true,
                    NotificationsEnabled = true,
                    MinimizeToTray = true,
                }
                : settings with { StrictMode = true, NotificationsEnabled = true },
            () =>
            {
                _strictMode = true;
                _notificationsEnabled = true;
                if (needTray)
                {
                    _minimizeToTray = true;
                }

                _desktopError = null;
                _desktopNotices = new List<string>();
            });
    }

    public async Task SetMinimizeToTrayAsync(bool value)
    {
        if (!TrayAvailable)
        {
            return;
        }

        var applied = await _desktop!.SetCloseToTrayAsync(value).ConfigureAwait(true);
        if (!applied)
        {
            SetDesktopError("Не удалось изменить поведение окна");
            return;
        }

        _desktopError = null;
        _desktopNotices = new List<string>();
        ApplyImmediately(
            settings => settings with { MinimizeToTray = value },
            () => _minimizeToTray = value);
    }

    public async Task SetLaunchAtStartupAsync(bool value)
    {
        var applied = await _desktop!.SetLaunchAtStartupAsync(value).ConfigureAwait(true);
        if (!applied)
        {
            SetDesktopError(value
                ? "Система не разрешила автозапуск"
                : "Система не разрешила отключить автозапуск");
            return;
        }

        _desktopError = null;
        _desktopNotices = new List<string>();
        ApplyImmediately(
            settings => settings with { LaunchAtStartup = value },
            () => _launchAtStartup = value);
    }

    public string FieldText(SettingsField field) => _fieldByValue[field].Text;

    public void SetFieldText(SettingsField field, string text) =>
        _fieldByValue[field].Text = text;

    private RhythmSettings CurrentSettings() => SettingsAt(_clock.Now());

    private RhythmSettings SettingsAt(DateTime now) => _engine.Snapshot(now).Settings;

    private string Text(SettingsField field) => _fieldByValue[field].Text;

    private void Fill(RhythmSettings settings)
    {
        _fieldByValue[SettingsField.WorkStart].Text = settings.WorkStart.ToString();
        _fieldByValue[SettingsField.WorkEnd].Text = settings.WorkEnd.ToString();
        _fieldByValue[SettingsField.ShortRestInterval].Text = MinutesText(settings.ShortRestInterval);
        _fieldByValue[SettingsField.ShortRestDuration].Text = SecondsText(settings.ShortRestDuration);
        _fieldByValue[SettingsField.LongRestInterval].Text = MinutesText(settings.LongRestInterval);
        _fieldByValue[SettingsField.LongRestDuration].Text = MinutesText(settings.LongRestDuration);
        _fieldByValue[SettingsField.MealStart].Text = settings.MealStart.ToString();
        _fieldByValue[SettingsField.MealDuration].Text = MinutesText(settings.MealDuration);
    }

    private void FillSwitchMirrors(RhythmSettings settings)
    {
        _notificationsEnabled = settings.NotificationsEnabled;
        _soundEnabled = settings.SoundEnabled;
        _strictMode = settings.StrictMode;
        _minimizeToTray = settings.MinimizeToTray;
        _launchAtStartup = settings.LaunchAtStartup;
    }

    private RhythmSettings? UpdateSettings(DateTime now, RhythmSettings candidate)
    {
        var result = _engine.UpdateSettings(now, candidate);
        return result is WorkDayCommandAccepted ? _engine.Snapshot(now).Settings : null;
    }

    private void ApplyImmediately(Func<RhythmSettings, RhythmSettings> change, Action applyLocal)
    {
        var now = _clock.Now();
        var current = SettingsAt(now);
        switch (_engine.UpdateSettings(now, change(current)))
        {
            case WorkDayCommandAccepted:
                applyLocal();
                ClearErrors();
                NotifyAll();
                _onStateChanged();
                break;
            case WorkDayCommandRejected rejected:
                SetGeneralError(Labels.RejectionText(rejected.Reason));
                break;
        }
    }

    private async Task<bool> EnsureTrayForStrictModeAsync(
        RhythmSettings settings,
        string failureText)
    {
        if (!settings.StrictModeActive || !StrictModeAvailable)
        {
            return true;
        }

        var desktop = _desktop;
        if (!(desktop?.IsSupported ?? false))
        {
            return true;
        }

        var applied = await desktop.SetCloseToTrayAsync(true).ConfigureAwait(true);
        if (!applied)
        {
            _desktopError = failureText;
            _desktopNotices = new List<string>();
            NotifyAll();
            return false;
        }

        return true;
    }

    private void SetDesktopError(string message)
    {
        _desktopError = message;
        _desktopNotices = new List<string>();
        NotifyAll();
    }

    private void ReportFormat(SettingsField field) =>
        SetFieldError(field, CurrentFormatErrorText);

    private void ClearErrors()
    {
        _errorField = null;
        _errorText = null;
        foreach (var field in _fields)
        {
            field.SetError(null);
        }
    }

    private void SetFieldError(SettingsField? field, string message)
    {
        _errorField = field;
        _errorText = message;
        foreach (var item in _fields)
        {
            item.SetError(item.Field == field ? message : null);
        }

        NotifyAll();
    }

    private void SetGeneralError(string message)
    {
        _errorField = null;
        _errorText = message;
        foreach (var field in _fields)
        {
            field.SetError(null);
        }

        NotifyAll();
    }

    private void NotifyAll() => OnPropertyChanged(string.Empty);

    private static SettingsField? FieldFor(RejectionReason reason) => reason switch
    {
        RejectionReason.WorkWindowStartNotBeforeEnd => SettingsField.WorkStart,
        RejectionReason.ShortRestIntervalOutOfRange => SettingsField.ShortRestInterval,
        RejectionReason.ShortRestDurationOutOfRange => SettingsField.ShortRestDuration,
        RejectionReason.LongRestIntervalOutOfRange => SettingsField.LongRestInterval,
        RejectionReason.LongRestDurationOutOfRange => SettingsField.LongRestDuration,
        RejectionReason.MealDurationNotPositive => SettingsField.MealDuration,
        RejectionReason.MealNotInsideWorkWindow => SettingsField.MealStart,
        _ => null,
    };

    private static string MinutesText(TimeSpan duration)
    {
        var seconds = duration.Ticks / TimeSpan.TicksPerSecond;
        if (seconds % 60 == 0)
        {
            return (seconds / 60).ToString(CultureInfo.InvariantCulture);
        }

        var minutes = seconds / 60.0;
        return minutes.ToString("0.00", CultureInfo.InvariantCulture)
            .TrimEnd('0')
            .TrimEnd('.');
    }

    private static string SecondsText(TimeSpan duration)
    {
        var milliseconds = duration.Ticks / TimeSpan.TicksPerMillisecond;
        if (milliseconds % 1000 == 0)
        {
            return (milliseconds / 1000).ToString(CultureInfo.InvariantCulture);
        }

        var seconds = milliseconds / 1000.0;
        return seconds.ToString("0.00", CultureInfo.InvariantCulture)
            .TrimEnd('0')
            .TrimEnd('.');
    }

    private static ClockTime? ParseClockTime(string text)
    {
        var parts = text.Trim().Split(':');
        if (parts.Length != 2)
        {
            return null;
        }

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var hour) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minute))
        {
            return null;
        }

        if (hour < 0 || hour > 23 || minute < 0 || minute > 59)
        {
            return null;
        }

        return new ClockTime(hour, minute);
    }

    private static TimeSpan? ParseMinutes(string text) =>
        ParseScaled(text, TimeSpan.TicksPerMinute);

    private static TimeSpan? ParseSeconds(string text) =>
        ParseScaled(text, TimeSpan.TicksPerSecond);

    private static TimeSpan? ParseScaled(string text, long ticksPerUnit)
    {
        var normalized = text.Trim().Replace(',', '.');
        if (!double.TryParse(
                normalized,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var value) ||
            double.IsNaN(value) ||
            double.IsInfinity(value) ||
            Math.Abs(value) > 1e6)
        {
            return null;
        }

        var ticks = Math.Round(value * ticksPerUnit, MidpointRounding.AwayFromZero);
        return TimeSpan.FromTicks((long)ticks);
    }
}
