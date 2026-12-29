using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class WorkDayScreenTest
{
    private WorkDayEngine _engine = new();
    private FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private ManualTimerFactory _timers = new();

    private ShellViewModel NewShell(
        WorkDayEngine? engine = null,
        IClock? clock = null,
        ManualTimerFactory? timers = null,
        RestNotifications? notifications = null,
        IReminderStatusSource? reminderStatus = null)
    {
        _timers = timers ?? new ManualTimerFactory();
        var useClock = clock ?? _clock;
        _engine = engine ?? new WorkDayEngine();
        return new ShellViewModel(
            WorkDaySession.InMemory(_engine),
            clock: useClock,
            timers: _timers,
            notifications: notifications,
            reminderStatus: reminderStatus);
    }

    private static TimeSpan Seconds(int value) => TimeSpan.FromSeconds(value);
    private static TimeSpan Minutes(int value) => TimeSpan.FromMinutes(value);

    [AvaloniaFact]
    public async Task SettingsOpenByLabeledButton()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);

        Assert.True(h.HasText("Настройки"));
        await h.TapAsync("open-settings-screen");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));

        Assert.True(h.IsVisible("settings-short-rest-interval"));
    }

    [AvaloniaFact]
    public async Task ScreenButtonsMatchCorePhase()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);

        Assert.True(h.IsVisible("phase-notStarted"));
        Assert.True(h.IsVisible("command-start"));
        Assert.False(h.IsVisible("command-pause"));

        _clock.Advance(Minutes(10));
        await h.TapAsync("command-start");

        Assert.True(h.IsVisible("phase-running"));
        Assert.True(h.IsVisible("command-pause"));
        Assert.True(h.IsVisible("command-finish"));
        Assert.False(h.IsVisible("command-start"));

        await h.TapAsync("command-pause");

        Assert.True(h.IsVisible("phase-paused"));
        Assert.True(h.IsVisible("command-resume"));
        Assert.True(h.IsVisible("command-finish"));
        Assert.True(h.HasText("Завершить рабочий день"));

        await h.TapAsync("command-resume");
        Assert.True(h.IsVisible("phase-running"));

        await h.TapAsync("command-finish");
        Assert.True(h.IsVisible("phase-finished"));
        Assert.True(h.IsVisible("command-start"));
    }

    [AvaloniaFact]
    public async Task NoPhaseShowsWorkedMetric()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);

        Assert.True(h.IsVisible("phase-notStarted"));
        Assert.False(h.HasTextContaining("Отработано"));

        await h.TapAsync("command-start");
        Assert.True(h.IsVisible("phase-running"));
        Assert.False(h.HasTextContaining("Отработано"));

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.False(h.HasTextContaining("Отработано"));

        await h.TapAsync("command-startRest");
        Assert.True(h.IsVisible("phase-resting"));
        Assert.False(h.HasTextContaining("Отработано"));

        _clock.Advance(Minutes(3));
        await h.PumpAsync(Seconds(1));
        Assert.True(h.IsVisible("phase-running"));
        Assert.False(h.HasTextContaining("Отработано"));

        await h.TapAsync("command-pause");
        Assert.True(h.IsVisible("phase-paused"));
        Assert.False(h.HasTextContaining("Отработано"));

        await h.TapAsync("command-resume");
        await h.TapAsync("command-finish");
        Assert.True(h.IsVisible("phase-finished"));
        Assert.False(h.HasTextContaining("Отработано"));
    }

    [AvaloniaFact]
    public async Task WorkWindowRemainingHiddenInNotStartedAndFinished()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);

        Assert.True(h.IsVisible("phase-notStarted"));
        Assert.False(h.HasTextContaining("До конца рабочего окна"));

        await h.TapAsync("command-start");
        Assert.True(h.IsVisible("phase-running"));
        Assert.True(_engine.Snapshot(_clock.Now()).RemainingInWorkWindow > TimeSpan.Zero);
        Assert.True(h.HasTextContaining("До конца рабочего окна"));

        await h.TapAsync("command-finish");
        Assert.True(h.IsVisible("phase-finished"));
        Assert.True(_engine.Snapshot(_clock.Now()).RemainingInWorkWindow > TimeSpan.Zero);
        Assert.False(h.HasTextContaining("До конца рабочего окна"));
    }

    [AvaloniaFact]
    public async Task NextRestTimeAbsentInNotStartedAndFinished()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);

        Assert.True(h.IsVisible("phase-notStarted"));
        Assert.Null(_engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.False(h.IsVisible("next-rest-time"));

        await h.TapAsync("command-start");
        await h.TapAsync("command-finish");

        Assert.True(h.IsVisible("phase-finished"));
        Assert.Null(_engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.False(h.IsVisible("next-rest-time"));
        Assert.False(h.HasTextContaining("Следующий отдых в"));
    }

    [AvaloniaFact]
    public async Task WorkWindowRemainingShownInActivePhases()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");
        Assert.True(h.IsVisible("phase-running"));
        Assert.True(h.HasTextContaining("До конца рабочего окна"));

        await h.TapAsync("command-pause");
        Assert.True(h.IsVisible("phase-paused"));
        Assert.True(h.HasTextContaining("До конца рабочего окна"));

        await h.TapAsync("command-resume");
        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.True(h.HasTextContaining("До конца рабочего окна"));

        await h.TapAsync("command-startRest");
        Assert.True(h.IsVisible("phase-resting"));
        Assert.True(h.HasTextContaining("До конца рабочего окна"));
    }

    [AvaloniaFact]
    public async Task OfferPhaseHasNoNextRestTimeLine()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");
        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.Null(_engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.False(h.IsVisible("next-rest-time"));
        Assert.False(h.HasTextContaining("Следующий отдых в"));
    }

    [AvaloniaFact]
    public async Task RunningShowsAbsoluteNextRestAndPauseHidesIt()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");
        Assert.True(h.IsVisible("phase-running"));

        Assert.Equal(new DateTime(2026, 3, 4, 9, 25, 0), _engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.True(h.IsVisible("next-rest-time"));
        Assert.True(h.HasText("Следующий отдых в 09:25"));
        Assert.False(h.HasTextContaining("До следующего отдыха"));

        await h.TapAsync("command-pause");
        Assert.True(h.IsVisible("phase-paused"));
        Assert.Equal(new DateTime(2026, 3, 4, 9, 25, 0), _engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.False(h.IsVisible("next-rest-time"));
        Assert.False(h.HasTextContaining("Следующий отдых в"));

        _clock.Advance(Minutes(10));
        await h.TapAsync("command-resume");
        Assert.True(h.IsVisible("phase-running"));
        Assert.Equal(new DateTime(2026, 3, 4, 9, 35, 0), _engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.True(h.HasText("Следующий отдых в 09:35"));
    }

    [AvaloniaFact]
    public async Task AfterPauseMealRemainsWallClockTime()
    {
        _clock = new FakeClock(new DateTime(2026, 3, 4, 12, 40, 0));
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");

        Assert.True(h.HasText("Следующий отдых в 13:00"));

        await h.TapAsync("command-pause");
        _clock.Advance(Minutes(10));
        await h.TapAsync("command-resume");

        Assert.Equal(new DateTime(2026, 3, 4, 13, 0, 0), _engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.True(h.HasText("Следующий отдых в 13:00"));
    }

    [AvaloniaFact]
    public async Task PauseInOfferDoesNotShowNextRestLine()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");
        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        Assert.True(h.IsVisible("phase-restOffered"));

        await h.TapAsync("command-pause");

        Assert.True(h.IsVisible("phase-paused"));
        Assert.Null(_engine.Snapshot(_clock.Now()).NextRestAt);
        Assert.False(h.IsVisible("next-rest-time"));
        Assert.False(h.HasTextContaining("Следующий отдых в"));
    }

    [AvaloniaFact]
    public async Task ScreenTickFinishesDayAtWorkWindowEnd()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");

        _clock.Advance(TimeSpan.FromHours(9));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-finished"));
        Assert.False(h.IsVisible("command-start"));
    }

    [AvaloniaFact]
    public async Task ScreenShowsTimeToRestAndOffersToStartIt()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");

        Assert.True(h.IsVisible("next-rest-time"));
        Assert.True(h.HasText("Следующий отдых в 09:25"));
        Assert.True(h.IsVisible("phase-running"));

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.True(h.IsVisible("command-startRest"));
        Assert.True(h.IsVisible("command-skipRest"));

        await h.TapAsync("command-startRest");

        Assert.True(h.IsVisible("phase-resting"));
        Assert.True(h.IsVisible("rest-countdown"));
        Assert.False(h.IsVisible("next-rest-time"));
        Assert.False(h.IsVisible("command-startRest"));
    }

    [AvaloniaFact]
    public async Task ScreenTickEndsRestAndStartsNextInterval()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");
        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.TapAsync("command-startRest");

        _clock.Advance(Minutes(3));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-running"));
        Assert.False(h.IsVisible("rest-countdown"));
        Assert.True(h.IsVisible("next-rest-time"));
        Assert.True(h.HasText("Следующий отдых в 09:53"));
        Assert.True(h.IsVisible("command-pause"));
    }

    [AvaloniaFact]
    public async Task SkipImmediatelyReturnsNextRestTime()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");
        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));

        await h.TapAsync("command-skipRest");

        Assert.True(h.IsVisible("phase-running"));
        Assert.True(h.IsVisible("next-rest-time"));
        Assert.True(h.HasText("Следующий отдых в 09:50"));
        Assert.False(h.IsVisible("command-skipRest"));
    }

    [AvaloniaFact]
    public async Task ManualMealStartAvailableFromMainScreen()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");

        Assert.True(h.IsVisible("command-startMeal"));

        await h.TapAsync("command-startMeal");

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(RestKind.Meal, snapshot.RestKind);
        Assert.NotNull(snapshot.CurrentExercise);
        Assert.NotEmpty(snapshot.Exercises);
        Assert.True(h.IsVisible("phase-resting"));
        Assert.True(h.IsVisible("rest-kind"));
        Assert.False(h.IsVisible("command-startMeal"));
        Assert.True(h.IsVisible("open-rest-screen"));
    }

    [AvaloniaFact]
    public async Task AfterMealManualStartNoLongerOffered()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");
        await h.TapAsync("command-startMeal");

        _clock.Advance(Minutes(60));
        await h.PumpAsync(Seconds(1));

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Null(snapshot.RestKind);
        Assert.False(h.IsVisible("command-startMeal"));
    }

    [AvaloniaFact]
    public async Task PostponeTwiceThenButtonDisappears()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.True(h.IsVisible("command-postponeRest"));
        Assert.True(h.IsVisible("postponements-left"));

        await h.TapAsync("command-postponeRest");

        Assert.True(h.IsVisible("phase-running"));
        Assert.False(h.IsVisible("command-postponeRest"));
        Assert.True(h.HasText("Следующий отдых в 09:30"));

        _clock.Advance(Minutes(5));
        await h.PumpAsync(Seconds(1));
        Assert.True(h.IsVisible("phase-restOffered"));
        await h.TapAsync("command-postponeRest");

        _clock.Advance(Minutes(5));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.False(h.IsVisible("command-postponeRest"));
        Assert.True(h.IsVisible("command-startRest"));
        Assert.True(h.IsVisible("command-skipRest"));
    }

    [AvaloniaFact]
    public async Task ScreenCatchesUpAfterLockedScreen()
    {
        var suspended = new SuspendingClock(new DateTime(2026, 3, 4, 9, 0, 0));
        var timers = new ManualTimerFactory();
        var engine = new WorkDayEngine();
        var shell = new ShellViewModel(
            WorkDaySession.InMemory(engine),
            clock: suspended,
            timers: timers);
        _timers = timers;
        _engine = engine;
        using var h = await ShellHarness.OpenAsync(shell, timers);
        await h.TapAsync("command-start");

        Assert.True(h.HasText("До конца рабочего окна: 9 ч"));

        suspended.Sleep(TimeSpan.FromHours(2));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.HasText("До конца рабочего окна: 7 ч"));
    }

    [AvaloniaFact]
    public async Task BackgroundScreenDoesNotTakeOfferOrRemoveReminder()
    {
        var platform = new FakeRestNotificationPlatform();
        var notifications = new RestNotifications(platform: platform);
        var engine = new WorkDayEngine(reminders: notifications);
        await notifications.InitializeAsync();
        var shell = NewShell(engine: engine, notifications: notifications);
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.PumpAsync();
        await h.TapAsync("command-start");
        Assert.NotEmpty(platform.Scheduled);
        var cancelsBefore = platform.CancelAllCalls;

        await h.HideAppAsync();
        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(2));

        Assert.Equal(cancelsBefore, platform.CancelAllCalls);
        Assert.NotEmpty(platform.Scheduled);

        await h.ShowAppAsync();
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-restOffered"));
    }

    [AvaloniaFact]
    public async Task StrictOfferShowsAutoStartCountdownOnMainScreen()
    {
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var shell = NewShell(engine: engine);
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");

        Assert.False(h.IsVisible("strict-countdown"));

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));
        await h.PumpAsync();

        if (h.IsVisible("rest-screen-close"))
        {
            await h.TapAsync("rest-screen-close");
            await h.PumpAsync(TimeSpan.FromMilliseconds(400));
            await h.PumpAsync(Seconds(1));
        }

        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.True(h.IsVisible("strict-countdown"));
        Assert.True(h.HasText("Отдых начнётся через 15 секунд"));

        _clock.Advance(Seconds(1));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.HasText("Отдых начнётся через 14 секунд"));

        await h.TapAsync("command-startRest");

        Assert.True(h.IsVisible("phase-resting"));
        Assert.False(h.IsVisible("strict-countdown"));
    }

    [AvaloniaFact]
    public async Task WithoutStrictModeMainScreenShowsNoAutoStartCountdown()
    {
        var shell = NewShell();
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.TapAsync("command-start");

        _clock.Advance(Minutes(25));
        await h.PumpAsync(Seconds(1));

        Assert.True(h.IsVisible("phase-restOffered"));
        Assert.False(h.IsVisible("strict-countdown"));
    }

    [AvaloniaFact]
    public async Task CapabilityWarningShowsWhatStrictModeLacks()
    {
        var source = new FakeReminderStatusSource(new ReminderStatus(ExactAlarms: false, NotificationsAllowed: true)
        {
            FullScreenIntent = FullScreenIntentPermission.Granted,
            BatteryOptimizationsIgnored = false,
        });
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var shell = NewShell(engine: engine, reminderStatus: source);
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.PumpAsync();
        await h.TapAsync("command-start");

        Assert.True(h.IsVisible("strict-capability-warning"));

        await h.TapAsync("strict-capability-warning");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));

        Assert.True(h.HasText("Нет точных будильников"));
        Assert.True(h.HasTextContaining("отдых начнётся не вовремя"));
        Assert.True(h.HasText("Включена оптимизация батареи"));

        await h.TapAsync("capability-request-exactAlarms");
        await h.PumpAsync(TimeSpan.FromMilliseconds(400));

        Assert.Equal(1, source.ExactAlarmRequests);
    }

    [AvaloniaFact]
    public async Task NoWarningWithoutMissingAccess()
    {
        var source = new FakeReminderStatusSource(new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
        {
            FullScreenIntent = FullScreenIntentPermission.Granted,
            BatteryOptimizationsIgnored = true,
        });
        var engine = new WorkDayEngine(settings: new RhythmSettings { StrictMode = true });
        var shell = NewShell(engine: engine, reminderStatus: source);
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.PumpAsync();
        await h.TapAsync("command-start");

        Assert.False(h.IsVisible("strict-capability-warning"));
    }

    [AvaloniaFact]
    public async Task NoWarningWithoutStrictMode()
    {
        var source = new FakeReminderStatusSource(new ReminderStatus(ExactAlarms: false, NotificationsAllowed: true)
        {
            BatteryOptimizationsIgnored = false,
        });
        var shell = NewShell(reminderStatus: source);
        using var h = await ShellHarness.OpenAsync(shell, _timers);
        await h.PumpAsync();
        await h.TapAsync("command-start");

        Assert.False(h.IsVisible("strict-capability-warning"));
    }
}
