using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.Timing;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.ViewModels;

/// <summary>Главный экран: показывает снимок ядра и отправляет команды.</summary>
public sealed partial class WorkDayViewModel : ObservableObject, IDisposable
{
    private readonly WorkDayEngine _engine;
    private readonly IClock _clock;
    private readonly IWorkDayNavigation _navigation;
    private readonly Action _onStateChanged;
    private readonly IReminderStatusSource? _reminderStatusSource;
    private readonly PlatformKind _platform;
    private readonly Action<string>? _log;
    private readonly ScreenTicker _ticker;
    private int _seenEvents;

    [ObservableProperty]
    private WorkDaySnapshot _snapshot;

    [ObservableProperty]
    private ReminderStatus? _reminderStatus;

    [ObservableProperty]
    private bool _isCapabilityDialogOpen;

    public WorkDayViewModel(
        WorkDayEngine engine,
        IClock clock,
        IAppTimerFactory? timers = null,
        IWorkDayNavigation? navigation = null,
        Action? onStateChanged = null,
        IReminderStatusSource? reminderStatus = null,
        PlatformKind? platform = null,
        Action<string>? log = null)
    {
        _engine = engine;
        _clock = clock;
        _navigation = navigation ?? new NoopWorkDayNavigation();
        _onStateChanged = onStateChanged ?? (() => { });
        _reminderStatusSource = reminderStatus;
        _platform = platform ?? PlatformContext.Kind;
        _log = log;
        _snapshot = engine.Snapshot(clock.Now());
        _seenEvents = _snapshot.Events.Count;
        Commands = new ObservableCollection<ActionButtonViewModel>();
        CapabilityProblems = new ObservableCollection<CapabilityProblemViewModel>();
        UpdateCommands();
        _ticker = new ScreenTicker(timers ?? new AvaloniaTimerFactory(), Refresh);
        _ = LoadReminderStatusAsync();
    }

    public ObservableCollection<ActionButtonViewModel> Commands { get; }

    public ObservableCollection<CapabilityProblemViewModel> CapabilityProblems { get; }

    public string PhaseKey => $"phase-{KeyNames.Name(Snapshot.Phase)}";

    public string PhaseTitle => Labels.PhaseTitle(Snapshot.Phase);

    public bool HasRestKind => Snapshot.RestKind is not null;

    public string RestKindLabel => Snapshot.RestKind is { } kind ? Labels.RestKindLabel(kind) : string.Empty;

    public bool HasStrictCountdown => Snapshot.UntilAutoStart is not null;

    public string StrictCountdownText => Snapshot.UntilAutoStart is { } remaining
        ? Labels.StrictAutoStartText(remaining)
        : string.Empty;

    public bool HasRestCountdown => Snapshot.RemainingRest is not null;

    public string RestCountdownText => Snapshot.RemainingRest is { } remaining
        ? Labels.FormatClock(remaining)
        : string.Empty;

    public bool HasNextRestTime =>
        Snapshot.Phase == WorkDayPhase.Running && Snapshot.NextRestAt is not null;

    public string NextRestTimeText => Snapshot.NextRestAt is { } at
        ? $"Следующий отдых в {Labels.FormatWallClock(at)}"
        : string.Empty;

    public bool HasPostponementsLeft => Snapshot.Phase == WorkDayPhase.RestOffered;

    public string PostponementsLeftText => Snapshot.RemainingPostponements == 0
        ? "Отложить отдых больше нельзя"
        : $"Можно отложить ещё: {Snapshot.RemainingPostponements}";

    public bool HasWorkWindowRemaining => Snapshot.Phase
        is WorkDayPhase.Running
            or WorkDayPhase.Paused
            or WorkDayPhase.RestOffered
            or WorkDayPhase.Resting;

    public string WorkWindowRemainingText =>
        $"До конца рабочего окна: {Labels.FormatHoursMinutes(Snapshot.RemainingInWorkWindow)}";

    public bool CanOpenRestScreen =>
        Snapshot.Phase is WorkDayPhase.RestOffered or WorkDayPhase.Resting;

    public bool HasRejection => RejectionReason is not null;

    public RejectionReason? RejectionReason { get; private set; }

    public string RejectionText =>
        RejectionReason is { } reason ? Labels.RejectionText(reason) : string.Empty;

    public bool HasCapabilityWarning => CapabilityProblemsForStatus().Count > 0;

    public bool ShowOemHint => _platform == PlatformKind.Android;

    public bool HasCapabilityDialog => IsCapabilityDialogOpen;

    public string CapabilityDialogTitle => "Строгому режиму не хватает доступов";

    public string OemHintText =>
        "Если разрешения выданы, проверьте на телефоне автозапуск и " +
        "фоновую активность, показ уведомлений на экране блокировки " +
        "и оптимизацию батареи: на realme, Xiaomi и других " +
        "прошивках это отдельные настройки.";

