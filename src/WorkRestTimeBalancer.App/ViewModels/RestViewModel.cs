using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.Timing;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.ViewModels;

/// <summary>Полноэкранный экран отдыха: всё берётся из снимка ядра.</summary>
public sealed partial class RestViewModel : ObservableObject, IDisposable
{
    private readonly WorkDayEngine _engine;
    private readonly IClock _clock;
    private readonly Action _onStateChanged;
    private readonly Action _onCloseRequested;
    private readonly ScreenTicker _ticker;
    private bool _leaving;

    [ObservableProperty]
    private WorkDaySnapshot _snapshot;

    public RestViewModel(
        WorkDayEngine engine,
        IClock clock,
        IAppTimerFactory? timers = null,
        Action? onStateChanged = null,
        bool hold = false,
        Action? onCloseRequested = null)
    {
        _engine = engine;
        _clock = clock;
        _onStateChanged = onStateChanged ?? (() => { });
        _onCloseRequested = onCloseRequested ?? (() => { });
        Hold = hold;
        _snapshot = engine.Snapshot(clock.Now());
        OfferCommands = new ObservableCollection<ActionButtonViewModel>();
        UpdateOfferCommands();
        _ticker = new ScreenTicker(timers ?? new AvaloniaTimerFactory(), Refresh);
    }

    public bool Hold { get; }

    public ObservableCollection<ActionButtonViewModel> OfferCommands { get; }

    public bool IsResting => Snapshot.Phase == WorkDayPhase.Resting;

    public bool IsOffer => Snapshot.Phase == WorkDayPhase.RestOffered;

    public bool IsHeldResting => Hold && IsResting;

    public string Title => IsResting ? "Отдых" : "Пора отдохнуть";

    public bool IsCloseVisible => !IsHeldResting;

    public bool HasRestKind => Snapshot.RestKind is not null;

    public string RestKindLabel => Snapshot.RestKind is { } kind ? Labels.RestKindLabel(kind) : string.Empty;

    public bool ShowRestDuration =>
        !IsResting && Snapshot.RestKind is not null && Snapshot.RestDuration is not null;

    public string RestDurationText => Snapshot.RestDuration is { } duration
        ? $"Длительность: {Labels.FormatHoursMinutes(duration)}"
        : string.Empty;

    public bool ShowStrictMode => !IsResting && Snapshot.UntilAutoStart is not null;

    public string StrictCountdownText => Snapshot.UntilAutoStart is { } remaining
        ? Labels.StrictAutoStartText(remaining)
        : string.Empty;

    public string RestCountdownText => Labels.FormatClock(Snapshot.RemainingRest ?? TimeSpan.Zero);

    public bool HasCurrentExercise => Snapshot.CurrentExercise is not null;

    public string CurrentExerciseName => Snapshot.CurrentExercise?.Name ?? string.Empty;

    public string CurrentExerciseDescription => Snapshot.CurrentExercise?.Description ?? string.Empty;

    public string CurrentExerciseDurationText => Snapshot.CurrentExercise is { } exercise
        ? $"{Labels.ExerciseCategoryLabel(exercise.Category)} · " +
          $"{Labels.FormatExerciseDuration(exercise.Duration)}"
        : string.Empty;

    public string CurrentExerciseCountdownText =>
        Labels.FormatClock(Snapshot.RemainingExercise ?? TimeSpan.Zero);

    public bool HasNextExercise =>
        Snapshot.CurrentExercise is not null && Snapshot.NextExercise is not null;

    public string NextExerciseText => Snapshot.NextExercise is { } next
        ? $"Далее: {next.Name} · {Labels.FormatExerciseDuration(next.Duration)}"
        : string.Empty;

    public bool ShowRotationFinished => IsResting && !HasCurrentExercise;

    public string RotationFinishedText => Snapshot.RestKind == RestKind.Meal
        ? "Разминка закончена — время отдохнуть и поесть"
        : "Разминка закончена — можно отдохнуть";

    public bool HasRejection => RejectionReason is not null;

    public RejectionReason? RejectionReason { get; private set; }

    public string RejectionText =>
        RejectionReason is { } reason ? Labels.RejectionText(reason) : string.Empty;

    public string FinishRestLabel => "Закончить сейчас";

    public void Refresh()
    {
        var snapshot = _engine.Snapshot(_clock.Now());
        if (snapshot.Phase is not (WorkDayPhase.Resting or WorkDayPhase.RestOffered))
        {
            LeaveAfterRest();
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void Dispatch(WorkDayCommand command)
    {
        var now = _clock.Now();
        var result = command switch
        {
            WorkDayCommand.StartRest => _engine.StartRest(now),
            WorkDayCommand.FinishRest => _engine.FinishRest(now),
            WorkDayCommand.SkipRest => _engine.SkipRest(now),
            WorkDayCommand.PostponeRest => _engine.PostponeRest(now),
            WorkDayCommand.StartMeal => _engine.StartMeal(now),
            WorkDayCommand.Pause => _engine.Pause(now),
            WorkDayCommand.Resume => _engine.Resume(now),
            WorkDayCommand.Finish => _engine.FinishWorkDay(now),
            WorkDayCommand.Start => _engine.StartWorkDay(now),
            _ => throw new ArgumentOutOfRangeException(nameof(command)),
        };

        var snapshot = _engine.Snapshot(now);
        if (result is WorkDayCommandAccepted)
        {
            _onStateChanged();
        }

        if (snapshot.Phase is not (WorkDayPhase.Resting or WorkDayPhase.RestOffered))
        {
            LeaveAfterRest();
            return;
        }

        RejectionReason = result is WorkDayCommandRejected rejected ? rejected.Reason : null;
        ApplySnapshot(snapshot);
    }

    /// <summary>Системный возврат: на удержанном отдыхе запрещён.</summary>
    public bool TrySystemBack()
    {
        if (IsHeldResting)
        {
            return false;
        }

        RequestClose();
        return true;
    }

    [RelayCommand]
    private void Close() => RequestClose();

    [RelayCommand]
    private void StartRest() => Dispatch(WorkDayCommand.StartRest);

    [RelayCommand]
    private void FinishRest() => Dispatch(WorkDayCommand.FinishRest);

    public void RequestClose()
    {
        if (_leaving)
        {
            return;
        }

        _leaving = true;
        _onCloseRequested();
    }

    public void OnAppHidden() => _ticker.Stop();

    public void OnAppResumed() => _ticker.OnShown();

    public void Dispose() => _ticker.Dispose();

    private void LeaveAfterRest()
    {
        if (_leaving)
        {
            return;
        }

        _leaving = true;
        _onCloseRequested();
    }

    private void ApplySnapshot(WorkDaySnapshot snapshot)
    {
        Snapshot = snapshot;
        UpdateOfferCommands();
        OnPropertyChanged(string.Empty);
    }

    private void UpdateOfferCommands()
    {
        OfferCommands.Clear();
        foreach (var command in Snapshot.AvailableCommands)
        {
            if (command is not (WorkDayCommand.StartRest
                or WorkDayCommand.SkipRest
                or WorkDayCommand.PostponeRest))
            {
                continue;
            }

            var captured = command;
            OfferCommands.Add(new ActionButtonViewModel(
                $"rest-command-{KeyNames.Name(captured)}",
                Labels.CommandLabel(captured, Snapshot.Phase, Snapshot.RestKind),
                () => Dispatch(captured)));
        }
    }
}
