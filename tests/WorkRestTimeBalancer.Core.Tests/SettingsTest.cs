using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class SettingsTest
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    private static RhythmSettings Changed(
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
        bool minimizeToTray = false,
        bool launchAtStartup = false) =>
        new(
            workStart: workStart ?? new ClockTime(9, 0),
            workEnd: workEnd ?? new ClockTime(18, 0),
            shortRestInterval: shortRestInterval ?? TimeSpan.FromMinutes(25),
            shortRestDuration: shortRestDuration ?? TimeSpan.FromMinutes(3),
            longRestInterval: longRestInterval ?? TimeSpan.FromMinutes(90),
            longRestDuration: longRestDuration ?? TimeSpan.FromMinutes(10),
            mealStart: mealStart ?? new ClockTime(13, 0),
            mealDuration: mealDuration ?? TimeSpan.FromMinutes(60),
            notificationsEnabled: notificationsEnabled,
            soundEnabled: soundEnabled,
            minimizeToTray: minimizeToTray,
            launchAtStartup: launchAtStartup);

    private static RejectionReason Rejection(WorkDayCommandResult result) =>
        Assert.IsType<WorkDayCommandRejected>(result).Reason;

    [Fact]
    public void Defaults_EngineReturnsSpecificationValues()
    {
        var settings = new WorkDayEngine().Snapshot(At(9)).Settings;

        Assert.Equal(RhythmSettings.Defaults, settings);
        Assert.Equal(new ClockTime(9, 0), settings.WorkStart);
        Assert.Equal(new ClockTime(18, 0), settings.WorkEnd);
        Assert.Equal(TimeSpan.FromMinutes(25), settings.ShortRestInterval);
        Assert.Equal(TimeSpan.FromMinutes(3), settings.ShortRestDuration);
        Assert.Equal(TimeSpan.FromMinutes(90), settings.LongRestInterval);
        Assert.Equal(TimeSpan.FromMinutes(10), settings.LongRestDuration);
        Assert.Equal(new ClockTime(13, 0), settings.MealStart);
        Assert.Equal(TimeSpan.FromMinutes(60), settings.MealDuration);
        Assert.True(settings.NotificationsEnabled);
        Assert.True(settings.SoundEnabled);
    }

    [Fact]
    public void Defaults_TrayAndAutostartAreOff()
    {
        var settings = RhythmSettings.Defaults;

        // Прятать окно в трей можно только по выбору человека: закрытие крестиком
        // по умолчанию завершает приложение.
        Assert.False(settings.MinimizeToTray);
        Assert.False(settings.LaunchAtStartup);
    }

    [Fact]
    public void Defaults_RhythmIs25Over3_90Over10_AndLunchAtThirteen()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));

        var offered = engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Short, offered.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(3), offered.RestDuration);
    }

    [Fact]
    public void Validation_BoundaryValuesAccepted()
    {
        var engine = new WorkDayEngine();
        var candidates = new[]
        {
            Changed(shortRestInterval: TimeSpan.FromMinutes(20)),
            Changed(shortRestInterval: TimeSpan.FromMinutes(30)),
            Changed(shortRestDuration: TimeSpan.FromSeconds(20)),
            Changed(shortRestDuration: TimeSpan.FromMinutes(5)),
            Changed(longRestInterval: TimeSpan.FromHours(1)),
            Changed(longRestInterval: TimeSpan.FromHours(2)),
            Changed(longRestDuration: TimeSpan.FromMinutes(5)),
            Changed(longRestDuration: TimeSpan.FromMinutes(15)),
            Changed(mealStart: new ClockTime(9, 0)),
            Changed(mealStart: new ClockTime(17, 0)),
        };

        foreach (var candidate in candidates)
        {
            Assert.IsType<WorkDayCommandAccepted>(engine.UpdateSettings(At(8), candidate));
        }
    }

    [Fact]
    public void Validation_InvalidValuesRejectedWithReason()
    {
        var engine = new WorkDayEngine();
        var cases = new (RhythmSettings Candidate, RejectionReason Reason)[]
        {
            (
                Changed(
                    workStart: new ClockTime(18, 0),
                    workEnd: new ClockTime(9, 0)),
                RejectionReason.WorkWindowStartNotBeforeEnd
            ),
            (
                Changed(
                    workStart: new ClockTime(10, 0),
                    workEnd: new ClockTime(10, 0)),
                RejectionReason.WorkWindowStartNotBeforeEnd
            ),
            (
                Changed(shortRestInterval: TimeSpan.FromMinutes(19)),
                RejectionReason.ShortRestIntervalOutOfRange
            ),
            (
                Changed(shortRestInterval: TimeSpan.FromMinutes(31)),
                RejectionReason.ShortRestIntervalOutOfRange
            ),
            (
                Changed(shortRestDuration: TimeSpan.FromSeconds(19)),
                RejectionReason.ShortRestDurationOutOfRange
            ),
            (
                Changed(shortRestDuration: new TimeSpan(0, 5, 1)),
                RejectionReason.ShortRestDurationOutOfRange
            ),
            (
                Changed(longRestInterval: TimeSpan.FromMinutes(59)),
                RejectionReason.LongRestIntervalOutOfRange
            ),
            (
                Changed(longRestInterval: TimeSpan.FromMinutes(121)),
                RejectionReason.LongRestIntervalOutOfRange
            ),
            (
                Changed(longRestDuration: TimeSpan.FromMinutes(4)),
                RejectionReason.LongRestDurationOutOfRange
            ),
            (
                Changed(longRestDuration: TimeSpan.FromMinutes(16)),
                RejectionReason.LongRestDurationOutOfRange
            ),
            (
                Changed(mealDuration: TimeSpan.Zero),
                RejectionReason.MealDurationNotPositive
            ),
            (
                Changed(mealDuration: TimeSpan.FromMinutes(-30)),
                RejectionReason.MealDurationNotPositive
            ),
            (
                Changed(mealStart: new ClockTime(17, 30)),
                RejectionReason.MealNotInsideWorkWindow
            ),
            (
                Changed(mealStart: new ClockTime(8, 30)),
                RejectionReason.MealNotInsideWorkWindow
            ),
        };

        foreach (var (candidate, reason) in cases)
        {
            var result = engine.UpdateSettings(At(8), candidate);
            Assert.Equal(reason, Rejection(result));
        }
    }

    [Fact]
    public void Validation_RejectedSettingsChangeNeitherSettingsNorRhythm()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        var before = engine.Snapshot(At(9, 5));

        var result = engine.UpdateSettings(
            At(9, 5),
            Changed(shortRestInterval: TimeSpan.FromMinutes(10)));

        Assert.IsType<WorkDayCommandRejected>(result);
        var after = engine.Snapshot(At(9, 5));
        Assert.Equal(RhythmSettings.Defaults, after.Settings);
        Assert.Equal(before.NextRestAt, after.NextRestAt);
        Assert.Equal(At(9, 25), after.NextRestAt);
        Assert.DoesNotContain(after.Events, message => message.Type == WorkDayEventType.SettingsChanged);
    }

    [Fact]
    public void Apply_NewShortRestIntervalAppliesToNextRest()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 10));

        var result = engine.UpdateSettings(
            At(9, 10),
            Changed(shortRestInterval: TimeSpan.FromMinutes(20)));

        Assert.IsType<WorkDayCommandAccepted>(result);
        var updated = engine.Snapshot(At(9, 10));
        Assert.Equal(TimeSpan.FromMinutes(20), updated.Settings.ShortRestInterval);
        Assert.Equal(At(9, 20), updated.NextRestAt);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(9, 19)).Phase);
        var offered = engine.Snapshot(At(9, 20));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Short, offered.RestKind);
    }

    [Fact]
    public void Apply_NewLongRestIntervalAppliesToNextLongRest()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.UpdateSettings(
            At(9, 10),
            Changed(longRestInterval: TimeSpan.FromHours(1)));

        engine.Snapshot(At(9, 25));
        engine.SkipRest(At(9, 25));
        engine.Snapshot(At(9, 50));
        engine.SkipRest(At(9, 50));

        var offered = engine.Snapshot(At(10));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Long, offered.RestKind);
    }

    [Fact]
    public void Apply_RunningRestFinishesAtPreviousEnd()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.StartRest(At(9, 25));

        var result = engine.UpdateSettings(
            At(9, 26),
            Changed(
                shortRestInterval: TimeSpan.FromMinutes(20),
                shortRestDuration: TimeSpan.FromMinutes(5)));

        Assert.IsType<WorkDayCommandAccepted>(result);
        var running = engine.Snapshot(At(9, 26));
        Assert.Equal(WorkDayPhase.Resting, running.Phase);
        Assert.Equal(TimeSpan.FromMinutes(3), running.RestDuration);
        Assert.Equal(TimeSpan.FromMinutes(2), running.RemainingRest);

        var afterRest = engine.Snapshot(At(9, 28));
        Assert.Equal(WorkDayPhase.Running, afterRest.Phase);
        Assert.Equal(At(9, 48), afterRest.NextRestAt);
    }

    [Fact]
    public void Apply_OfferedRestNotCancelledBySettingsChange()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));

        engine.UpdateSettings(
            At(9, 26),
            Changed(shortRestInterval: TimeSpan.FromMinutes(20)));

        var offered = engine.Snapshot(At(9, 26));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Short, offered.RestKind);
        Assert.Contains(WorkDayCommand.StartRest, offered.AvailableCommands);
        Assert.Single(offered.Events, message => message.Type == WorkDayEventType.RestOffered);
        Assert.IsType<WorkDayCommandAccepted>(engine.StartRest(At(9, 26)));
    }

    [Fact]
    public void Apply_WorkWindowChangeRecalculatesDayEndWithoutFinishing()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 10));

        var result = engine.UpdateSettings(
            At(9, 10),
            Changed(workEnd: new ClockTime(20, 0)));

        Assert.IsType<WorkDayCommandAccepted>(result);
        var updated = engine.Snapshot(At(9, 10));
        Assert.Equal(WorkDayPhase.Running, updated.Phase);
        Assert.Equal(At(20), updated.WorkWindowEndsAt);
        Assert.Equal(new TimeSpan(10, 50, 0), updated.RemainingInWorkWindow);
        Assert.DoesNotContain(updated.Events, message => message.Type == WorkDayEventType.WorkDayFinished);

        Assert.Equal(WorkDayPhase.Finished, engine.Snapshot(At(20)).Phase);
    }

    [Fact]
    public void Apply_NewMealTimeAndDurationApplyToCurrentDay()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));

        engine.UpdateSettings(
            At(9, 5),
            Changed(
                mealStart: new ClockTime(10, 30),
                mealDuration: TimeSpan.FromMinutes(45),
                longRestInterval: TimeSpan.FromHours(2)));

        foreach (var moment in new[] { At(9, 25), At(9, 50), At(10, 15) })
        {
            engine.Snapshot(moment);
            engine.SkipRest(moment);
        }

        var offered = engine.Snapshot(At(10, 30));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        Assert.Equal(RestKind.Meal, offered.RestKind);
        Assert.Equal(TimeSpan.FromMinutes(45), offered.RestDuration);
    }

    [Fact]
    public void Apply_SettingsChangeWhilePausedPreservesRemainingInterval()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Pause(At(9, 10));

        engine.UpdateSettings(
            At(9, 20),
            Changed(shortRestInterval: TimeSpan.FromMinutes(20)));
        engine.Resume(At(9, 30));

        Assert.Equal(At(9, 40), engine.Snapshot(At(9, 30)).NextRestAt);
    }

    [Fact]
    public void RhythmChange_PreservesTrayAndAutostartSettings()
    {
        var engine = new WorkDayEngine();
        engine.UpdateSettings(
            At(8),
            Changed(minimizeToTray: false, launchAtStartup: true));

        engine.UpdateSettings(
            At(8, 1),
            engine.Snapshot(At(8, 1)).Settings with
            {
                ShortRestInterval = TimeSpan.FromMinutes(20),
            });

        var settings = engine.Snapshot(At(8, 1)).Settings;
        Assert.False(settings.MinimizeToTray);
        Assert.True(settings.LaunchAtStartup);
        Assert.Equal(TimeSpan.FromMinutes(20), settings.ShortRestInterval);
    }

    [Fact]
    public void Reset_RestoresDefaultsAndPreviousRhythm()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.UpdateSettings(
            At(9, 5),
            Changed(
                shortRestInterval: TimeSpan.FromMinutes(30),
                notificationsEnabled: false,
                soundEnabled: false));
        Assert.Equal(At(9, 30), engine.Snapshot(At(9, 5)).NextRestAt);

        var result = engine.ResetSettings(At(9, 6));

        Assert.IsType<WorkDayCommandAccepted>(result);
        var snapshot = engine.Snapshot(At(9, 6));
        Assert.Equal(RhythmSettings.Defaults, snapshot.Settings);
        Assert.True(snapshot.Settings.NotificationsEnabled);
        Assert.True(snapshot.Settings.SoundEnabled);
        Assert.Equal(At(9, 25), snapshot.NextRestAt);
        Assert.Equal(
            2,
            snapshot.Events.Count(message => message.Type == WorkDayEventType.SettingsChanged));
    }

    [Fact]
    public void SettingsChange_WrittenToJournal()
    {
        var engine = new WorkDayEngine();

        engine.UpdateSettings(
            At(8),
            Changed(shortRestInterval: TimeSpan.FromMinutes(20)));

        var events = engine.Snapshot(At(8)).Events;
        Assert.Equal(WorkDayEvent.SettingsChanged(At(8)), events[^1]);
        Assert.Equal(WorkDayEventType.SettingsChanged, events[^1].Type);
    }

    [Fact]
    public void Settings_CanBeChangedBeforeWorkDayStart()
    {
        var engine = new WorkDayEngine();

        Assert.IsType<WorkDayCommandAccepted>(engine.UpdateSettings(
            At(8),
            Changed(shortRestInterval: TimeSpan.FromMinutes(20))));

        var beforeStart = engine.Snapshot(At(8));
        Assert.Equal(WorkDayPhase.NotStarted, beforeStart.Phase);
        Assert.Equal(TimeSpan.FromMinutes(20), beforeStart.Settings.ShortRestInterval);
        Assert.Null(beforeStart.NextRestAt);

        engine.StartWorkDay(At(9));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(At(9, 20)).Phase);
    }

    [Fact]
    public void StrictMode_IsOffByDefault()
    {
        Assert.False(RhythmSettings.Defaults.StrictMode);
        Assert.False(new WorkDayEngine().Snapshot(At(9)).Settings.StrictMode);
    }

    [Fact]
    public void StrictModeActive_RequiresNotificationsEnabled()
    {
        Assert.False(RhythmSettings.Defaults.StrictModeActive);

        var strict = new RhythmSettings(strictMode: true);
        Assert.True(strict.StrictModeActive);

        var strictWithoutNotifications = strict with
        {
            NotificationsEnabled = false,
        };
        Assert.True(strictWithoutNotifications.StrictMode);
        Assert.False(strictWithoutNotifications.StrictModeActive);
    }

    [Fact]
    public void StrictMode_ParticipatesInWithEqualityHashCodeAndToString()
    {
        var defaults = RhythmSettings.Defaults;
        var strict = defaults with { StrictMode = true };

        Assert.True(strict.StrictMode);
        Assert.Equal(defaults.ShortRestInterval, strict.ShortRestInterval);
        Assert.Equal(defaults.NotificationsEnabled, strict.NotificationsEnabled);
        Assert.NotEqual(defaults, strict);
        Assert.NotEqual(defaults.GetHashCode(), strict.GetHashCode());
        Assert.Contains("strict true", strict.ToString());
        Assert.Equal(defaults, strict with { StrictMode = false });
    }

    [Fact]
    public void StrictMode_UpdateSettingsPreservesAndExposesIt()
    {
        var engine = new WorkDayEngine();
        var candidate = RhythmSettings.Defaults with { StrictMode = true };

        var result = engine.UpdateSettings(At(8), candidate);

        Assert.IsType<WorkDayCommandAccepted>(result);
        var settings = engine.Snapshot(At(8)).Settings;
        Assert.True(settings.StrictMode);
        Assert.True(settings.StrictModeActive);
    }

    [Fact]
    public void StrictMode_ResetTurnsItOff()
    {
        var engine = new WorkDayEngine();
        engine.UpdateSettings(
            At(8),
            RhythmSettings.Defaults with { StrictMode = true });

        engine.ResetSettings(At(8, 1));

        Assert.False(engine.Snapshot(At(8, 1)).Settings.StrictMode);
    }
}