    public async Task LoadReminderStatusAsync()
    {
        var source = _reminderStatusSource;
        if (source is null)
        {
            return;
        }

        try
        {
            ReminderStatus = await source.ReadAsync().ConfigureAwait(true);
            OnPropertyChanged(string.Empty);
        }
        catch (Exception error)
        {
            _log?.Invoke($"work day: cannot read reminder status: {error}");
        }
    }

    public void Refresh()
    {
        var snapshot = _engine.Snapshot(_clock.Now());
        if (snapshot.Events.Count != _seenEvents)
        {
            _seenEvents = snapshot.Events.Count;
            _onStateChanged();
        }

        ApplySnapshot(snapshot);
    }

    public void Dispatch(WorkDayCommand command)
    {
        var now = _clock.Now();
        var result = command switch
        {
            WorkDayCommand.Start => _engine.StartWorkDay(now),
            WorkDayCommand.Pause => _engine.Pause(now),
            WorkDayCommand.Resume => _engine.Resume(now),
            WorkDayCommand.Finish => _engine.FinishWorkDay(now),
            WorkDayCommand.StartRest => _engine.StartRest(now),
            WorkDayCommand.FinishRest => _engine.FinishRest(now),
            WorkDayCommand.SkipRest => _engine.SkipRest(now),
            WorkDayCommand.PostponeRest => _engine.PostponeRest(now),
            WorkDayCommand.StartMeal => _engine.StartMeal(now),
            _ => throw new ArgumentOutOfRangeException(nameof(command)),
        };

        var snapshot = _engine.Snapshot(now);
        RejectionReason = result is WorkDayCommandRejected rejected ? rejected.Reason : null;
        _seenEvents = snapshot.Events.Count;
        ApplySnapshot(snapshot);
        if (result is WorkDayCommandAccepted)
        {
            _onStateChanged();
        }
    }

    [RelayCommand]
    private void OpenRestScreen()
    {
        _ = _navigation.OpenRestScreenFromWorkDayAsync(_engine.Snapshot(_clock.Now()));
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _ = _navigation.OpenSettingsScreenAsync();
    }

    [RelayCommand]
    private void OpenCapabilityProblems()
    {
        CapabilityProblems.Clear();
        foreach (var problem in CapabilityProblemsForStatus())
        {
            var captured = problem;
            CapabilityProblems.Add(new CapabilityProblemViewModel(
                captured.Id,
                captured.Title,
                captured.Consequence,
                captured.Request is null
                    ? null
                    : () => RequestCapabilityAsync(captured)));
        }

        IsCapabilityDialogOpen = true;
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private void CloseCapabilityProblems()
    {
        IsCapabilityDialogOpen = false;
        OnPropertyChanged(string.Empty);
    }

    private async Task RequestCapabilityAsync(CapabilityProblem problem)
    {
        IsCapabilityDialogOpen = false;
        OnPropertyChanged(string.Empty);
        try
        {
            if (problem.Request is not null)
            {
                ReminderStatus = await problem.Request().ConfigureAwait(true);
                OnPropertyChanged(string.Empty);
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"work day: cannot request capability: {error}");
        }
    }

    public void OnAppHidden() => _ticker.Stop();

    public void OnAppResumed()
    {
        _ticker.OnShown();
        _ = LoadReminderStatusAsync();
    }

    public void Dispose() => _ticker.Dispose();

    private IReadOnlyList<CapabilityProblem> CapabilityProblemsForStatus()
    {
        var status = ReminderStatus;
        var source = _reminderStatusSource;
        if (status is null || source is null || !Snapshot.Settings.StrictModeActive)
        {
            return Array.Empty<CapabilityProblem>();
        }

        return status.CapabilityProblems(source);
    }

    private void ApplySnapshot(WorkDaySnapshot snapshot)
    {
        Snapshot = snapshot;
        UpdateCommands();
        OnPropertyChanged(string.Empty);
    }

    private void UpdateCommands()
    {
        Commands.Clear();
        foreach (var command in Snapshot.AvailableCommands)
        {
            var captured = command;
            Commands.Add(new ActionButtonViewModel(
                $"command-{KeyNames.Name(captured)}",
                Labels.CommandLabel(captured, Snapshot.Phase, Snapshot.RestKind),
                () => Dispatch(captured)));
        }
    }

    private sealed class NoopWorkDayNavigation : IWorkDayNavigation
    {
        public Task OpenRestScreenFromWorkDayAsync(WorkDaySnapshot snapshot) => Task.CompletedTask;

        public Task OpenSettingsScreenAsync() => Task.CompletedTask;
    }
}
