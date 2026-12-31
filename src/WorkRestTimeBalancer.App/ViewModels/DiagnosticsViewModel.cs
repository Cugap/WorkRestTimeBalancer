using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Ports;

namespace WorkRestTimeBalancer.App.ViewModels;

/// <summary>Экран встроенной диагностики напоминаний и строгого режима.</summary>
public sealed record TextLineViewModel(string Text);

public sealed partial class DiagnosticsViewModel : ObservableObject
{
    private readonly DiagnosticsController _controller;
    private readonly IClipboard _clipboard;
    private readonly Func<DateTime> _now;
    private readonly Action? _onClose;

    [ObservableProperty]
    private DiagnosticsSnapshot? _snapshot;

    [ObservableProperty]
    private bool _loading = true;

    [ObservableProperty]
    private bool _testScheduled;

    [ObservableProperty]
    private string? _snackbarMessage;

    public DiagnosticsViewModel(
        DiagnosticsController controller,
        IClipboard? clipboard = null,
        Func<DateTime>? now = null,
        Action? onClose = null)
    {
        _controller = controller;
        _clipboard = clipboard ?? new NullClipboard();
        _now = now ?? (() => DateTime.Now);
        _onClose = onClose;
        _ = RefreshAsync();
    }

    public DiagnosticsController Controller => _controller;

    public bool IsInitialLoading => Loading && Snapshot is null;

    public bool HasSnapshot => Snapshot is not null;

    public bool ShowLoadFailure => !Loading && Snapshot is null;

    public string PhaseLine =>
        Snapshot is null ? string.Empty : $"Фаза: {Labels.PhaseTitle(Snapshot.Day.Phase)}";

    public string StrictModeLine => Snapshot is null
        ? string.Empty
        : $"Строгий режим: {(Snapshot.Day.Settings.StrictModeActive ? "действует" : "не действует")}";

    public string NotificationsInAppLine => Snapshot is null
        ? string.Empty
        : "Напоминания в приложении: " +
          $"{(Snapshot.Day.Settings.NotificationsEnabled ? "включены" : "выключены")}";

    public bool HasUntilNextRest => Snapshot?.Day.UntilNextRest is not null;

    public string UntilNextRestLine => Snapshot?.Day.UntilNextRest is { } until
        ? $"До следующего отдыха: {Labels.FormatClock(until)}"
        : string.Empty;

    public bool HasUntilAutoStart => Snapshot?.Day.UntilAutoStart is not null;

    public string UntilAutoStartLine => Snapshot?.Day.UntilAutoStart is { } until
        ? $"До автостарта: {Labels.FormatClock(until)}"
        : string.Empty;

    public bool ShowPermissionsUnavailable => Snapshot is not null && Snapshot.Permissions is null;

    public bool ShowPermissionsNotApplicableLine =>
        Snapshot?.Permissions is { ExactAlarms: null, NotificationsAllowed: null };

    public bool ShowPermissionsNotificationsLine =>
        Snapshot?.Permissions is { NotificationsAllowed: not null };

    public string PermissionsNotificationsLine => Snapshot?.Permissions switch
    {
        null => string.Empty,
        { NotificationsAllowed: true } => "Уведомления: разрешены",
        { NotificationsAllowed: false } => "Уведомления: запрещены",
        _ => "Уведомления: неизвестно",
    };

    public bool IsOnlyWhileRunning => Snapshot?.Permissions?.OnlyWhileRunning == true;

    public bool ShowAndroidPermissionLines =>
        Snapshot?.Permissions is { OnlyWhileRunning: false, ExactAlarms: not null };

    public string ExactAlarmsLine => Snapshot?.Permissions switch
    {
        null => string.Empty,
        { ExactAlarms: true } => "Точные будильники: есть",
        { ExactAlarms: false } => "Точные будильники: нет",
        _ => "Точные будильники: неизвестно",
    };

    public string FullScreenIntentLine => Snapshot?.Permissions is { } permissions
        ? $"Полноэкранные уведомления: {permissions.FullScreenIntent.Label()}"
        : string.Empty;

    public string BatteryLine => Snapshot?.Permissions?.BatteryOptimizationsIgnored switch
    {
        true => "Оптимизация батареи: отключена",
        false => "Оптимизация батареи: включена",
        null => "Оптимизация батареи: неизвестно",
    };

    public string PluginLine => Snapshot is null
        ? string.Empty
        : $"Плагин: {(Snapshot.NotificationsReady ? "готов" : "не готов")}";

    public string PrecisionLine => Snapshot is null
        ? string.Empty
        : $"Последняя раскладка: {Precision(Snapshot.PlannedExactAlarms)}";

    public string ScheduledCountLine => Snapshot is null
        ? string.Empty
        : $"Запланировано сейчас: {Snapshot.ScheduledReminders.Count}";

