using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.App.Views;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class RestScreenTest
{
    private static readonly Exercise[] Catalog =
    [
        new("eyes-a", "Глаза А", "Описание А", TimeSpan.FromSeconds(30), ExerciseCategory.Eyes),
        new("hands-a", "Руки А", "Описание Б", TimeSpan.FromSeconds(30), ExerciseCategory.Hands),
        new("body-a", "Тело А", "Описание В", TimeSpan.FromSeconds(30), ExerciseCategory.Body),
    ];

    private readonly FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private WorkDayEngine _engine = new();
    private ManualTimerFactory _timers = new();
    private ShellViewModel _shell = null!;
    private ShellHarness _harness = null!;

    private async Task PumpAppAsync()
    {
        _timers = new ManualTimerFactory();
        _shell = new ShellViewModel(WorkDaySession.InMemory(_engine), clock: _clock, timers: _timers);
        _harness = await ShellHarness.OpenAsync(_shell, _timers);
    }

    private async Task TapAsync(string key)
    {
        await _harness.TapAsync(key);
        await _harness.PumpAsync(TimeSpan.FromMilliseconds(400));
        await _harness.PumpAsync(TimeSpan.FromSeconds(1));
    }

    private async Task OfferRestAsync()
    {
        await TapAsync("command-start");
        _clock.Advance(TimeSpan.FromMinutes(25));
        await _harness.PumpAsync(TimeSpan.FromSeconds(1));
    }

    private async Task OpenRestScreenAsync()
    {
        await _harness.PumpAsync();
        if (_shell.Rest is not null)
        {
            await _harness.PumpAsync(TimeSpan.FromMilliseconds(400));
            await _harness.PumpAsync(TimeSpan.FromSeconds(1));
            return;
        }

        await TapAsync("open-rest-screen");
    }

    private void StartResting()
    {
        _engine.StartWorkDay(_clock.Now());
        _clock.Advance(TimeSpan.FromMinutes(25));
        _engine.Snapshot(_clock.Now());
        Assert.IsType<WorkDayCommandAccepted>(_engine.StartRest(_clock.Now()));
    }

    private static TimeSpan Seconds(int value) => TimeSpan.FromSeconds(value);
    private static TimeSpan Minutes(int value) => TimeSpan.FromMinutes(value);

    private async Task<(UiHarness Harness, RestViewModel ViewModel, Func<int> ClosedCount)> OpenDirectRestAsync(bool hold)
    {
        var timers = new ManualTimerFactory();
        var closed = 0;
        var viewModel = new RestViewModel(
            _engine,
            _clock,
            timers: timers,
            hold: hold,
            onCloseRequested: () => closed++);
        var view = new RestView { DataContext = viewModel };
        var harness = await UiHarness.OpenAsync(view, timers);
        return (harness, viewModel, () => closed);
    }

    [AvaloniaFact]
    public async Task OfferOpensFullScreen()
    {
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();

        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.True(h.IsVisible("open-rest-screen"));

        await OpenRestScreenAsync();

        Assert.NotNull(_shell.Rest);
        Assert.True(h.IsVisible("rest-command-startRest"));
        Assert.True(h.IsVisible("rest-command-skipRest"));
        Assert.True(h.IsVisible("rest-command-postponeRest"));
    }

    [AvaloniaFact]
    public async Task RestScreenShowsTimerAndSingleExerciseCard()
    {
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();
        await OpenRestScreenAsync();
        await TapAsync("rest-command-startRest");

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.True(snapshot.Exercises.Count > 1);
        var current = snapshot.CurrentExercise!;

        Assert.NotNull(_shell.Rest);
        Assert.True(h.IsVisible("rest-screen-countdown"));
        Assert.True(h.IsVisible("exercise-current"));
        Assert.Equal(current.Name, h.ControlText("exercise-current-name"));
        Assert.Equal(current.Description, h.ControlText("exercise-current-description"));
        Assert.Equal(
            $"{Labels.ExerciseCategoryLabel(current.Category)} · " +
            $"{Labels.FormatExerciseDuration(current.Duration)}",
            h.ControlText("exercise-current-duration"));
        Assert.True(h.IsVisible("exercise-current-countdown"));
        Assert.True(h.IsVisible("rest-command-finishRest"));
        Assert.False(h.IsVisible($"exercise-{current.Id}"));
        Assert.False(h.IsVisible("exercise-name-1"));
    }

    [AvaloniaFact]
    public async Task ExerciseCountdownTicksAndCardChanges()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings
            {
                ShortRestInterval = Minutes(1),
                ShortRestDuration = Seconds(60),
                LongRestInterval = TimeSpan.FromHours(12),
            },
            catalog: Catalog);
        await PumpAppAsync();
        using var h = _harness;
        await TapAsync("command-start");
        _clock.Advance(Minutes(1));
        await h.PumpAsync(Seconds(1));
        await OpenRestScreenAsync();
        await TapAsync("rest-command-startRest");

        Assert.Equal("Глаза А", h.ControlText("exercise-current-name"));
        Assert.Equal("00:30", h.ControlText("exercise-current-countdown"));
        Assert.True(h.IsVisible("exercise-next"));
        Assert.Equal("Далее: Руки А · 30 с", h.ControlText("exercise-next"));

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));
        Assert.Equal("00:15", h.ControlText("exercise-current-countdown"));
        Assert.Equal("Глаза А", h.ControlText("exercise-current-name"));

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));
        Assert.Equal("Руки А", h.ControlText("exercise-current-name"));
        Assert.Equal("00:30", h.ControlText("exercise-current-countdown"));
        Assert.False(h.IsVisible("exercise-next"));

        _clock.Advance(Seconds(30));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));
        Assert.Null(_shell.Rest);
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(_clock.Now()).Phase);
    }

    [AvaloniaFact]
    public async Task LongRestShowsKindDurationAndPlanCard()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings
            {
                ShortRestInterval = TimeSpan.FromHours(12),
                LongRestInterval = Minutes(25),
            });
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();

        Assert.True(h.IsVisible("rest-kind"));
        Assert.Equal(Labels.RestKindLabel(RestKind.Long), h.ControlText("rest-kind"));

        await OpenRestScreenAsync();

        Assert.True(h.IsVisible("rest-screen-kind"));
        Assert.True(h.IsVisible("rest-screen-duration"));
        Assert.False(h.IsVisible("rest-screen-countdown"));

        await TapAsync("rest-command-startRest");

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(RestKind.Long, snapshot.RestKind);
        Assert.True(snapshot.Exercises.Count > 2);
        Assert.NotNull(snapshot.CurrentExercise);
        Assert.NotNull(snapshot.NextExercise);

        Assert.True(h.IsVisible("rest-screen-countdown"));
        Assert.True(h.IsVisible("exercise-current"));
        Assert.True(h.IsVisible("exercise-next"));
        Assert.Equal(
            $"Далее: {snapshot.NextExercise!.Name} · " +
            $"{Labels.FormatExerciseDuration(snapshot.NextExercise.Duration)}",
            h.ControlText("exercise-next"));
        Assert.True(h.IsVisible("rest-command-finishRest"));
    }

    [AvaloniaFact]
    public async Task MealShowsSingleCardFromFirstFiveMinutesPlan()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings
            {
                ShortRestInterval = TimeSpan.FromHours(12),
                LongRestInterval = TimeSpan.FromHours(12),
            });
        await PumpAppAsync();
        using var h = _harness;
        await TapAsync("command-start");

        _clock.Advance(TimeSpan.FromHours(4));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("rest-kind"));
        var offered = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);
        Assert.Equal(Minutes(60), offered.RestDuration);

        await OpenRestScreenAsync();

        Assert.True(h.IsVisible("rest-screen-kind"));
        Assert.True(h.IsVisible("rest-screen-duration"));
        Assert.False(h.IsVisible("rest-screen-countdown"));

        await TapAsync("rest-command-startRest");

        var resting = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, resting.Phase);
        Assert.Equal(RestKind.Meal, resting.RestKind);
        Assert.True(resting.Exercises.Count > 3);
        Assert.NotNull(resting.CurrentExercise);

        Assert.True(h.IsVisible("rest-screen-countdown"));
        Assert.True(h.IsVisible("exercise-current"));
        Assert.True(h.IsVisible("exercise-next"));
        Assert.True(h.IsVisible("rest-command-finishRest"));
    }

    [AvaloniaFact]
    public async Task AfterFiveMinutesOfMealRotationEndsWithCalmScreen()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings
            {
                ShortRestInterval = TimeSpan.FromHours(12),
                LongRestInterval = TimeSpan.FromHours(12),
            });
        await PumpAppAsync();
        using var h = _harness;
        await TapAsync("command-start");

        _clock.Advance(TimeSpan.FromHours(4));
        await h.PumpAsync(Seconds(1));
        await OpenRestScreenAsync();
        await TapAsync("rest-command-startRest");

        _clock.Advance(Minutes(5));
        await h.PumpAsync(Seconds(1));

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Null(snapshot.CurrentExercise);
        Assert.Equal(Minutes(55), snapshot.RemainingRest);

        Assert.NotNull(_shell.Rest);
        Assert.False(h.IsVisible("exercise-current"));
        Assert.False(h.IsVisible("exercise-next"));
        Assert.True(h.IsVisible("rest-rotation-finished"));
        Assert.True(h.HasText("Разминка закончена — время отдохнуть и поесть"));
        Assert.True(h.IsVisible("rest-screen-countdown"));
        Assert.True(h.IsVisible("rest-command-finishRest"));
    }

    [AvaloniaFact]
    public async Task FinishNowEndsRestEarlyAndReturnsToWork()
    {
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();
        await OpenRestScreenAsync();
        await TapAsync("rest-command-startRest");

        _clock.Advance(Minutes(1));
        await h.PumpAsync(Seconds(1));
        await TapAsync("rest-command-finishRest");

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(_clock.Now(), snapshot.WorkIntervalStartedAt);
        Assert.Equal(_clock.Now().Add(Minutes(25)), snapshot.NextRestAt);
        Assert.Equal(RestFinishReason.Early, snapshot.LastRestFinished?.RestFinishReason);
        Assert.Null(_shell.Rest);
        Assert.True(h.IsVisible("phase-running"));
    }

    [AvaloniaFact]
    public async Task ClosingScreenDoesNotStopRestAndReopeningShowsSameExercise()
    {
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();
        await OpenRestScreenAsync();
        await TapAsync("rest-command-startRest");

        await TapAsync("rest-screen-close");

        Assert.Null(_shell.Rest);
        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(_clock.Now()).Phase);
        Assert.True(h.IsVisible("phase-resting"));
        Assert.True(h.IsVisible("open-rest-screen"));

        _clock.Advance(Minutes(1));
        await h.PumpAsync(Seconds(1));

        Assert.False(h.IsVisible("rest-screen-countdown"));

        await OpenRestScreenAsync();

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(Minutes(2), snapshot.RemainingRest);
        Assert.True(h.IsVisible("rest-screen-countdown"));
        Assert.Equal(snapshot.CurrentExercise!.Name, h.ControlText("exercise-current-name"));
    }

    [AvaloniaFact]
    public async Task StrictOfferScreenShowsAutoStartCountdown()
    {
        _engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();
        await OpenRestScreenAsync();

        Assert.True(h.IsVisible("rest-screen-strict-mode"));
        Assert.True(h.HasText("Строгий режим"));
        Assert.True(h.IsVisible("rest-screen-strict-countdown"));
        Assert.True(h.HasText("Отдых начнётся через 15 секунд"));

        _clock.Advance(Seconds(1));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.HasText("Отдых начнётся через 14 секунд"));
    }

    [AvaloniaFact]
    public async Task After15SecondsStrictRestStartsAndScreenShowsResting()
    {
        _engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();
        await OpenRestScreenAsync();

        _clock.Advance(Seconds(15));
        await h.PumpAsync(Seconds(1));

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(RestStartCause.Strict, snapshot.Events[^1].RestStartCause);
        Assert.NotNull(_shell.Rest);
        Assert.False(h.IsVisible("rest-screen-strict-mode"));
        Assert.False(h.IsVisible("rest-screen-strict-countdown"));
        Assert.True(h.IsVisible("rest-screen-countdown"));
        Assert.True(h.IsVisible("exercise-current"));
        Assert.True(h.IsVisible("rest-command-finishRest"));
    }

    [AvaloniaFact]
    public async Task WithoutActiveStrictModeRestScreenShowsNoCountdown()
    {
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();
        await OpenRestScreenAsync();

        Assert.False(h.IsVisible("rest-screen-strict-mode"));
        Assert.False(h.IsVisible("rest-screen-strict-countdown"));
    }

    [AvaloniaFact]
    public async Task WithNotificationsDisabledStrictModeDoesNotCountDown()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings { StrictMode = true, NotificationsEnabled = false });
        await PumpAppAsync();
        using var h = _harness;
        await OfferRestAsync();
        await OpenRestScreenAsync();

        Assert.False(h.IsVisible("rest-screen-strict-mode"));
        Assert.False(h.IsVisible("rest-screen-strict-countdown"));
    }

    [AvaloniaFact]
    public async Task HeldRestCannotBeClosedByCrossOrSystemBack()
    {
        StartResting();
        var (h, vm, closedCount) = await OpenDirectRestAsync(hold: true);
        using var harness = h;

        Assert.NotNull(harness.FindKey("rest-command-finishRest"));
        Assert.False(harness.IsVisible("rest-screen-close"));

        Assert.False(vm.TrySystemBack());
        Assert.Equal(0, closedCount());
        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(_clock.Now()).Phase);
    }

    [AvaloniaFact]
    public async Task FinishNowWorksInHeldRest()
    {
        StartResting();
        var (h, vm, closedCount) = await OpenDirectRestAsync(hold: true);
        using var harness = h;

        await harness.TapAsync("rest-command-finishRest");

        Assert.Equal(1, closedCount());
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(_clock.Now()).Phase);
    }

    [AvaloniaFact]
    public async Task AutomaticEndOfHeldRestClosesScreen()
    {
        StartResting();
        var (h, vm, closedCount) = await OpenDirectRestAsync(hold: true);
        using var harness = h;

        _clock.Advance(Minutes(3));
        await harness.PumpAsync(Seconds(1));

        Assert.Equal(1, closedCount());
        Assert.Equal(WorkDayPhase.Running, _engine.Snapshot(_clock.Now()).Phase);
    }

    [AvaloniaFact]
    public async Task WithoutHoldCrossAndSystemBackCloseScreen()
    {
        StartResting();
        var (h, vm, closedCount) = await OpenDirectRestAsync(hold: false);
        using var harness = h;

        Assert.True(harness.IsVisible("rest-screen-close"));
        await harness.TapAsync("rest-screen-close");

        Assert.Equal(1, closedCount());
        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(_clock.Now()).Phase);

        var (h2, vm2, closedCount2) = await OpenDirectRestAsync(hold: false);
        using var harness2 = h2;
        Assert.True(vm2.TrySystemBack());
        Assert.Equal(1, closedCount2());
        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(_clock.Now()).Phase);
    }
}
