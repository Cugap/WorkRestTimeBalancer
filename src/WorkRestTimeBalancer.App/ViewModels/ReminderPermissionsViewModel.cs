using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.App.ViewModels;

/// <summary>
/// Строки о разрешениях напоминаний и строгого режима в настройках.
/// </summary>
public sealed partial class ReminderPermissionsViewModel : ObservableObject
{
    private readonly IReminderStatusSource _source;

    [ObservableProperty]
    private ReminderStatus? _status;

    public ReminderPermissionsViewModel(IReminderStatusSource source)
    {
        _source = source;
        _ = RefreshAsync();
    }

    public bool HasStatus => Status is not null;

    public string ExactAlarmsText
    {
        get
        {
            var status = Status;
            if (status is null)
            {
                return string.Empty;
            }

            if (status.OnlyWhileRunning)
            {
                return "Напоминания приходят, пока приложение запущено: после выхода " +
                       "приложения оно не напомнит";
            }

            if (status.PermissionsNotApplicable)
            {
                return "Разрешения не применимы на этой платформе: напоминания " +
                       "планируются средствами системы";
            }

            return status.ExactAlarms
                ? "Напоминания точные: система будит приложение в назначенную минуту"
                : "Напоминания неточные: нет разрешения на точные будильники, " +
                  "система может задержать их на несколько минут";
        }
    }

    public bool ShowNotificationsBlocked =>
        Status is { OnlyWhileRunning: false, PermissionsNotApplicable: false, NotificationsAllowed: false };

    public bool ShowFullScreenIntent =>
        Status is { OnlyWhileRunning: false, PermissionsNotApplicable: false } &&
        Status.FullScreenIntent.Explanation() is not null;

    public string FullScreenIntentText =>
        Status?.FullScreenIntent.Explanation() ?? string.Empty;

    public bool FullScreenIntentIsGranted =>
        Status?.FullScreenIntent.IsGranted() ?? false;

    public bool ShowRequestFullScreenIntent =>
        Status is { OnlyWhileRunning: false, PermissionsNotApplicable: false } &&
        Status.FullScreenIntent.IsDenied();

    public bool ShowRequestExactAlarms =>
        Status is { OnlyWhileRunning: false, PermissionsNotApplicable: false, ExactAlarms: false };

    public bool ShowBatteryOptimization =>
        Status is { OnlyWhileRunning: false, PermissionsNotApplicable: false } &&
        Status.BatteryOptimizationsIgnored is not null;

    public string BatteryOptimizationText => Status?.BatteryOptimizationsIgnored switch
    {
        true =>
            "Оптимизация батареи отключена: система не замораживает " +
            "приложение в фоне",
        false =>
            "Оптимизация батареи включена: система может заморозить " +
            "приложение в фоне, и отдых не начнётся сам. Настройки → " +
            "Батарея → Без ограничений",
        null => string.Empty,
    };

    public bool BatteryOptimizationIsError => Status?.BatteryOptimizationsIgnored == false;

    public bool ShowOemHint =>
        Status is { OnlyWhileRunning: false, PermissionsNotApplicable: false, OemBackgroundHint: true };

    [RelayCommand]
    public async Task RefreshAsync()
    {
        Status = await _source.ReadAsync().ConfigureAwait(true);
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private async Task RequestExactAlarmsAsync()
    {
        Status = await _source.RequestExactAlarmsAsync().ConfigureAwait(true);
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private async Task RequestFullScreenIntentAsync()
    {
        Status = await _source.RequestFullScreenIntentAsync().ConfigureAwait(true);
        OnPropertyChanged(string.Empty);
    }
}