    public IReadOnlyList<TextLineViewModel> ScheduledLines => Snapshot is null
        ? Array.Empty<TextLineViewModel>()
        : Snapshot.ScheduledReminders
            .OrderBy(pair => pair.Value)
            .Select(pair => new TextLineViewModel($"{DateTimeText(pair.Value)} · номер {pair.Key}"))
            .ToArray();

    public string RemindersNote =>
        "Список относится к текущему запуску: после перезапуска " +
        "приложение заново записывает раскладку.";

    public string TickerLine => Snapshot is null
        ? string.Empty
        : $"Тикер: {(Snapshot.TickerRunning ? "работает" : "не работает")}";

    public string LastTickLine => Snapshot is null
        ? string.Empty
        : $"Последний раз просыпался: {LastTickText(Snapshot.LastTickAt)}";

    public string TickerWarning =>
        "Если день идёт, а тикер не работает или последний раз " +
        "просыпался давно, система заморозила приложение: " +
        "строгий отдых сам не начнётся.";

    public string TestHint =>
        "Нажмите кнопку, заблокируйте телефон и дождитесь " +
        "уведомления. Экран должен загореться и показать " +
        "приложение поверх блокировки — так же, как на отдыхе. " +
        "Тест через 2 минуты проверяет случай, когда приложение " +
        "уже давно в фоне: оставьте строгий режим включённым.";

    public bool HasTestScheduled => TestScheduled;

    public string TestScheduledText =>
        "Тест запланирован. Не меняйте состояние рабочего дня " +
        "до его срабатывания.";

    public bool LogIsEmpty => Snapshot?.Entries.Count == 0;

    public IReadOnlyList<TextLineViewModel> LogLines => Snapshot is null
        ? Array.Empty<TextLineViewModel>()
        : Snapshot.Entries.Reverse()
            .Select(entry => new TextLineViewModel($"{TimeText(entry.At)}  {entry.Message}"))
            .ToArray();

    public bool HasSnackbar => !string.IsNullOrEmpty(SnackbarMessage);

    [RelayCommand]
    private void Back() => _onClose?.Invoke();

    [RelayCommand]
    public async Task RefreshAsync()
    {
        Loading = true;
        OnPropertyChanged(string.Empty);
        var snapshot = await _controller.SnapshotAsync().ConfigureAwait(true);
        Snapshot = snapshot;
        Loading = false;
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private Task ScheduleTest10Async() => ScheduleTestCoreAsync(TimeSpan.FromSeconds(10));

    [RelayCommand]
    private Task ScheduleTest2MinAsync() => ScheduleTestCoreAsync(TimeSpan.FromMinutes(2));

    public async Task ScheduleTestCoreAsync(TimeSpan delay)
    {
        var scheduled = await _controller.ScheduleTestNotificationAsync(delay).ConfigureAwait(true);
        TestScheduled = scheduled;
        OnPropertyChanged(string.Empty);
        await RefreshAsync().ConfigureAwait(true);
        if (!scheduled)
        {
            return;
        }

        var minutes = (int)(delay.Ticks / TimeSpan.TicksPerMinute);
        var label = minutes >= 1 ? $"{minutes} мин" : $"{(int)(delay.Ticks / TimeSpan.TicksPerSecond)} с";
        SnackbarMessage = $"Уведомление через {label}. Заблокируйте телефон и ждите.";
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private async Task CopyLogAsync()
    {
        var text = string.Join(
            "\n",
            _controller.Log.Entries.Reverse().Select(entry => $"{DateTimeText(entry.At)} {entry.Message}"));
        await _clipboard.SetTextAsync(text).ConfigureAwait(true);
        SnackbarMessage = "Журнал скопирован";
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private async Task ClearLogAsync()
    {
        await _controller.ClearLogAsync().ConfigureAwait(true);
        await RefreshAsync().ConfigureAwait(true);
    }

    private string LastTickText(DateTime? at)
    {
        if (at is null)
        {
            return "ещё не просыпался";
        }

        var gap = _now() - at.Value;
        var minutes = (int)(gap.Ticks / TimeSpan.TicksPerMinute);
        var ago = minutes >= 1
            ? $"{minutes} мин назад"
            : $"{(int)(gap.Ticks / TimeSpan.TicksPerSecond)} с назад";
        return $"{DateTimeText(at.Value)} ({ago})";
    }

    private static string Precision(bool? exact) => exact switch
    {
        true => "точная",
        false => "неточная",
        null => "ещё не записана",
    };

    public static string TimeText(DateTime at) =>
        $"{Two(at.Hour)}:{Two(at.Minute)}:{Two(at.Second)}";

    public static string DateTimeText(DateTime at) =>
        $"{Two(at.Day)}.{Two(at.Month)} {TimeText(at)}";

    private static string Two(int value) => value.ToString("D2", CultureInfo.InvariantCulture);
}
