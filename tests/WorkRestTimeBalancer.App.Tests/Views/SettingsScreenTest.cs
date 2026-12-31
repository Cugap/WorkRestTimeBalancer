using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class SettingsScreenTest
{
    private const string LinuxStrictNoTraySubtitle =
        "Строгий режим недоступен: нужен хост StatusNotifierItem " +
        "(расширение AppIndicator, например в GNOME)";
    private const string LinuxStrictSubtitle =
        "Через 15 секунд предложенный отдых начнётся сам: окно выйдет на весь " +
        "экран и удержит внимание в пределах возможностей рабочего окружения; " +
        "на Wayland композитор может не дать удержать окно поверх других";
    private const string LinuxAutostartWithStrict =
        "Приложение стартует автоматически при входе в систему. Без автозапуска " +
        "после перезагрузки строгий режим не работает, пока приложение не " +
        "запустят вручную";
    private const string LinuxAutostartWithoutStrict =
        "Приложение стартует автоматически при входе в систему. Без автозапуска " +
        "после перезагрузки оно не запустится, пока его не откроют вручную";

    private FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private WorkDayEngine _engine = new();
    private ManualTimerFactory _timers = new();
    private ShellViewModel _shell = null!;
    private ShellHarness _harness = null!;

    private async Task<ShellHarness> PumpAppAsync(
        IReminderStatusSource? reminderStatus = null,
        IDesktopPreferences? desktopPreferences = null,
        DocumentFileGateway? fileGateway = null,
        DiagnosticsLog? diagnosticsLog = null,
        RestNotifications? notifications = null)
    {
        _timers = new ManualTimerFactory();
        _shell = new ShellViewModel(
            WorkDaySession.InMemory(_engine),
            clock: _clock,
            timers: _timers,
            notifications: notifications,
            reminderStatus: reminderStatus,
            desktopPreferences: desktopPreferences,
            fileGateway: fileGateway,
            diagnosticsLog: diagnosticsLog);
        _harness = await ShellHarness.OpenAsync(_shell, _timers);
        return _harness;
    }

    private RhythmSettings Settings() => _engine.Snapshot(_clock.Now()).Settings;

    private async Task TapAsync(string key)
    {
        await _harness.TapAsync(key);
        await _harness.PumpAsync(TimeSpan.FromMilliseconds(400));
    }

    private async Task OpenSettingsAsync() => await TapAsync("open-settings-screen");

    private async Task EnterAsync(string name, string text)
    {
        await _harness.EnterTextAsync($"settings-{name}", text);
        await _harness.PumpAsync();
    }

    private string FieldText(string name) => _harness.TextBox($"settings-{name}").Text ?? string.Empty;

    private bool FieldErrorVisible(string name) => _harness.IsVisible($"settings-error-{name}");

    private static FakeDesktopPreferences LinuxDesktop(bool trayAvailable, bool accepts = true) =>
        new(
            platform: PlatformKind.Linux,
            trayAvailable: trayAvailable,
            accepts: accepts);

    /// <summary>macOS: трей поднимается сразу, строгий режим недоступен, значок — в строке меню.</summary>
    private static FakeDesktopPreferences MacDesktop() =>
        new(
            platform: PlatformKind.MacOS,
            trayAvailable: true);

    [AvaloniaFact]
    public async Task MacStrictModeInactiveAndExplained()
    {
        var desktop = MacDesktop();
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        var strict = h.Toggle("settings-strict-mode");
        Assert.False(strict.IsEffectivelyEnabled);
        Assert.False(strict.IsChecked ?? false);
        Assert.True(h.HasText("На macOS строгий режим пока недоступен"));
        Assert.False(h.HasTextContaining("15 секунд"));
        Assert.False(h.HasTextContaining("Wayland"));
        Assert.False(h.HasTextContaining("панели задач"));
        Assert.False(h.HasTextContaining("при входе в Windows"));

        await TapAsync("settings-strict-mode");
        Assert.False(Settings().StrictMode);
    }

    [AvaloniaFact]
    public async Task MacImportStrictDisablesAndExplains()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with { StrictMode = true },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = MacDesktop();
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.False(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.Null(desktop.CloseToTray);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.True(h.IsVisible("settings-desktop-notice"));
        var notice = h.ControlText("settings-desktop-notice");
        Assert.Contains("На macOS строгий режим пока недоступен", notice);
        Assert.Contains("поэтому он выключен", notice);
        Assert.DoesNotContain("На Linux", notice);
        Assert.DoesNotContain("StatusNotifierItem", notice);
        var strict = h.Toggle("settings-strict-mode");
        Assert.False(strict.IsChecked ?? false);
        Assert.False(strict.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task MacAutostartTextsWithoutWindowsPhrases()
    {
        var desktop = MacDesktop();
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        // Строка «Сворачивать в трей» на macOS скрыта (тикет 02), поэтому
        // из десктопных текстов проверяем только автозапуск — без Windows-формы.
        Assert.True(h.HasTextContaining("при входе в систему"));
        Assert.False(h.HasTextContaining("при входе в Windows"));

        await TapAsync("settings-launch-at-startup");
        Assert.True(desktop.LaunchAtStartup);
        Assert.True(Settings().LaunchAtStartup);
    }

    [AvaloniaFact]
    public async Task InvalidCoreSettingsExplainedAndFixable()
    {
        _engine = new WorkDayEngine(
            settings: RhythmSettings.Defaults with { ShortRestInterval = TimeSpan.FromMinutes(10) });
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        Assert.True(h.IsVisible("settings-current-invalid"));
        Assert.True(h.HasTextContaining("от 20 до 30 минут"));

        await EnterAsync("short-rest-interval", "25");
        await TapAsync("settings-save");

        Assert.Equal(TimeSpan.FromMinutes(25), Settings().ShortRestInterval);
        Assert.Null(_shell.Settings);
        Assert.False(h.IsVisible("settings-save"));
    }

    [AvaloniaFact]
    public async Task SettingsOpensFromMainAndShowsCore()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        Assert.NotNull(_shell.Settings);
        Assert.Equal("09:00", FieldText("work-start"));
        Assert.Equal("18:00", FieldText("work-end"));
        Assert.Equal("25", FieldText("short-rest-interval"));
        Assert.Equal("180", FieldText("short-rest-duration"));
        Assert.Equal("90", FieldText("long-rest-interval"));
        Assert.Equal("10", FieldText("long-rest-duration"));
        Assert.Equal("13:00", FieldText("meal-start"));
        Assert.Equal("60", FieldText("meal-duration"));
    }

    [AvaloniaFact]
    public async Task FieldsShowMeasurementUnits()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        Assert.True(h.HasText("Короткий отдых, интервал, мин"));
        Assert.True(h.HasText("Короткий отдых, длительность, с"));
        Assert.True(h.HasText("Длинный отдых, интервал, мин"));
        Assert.True(h.HasText("Длинный отдых, длительность, мин"));
        Assert.True(h.HasText("Обед, длительность, мин"));
        Assert.Equal("180", FieldText("short-rest-duration"));
        Assert.Equal("25", FieldText("short-rest-interval"));
    }

    [AvaloniaFact]
    public async Task SaveSendsNewValuesToCore()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        await EnterAsync("work-end", "20:00");
        await EnterAsync("short-rest-interval", "30");
        await EnterAsync("short-rest-duration", "240");
        await EnterAsync("long-rest-interval", "120");
        await EnterAsync("long-rest-duration", "15");
        await EnterAsync("meal-start", "14:00");
        await EnterAsync("meal-duration", "45");
        await TapAsync("settings-save");

        Assert.Equal(
            RhythmSettings.Defaults with
            {
                WorkStart = new ClockTime(9, 0),
                WorkEnd = new ClockTime(20, 0),
                ShortRestInterval = TimeSpan.FromMinutes(30),
                ShortRestDuration = TimeSpan.FromMinutes(4),
                LongRestInterval = TimeSpan.FromMinutes(120),
                LongRestDuration = TimeSpan.FromMinutes(15),
                MealStart = new ClockTime(14, 0),
                MealDuration = TimeSpan.FromMinutes(45),
            },
            Settings());
        Assert.Null(_shell.Settings);
    }

    [AvaloniaFact]
    public async Task InvalidValueShowsErrorAndDoesNotChangeCore()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        await EnterAsync("short-rest-interval", "10");
        await TapAsync("settings-save");

        Assert.True(FieldErrorVisible("short-rest-interval"));
        Assert.True(h.IsVisible("settings-short-rest-interval"));
        Assert.Equal(RhythmSettings.Defaults, Settings());
    }

    [AvaloniaFact]
    public async Task UnparseableValueShowsFormatError()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        await EnterAsync("short-rest-interval", "abc");
        await TapAsync("settings-save");

        Assert.True(FieldErrorVisible("short-rest-interval"));
        Assert.Equal(RhythmSettings.Defaults, Settings());
    }

    [AvaloniaFact]
    public async Task DefaultsButtonResetsCoreSettings()
    {
        _engine = new WorkDayEngine(
            settings: new RhythmSettings
            {
                ShortRestInterval = TimeSpan.FromMinutes(30),
                ShortRestDuration = TimeSpan.FromMinutes(5),
            });
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        Assert.Equal("30", FieldText("short-rest-interval"));

        await TapAsync("settings-defaults");

        Assert.Equal(RhythmSettings.Defaults, Settings());
        Assert.Null(_shell.Settings);
    }

    [AvaloniaFact]
    public async Task ChangingSettingsDuringRestDoesNotEndRest()
    {
        using var h = await PumpAppAsync();
        await TapAsync("command-start");
        _clock.Advance(TimeSpan.FromMinutes(25));
        await h.PumpAsync(TimeSpan.FromSeconds(1));
        await TapAsync("command-startRest");

        Assert.Equal(WorkDayPhase.Resting, _engine.Snapshot(_clock.Now()).Phase);

        await OpenSettingsAsync();
        await EnterAsync("short-rest-duration", "300");
        await EnterAsync("short-rest-interval", "30");
        await TapAsync("settings-save");

        var snapshot = _engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.Resting, snapshot.Phase);
        Assert.Equal(TimeSpan.FromMinutes(3), snapshot.RestDuration);
        Assert.Equal(TimeSpan.FromMinutes(3), snapshot.RemainingRest);
        Assert.Equal(TimeSpan.FromMinutes(5), snapshot.Settings.ShortRestDuration);
    }

    [AvaloniaFact]
    public async Task NotificationSwitchesApplyImmediately()
    {
        var reminders = new RecordingReminderPort();
        _engine = new WorkDayEngine(reminders: reminders);
        _engine.StartWorkDay(_clock.Now());
        Assert.NotEmpty(reminders.Planned);
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        await TapAsync("settings-notifications");
        Assert.False(Settings().NotificationsEnabled);
        await h.PumpAsync();
        Assert.Empty(reminders.Planned);

        await TapAsync("settings-notifications");
        Assert.True(Settings().NotificationsEnabled);
        await h.PumpAsync();
        Assert.NotEmpty(reminders.Planned);

        await TapAsync("settings-sound");
        Assert.False(Settings().SoundEnabled);
        await h.PumpAsync();
        Assert.All(reminders.Planned, reminder => Assert.False(reminder.PlaySound));
    }

    [AvaloniaFact]
    public async Task WithoutExactAlarmsSettingsHonestlySaySo()
    {
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: false, NotificationsAllowed: true));
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.IsVisible("settings-exact-alarms"));
        Assert.True(h.HasTextContaining("неточные"));

        await TapAsync("settings-request-exact-alarms");

        Assert.Equal(1, status.ExactAlarmRequests);
        Assert.False(h.IsVisible("settings-request-exact-alarms"));
        Assert.True(h.HasTextContaining("точные"));
    }

    [AvaloniaFact]
    public async Task EnabledBatteryOptimizationVisibleInSettings()
    {
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
            {
                BatteryOptimizationsIgnored = false,
            });
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.IsVisible("settings-battery-optimization"));
        Assert.True(h.HasTextContaining("может заморозить"));
    }

    [AvaloniaFact]
    public async Task SystemNotificationBanVisibleInSettings()
    {
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: true, NotificationsAllowed: false));
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.IsVisible("settings-notifications-blocked"));
        Assert.False(h.IsVisible("settings-request-exact-alarms"));
    }

    [AvaloniaFact]
    public async Task StrictModeAfterSoundAndAppliesImmediately()
    {
        var desktop = new FakeDesktopPreferences();
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        var keys = h.ToggleKeysInOrder().ToList();
        Assert.Equal(
            keys.IndexOf("settings-sound") + 1,
            keys.IndexOf("settings-strict-mode"));
        Assert.True(h.HasTextContaining("15 секунд"));

        var eventsBefore = _engine.Snapshot(_clock.Now()).Events.Count;
        await TapAsync("settings-strict-mode");

        var saved = Settings();
        Assert.True(saved.StrictMode);
        Assert.True(saved.NotificationsEnabled);
        Assert.True(saved.MinimizeToTray);
        Assert.True(desktop.CloseToTray);
        Assert.Equal(eventsBefore + 1, _engine.Snapshot(_clock.Now()).Events.Count);
    }

    [AvaloniaFact]
    public async Task EnablingStrictEnablesNotificationsInOneUpdate()
    {
        _engine = new WorkDayEngine(
            settings: RhythmSettings.Defaults with { NotificationsEnabled = false });
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        var eventsBefore = _engine.Snapshot(_clock.Now()).Events.Count;
        await TapAsync("settings-strict-mode");

        Assert.True(Settings().StrictMode);
        Assert.True(Settings().NotificationsEnabled);
        Assert.Equal(eventsBefore + 1, _engine.Snapshot(_clock.Now()).Events.Count);
    }

    [AvaloniaFact]
    public async Task DisablingNotificationsDisablesStrictInOneUpdate()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();
        await TapAsync("settings-strict-mode");
        Assert.True(Settings().StrictMode);

        var eventsBefore = _engine.Snapshot(_clock.Now()).Events.Count;
        await TapAsync("settings-notifications");

        Assert.False(Settings().NotificationsEnabled);
        Assert.False(Settings().StrictMode);
        Assert.Equal(eventsBefore + 1, _engine.Snapshot(_clock.Now()).Events.Count);
    }

    [AvaloniaFact]
    public async Task DisablingStrictDoesNotTouchNotifications()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        await TapAsync("settings-strict-mode");
        await TapAsync("settings-strict-mode");

        Assert.False(Settings().StrictMode);
        Assert.True(Settings().NotificationsEnabled);
    }

    [AvaloniaFact]
    public async Task DisablingSoundDoesNotAffectStrictMode()
    {
        using var h = await PumpAppAsync();
        await OpenSettingsAsync();

        await TapAsync("settings-strict-mode");
        await TapAsync("settings-sound");

        Assert.False(Settings().SoundEnabled);
        Assert.True(Settings().StrictMode);
        Assert.True(Settings().NotificationsEnabled);
    }

    [AvaloniaFact]
    public async Task LinuxHonestlySaysRemindersOnlyWhileRunning()
    {
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
            {
                OnlyWhileRunning = true,
            });
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.IsVisible("settings-exact-alarms"));
        Assert.True(h.HasTextContaining("пока приложение запущено"));
        Assert.True(h.HasTextContaining("после выхода приложения"));
        Assert.False(h.HasTextContaining("Напоминания точные"));
        Assert.False(h.IsVisible("settings-request-exact-alarms"));
        Assert.False(h.IsVisible("settings-request-full-screen-intent"));
        Assert.False(h.IsVisible("settings-notifications-blocked"));
        Assert.False(h.IsVisible("settings-battery-optimization"));
        Assert.False(h.IsVisible("settings-oem-background-hint"));
    }

    [AvaloniaFact]
    public async Task OnlyWhileRunningHidesAllAndroidPermissionBlocks()
    {
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: false, NotificationsAllowed: false)
            {
                FullScreenIntent = FullScreenIntentPermission.Denied,
                BatteryOptimizationsIgnored = false,
                OnlyWhileRunning = true,
                OemBackgroundHint = true,
            });
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.HasTextContaining("пока приложение запущено"));
        Assert.False(h.IsVisible("settings-notifications-blocked"));
        Assert.False(h.IsVisible("settings-full-screen-intent"));
        Assert.False(h.IsVisible("settings-request-full-screen-intent"));
        Assert.False(h.IsVisible("settings-request-exact-alarms"));
        Assert.False(h.IsVisible("settings-battery-optimization"));
        Assert.False(h.IsVisible("settings-oem-background-hint"));
    }

    [AvaloniaFact]
    public async Task DesktopWithoutAndroidPermissionsHonestlySaysNotApplicable()
    {
        var status = new FakeReminderStatusSource(ReminderStatus.NotApplicable());
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.HasTextContaining("не применимы на этой платформе"));
        Assert.False(h.HasTextContaining("Напоминания точные"));
        Assert.False(h.HasTextContaining("Напоминания неточные"));
        Assert.False(h.IsVisible("settings-request-exact-alarms"));
        Assert.False(h.IsVisible("settings-request-full-screen-intent"));
        Assert.False(h.IsVisible("settings-notifications-blocked"));
        Assert.False(h.IsVisible("settings-battery-optimization"));
        Assert.False(h.IsVisible("settings-oem-background-hint"));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnAndroidAndWindowsExactTextPreserved(bool android)
    {
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
            {
                OemBackgroundHint = android,
            });
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.HasText(
            "Напоминания точные: система будит приложение в назначенную минуту"));
        Assert.False(h.HasTextContaining("пока приложение запущено"));
        Assert.False(h.HasTextContaining("после выхода приложения"));
        Assert.Equal(android, h.IsVisible("settings-oem-background-hint"));
    }

    [AvaloniaFact]
    public async Task WithoutFullScreenIntentSettingsWarnAndOfferRequest()
    {
        var status = new FakeReminderStatusSource(
            new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true)
            {
                FullScreenIntent = FullScreenIntentPermission.Denied,
            });
        using var h = await PumpAppAsync(reminderStatus: status);
        await OpenSettingsAsync();

        Assert.True(h.IsVisible("settings-full-screen-intent"));
        Assert.True(h.HasTextContaining("не сможет разбудить"));
        Assert.True(h.HasTextContaining("заблокированный экран"));

        await TapAsync("settings-request-full-screen-intent");

        Assert.Equal(1, status.FullScreenIntentRequests);
        Assert.False(h.IsVisible("settings-request-full-screen-intent"));
        Assert.False(h.HasTextContaining("не сможет разбудить"));
        Assert.True(h.HasTextContaining("сможет разбудить"));
    }

    [AvaloniaFact]
    public async Task DiagnosticsOpensFromSettings()
    {
        var log = new DiagnosticsLog(new FakeDiagnosticsStore());
        using var h = await PumpAppAsync(diagnosticsLog: log);
        await OpenSettingsAsync();

        await TapAsync("settings-diagnostics");

        Assert.NotNull(_shell.Diagnostics);
        Assert.True(h.HasText("Диагностика"));
    }

    [AvaloniaFact]
    public async Task WhileStrictActiveTrayIsOnAndUnavailable()
    {
        var desktop = new FakeDesktopPreferences();
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-strict-mode");

        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.True(tray.IsChecked);
        Assert.False(tray.IsEffectivelyEnabled);
        Assert.True(h.HasTextContaining("нужен запущенный процесс"));
        Assert.True(h.HasTextContaining("после перезагрузки"));

        await TapAsync("settings-strict-mode");

        var released = h.Toggle("settings-minimize-to-tray");
        Assert.True(released.IsEffectivelyEnabled);
        Assert.True(released.IsChecked);
    }

    [AvaloniaFact]
    public async Task IfSystemRefusedTrayStrictDoesNotTurnOn()
    {
        var desktop = new FakeDesktopPreferences(accepts: false);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-strict-mode");

        Assert.False(Settings().StrictMode);
        Assert.True(Settings().NotificationsEnabled);
        Assert.False(h.Toggle("settings-strict-mode").IsChecked ?? false);
        Assert.True(h.IsVisible("settings-desktop-error"));
        Assert.True(h.HasTextContaining("не включён"));
    }

    [AvaloniaFact]
    public async Task DefaultsDisablesStrictAndRestoresDefaults()
    {
        _engine = new WorkDayEngine(
            settings: RhythmSettings.Defaults with
            {
                StrictMode = true,
                MinimizeToTray = true,
                LaunchAtStartup = true,
            });
        var desktop = new FakeDesktopPreferences();
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-defaults");

        Assert.Equal(RhythmSettings.Defaults, Settings());
        Assert.False(desktop.CloseToTray);
        Assert.False(desktop.LaunchAtStartup);
        Assert.Null(_shell.Settings);
    }

    [AvaloniaFact]
    public async Task ImportWithActiveStrictEnablesTrayAndUpdatesSwitches()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                SoundEnabled = false,
                StrictMode = true,
                MinimizeToTray = false,
                LaunchAtStartup = true,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = new FakeDesktopPreferences();
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.True(saved.StrictMode);
        Assert.True(saved.NotificationsEnabled);
        Assert.False(saved.SoundEnabled);
        Assert.True(saved.LaunchAtStartup);
        Assert.True(saved.MinimizeToTray);
        Assert.True(desktop.CloseToTray);

        Assert.True(h.Toggle("settings-notifications").IsChecked);
        Assert.False(h.Toggle("settings-sound").IsChecked ?? false);
        Assert.True(h.Toggle("settings-strict-mode").IsChecked);
        Assert.True(h.Toggle("settings-launch-at-startup").IsChecked);
        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.True(tray.IsChecked);
        Assert.False(tray.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task EnablingNotificationsWithStoredStrictEnablesTrayInOneUpdate()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                NotificationsEnabled = false,
                StrictMode = true,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = new FakeDesktopPreferences();
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");
        Assert.False(Settings().StrictModeActive);

        var eventsBefore = _engine.Snapshot(_clock.Now()).Events.Count;
        await TapAsync("settings-notifications");

        var saved = Settings();
        Assert.True(saved.NotificationsEnabled);
        Assert.True(saved.StrictMode);
        Assert.True(saved.StrictModeActive);
        Assert.True(saved.MinimizeToTray);
        Assert.True(desktop.CloseToTray);
        Assert.Equal(eventsBefore + 1, _engine.Snapshot(_clock.Now()).Events.Count);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.True(h.Toggle("settings-notifications").IsChecked);
        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.True(tray.IsChecked);
        Assert.False(tray.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task IfSystemRefusedTrayEnablingNotificationsDoesNotEnableStrict()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                NotificationsEnabled = false,
                StrictMode = true,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = new FakeDesktopPreferences(accepts: false);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");
        await TapAsync("settings-notifications");

        var saved = Settings();
        Assert.False(saved.NotificationsEnabled);
        Assert.True(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.False(h.Toggle("settings-notifications").IsChecked ?? false);
        Assert.True(h.IsVisible("settings-desktop-error"));
    }

    [AvaloniaFact]
    public async Task ImportActiveStrictWithoutTrayDisablesStrict()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with { StrictMode = true },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = new FakeDesktopPreferences(accepts: false);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.False(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.True(saved.NotificationsEnabled);
        Assert.True(h.IsVisible("settings-desktop-error"));
        Assert.False(h.Toggle("settings-strict-mode").IsChecked ?? false);
    }

    [AvaloniaFact]
    public async Task LinuxWithoutTrayHostStrictInactiveAndExplained()
    {
        var desktop = LinuxDesktop(trayAvailable: false);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        var strict = h.Toggle("settings-strict-mode");
        Assert.False(strict.IsEffectivelyEnabled);
        Assert.False(strict.IsChecked ?? false);
        Assert.True(h.HasText(LinuxStrictNoTraySubtitle));
        Assert.False(h.HasTextContaining("15 секунд"));
        Assert.False(h.HasTextContaining("Wayland"));
    }

    [AvaloniaFact]
    public async Task LinuxWithTrayHostStrictActiveAndWarnsWayland()
    {
        var desktop = LinuxDesktop(trayAvailable: true);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        var strict = h.Toggle("settings-strict-mode");
        Assert.True(strict.IsEffectivelyEnabled);
        Assert.False(strict.IsChecked ?? false);
        Assert.True(h.HasText(LinuxStrictSubtitle));
        Assert.True(h.HasTextContaining("Wayland"));
    }

    [AvaloniaFact]
    public async Task LinuxEnablingStrictEnablesNotificationsAndTray()
    {
        _engine = new WorkDayEngine(
            settings: RhythmSettings.Defaults with { NotificationsEnabled = false });
        var desktop = LinuxDesktop(trayAvailable: true);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        var eventsBefore = _engine.Snapshot(_clock.Now()).Events.Count;
        await TapAsync("settings-strict-mode");

        var saved = Settings();
        Assert.True(saved.StrictMode);
        Assert.True(saved.NotificationsEnabled);
        Assert.True(saved.MinimizeToTray);
        Assert.True(saved.StrictModeActive);
        Assert.True(desktop.CloseToTray);
        Assert.Equal(eventsBefore + 1, _engine.Snapshot(_clock.Now()).Events.Count);
        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.True(tray.IsChecked);
        Assert.False(tray.IsEffectivelyEnabled);
        Assert.False(h.IsVisible("settings-desktop-error"));
    }

    [AvaloniaFact]
    public async Task LinuxTrayRefusalEnablingStrictNamesStatusNotifierItem()
    {
        var desktop = LinuxDesktop(trayAvailable: true, accepts: false);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-strict-mode");

        Assert.False(Settings().StrictMode);
        Assert.True(Settings().NotificationsEnabled);
        Assert.False(h.Toggle("settings-strict-mode").IsChecked ?? false);
        var error = h.ControlText("settings-desktop-error");
        Assert.Contains("StatusNotifierItem", error);
        Assert.Contains("недоступен", error);
        Assert.Contains("строгий режим не включён", error);
        Assert.False(h.HasTextContaining("не разрешила свернуть"));
        Assert.False(h.IsVisible("settings-desktop-notice"));
    }

    [AvaloniaFact]
    public async Task LinuxWithoutTrayHostTrayInactiveAndExplainedAutostartAvailable()
    {
        var desktop = LinuxDesktop(trayAvailable: false);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.False(tray.IsEffectivelyEnabled);
        Assert.False(tray.IsChecked ?? false);
        Assert.True(h.HasTextContaining("StatusNotifierItem"));
        Assert.True(h.HasTextContaining("AppIndicator"));
        Assert.True(h.HasTextContaining("GNOME"));
        Assert.False(h.HasTextContaining("панели задач"));
        Assert.False(h.HasTextContaining("Показать скрытые значки"));
        Assert.False(h.Toggle("settings-strict-mode").IsEffectivelyEnabled);

        var autostart = h.Toggle("settings-launch-at-startup");
        Assert.True(autostart.IsEffectivelyEnabled);
        Assert.True(h.HasText(LinuxAutostartWithoutStrict));
        Assert.False(h.HasTextContaining("строгий режим"));
        Assert.False(h.HasTextContaining("Windows"));

        await TapAsync("settings-launch-at-startup");
        Assert.True(desktop.LaunchAtStartup);
        Assert.True(Settings().LaunchAtStartup);
    }

    [AvaloniaFact]
    public async Task LinuxWithTrayHostTrayAvailableLabelsWithoutWindows()
    {
        var desktop = LinuxDesktop(trayAvailable: true);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.True(tray.IsEffectivelyEnabled);
        Assert.True(h.HasTextContaining("области уведомлений"));
        Assert.False(h.HasTextContaining("панели задач"));
        Assert.False(h.HasTextContaining("Показать скрытые значки"));
        Assert.True(h.HasText(LinuxAutostartWithStrict));
        Assert.False(h.HasTextContaining("Windows"));
        Assert.True(h.Toggle("settings-strict-mode").IsEffectivelyEnabled);
        Assert.True(h.HasText(LinuxStrictSubtitle));

        await TapAsync("settings-minimize-to-tray");
        Assert.True(desktop.CloseToTray);
        Assert.True(Settings().MinimizeToTray);
    }

    [AvaloniaFact]
    public async Task LinuxEnablingNotificationsWithStoredStrictEnablesTray()
    {
        _engine = new WorkDayEngine(
            settings: RhythmSettings.Defaults with
            {
                NotificationsEnabled = false,
                StrictMode = true,
            });
        var desktop = LinuxDesktop(trayAvailable: true);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-notifications");

        var saved = Settings();
        Assert.True(saved.NotificationsEnabled);
        Assert.True(saved.StrictMode);
        Assert.True(saved.StrictModeActive);
        Assert.True(saved.MinimizeToTray);
        Assert.True(desktop.CloseToTray);
        Assert.False(h.IsVisible("settings-desktop-error"));
    }

    [AvaloniaFact]
    public async Task LinuxTrayRefusalEnablingNotificationsNamesStatusNotifierItem()
    {
        _engine = new WorkDayEngine(
            settings: RhythmSettings.Defaults with
            {
                NotificationsEnabled = false,
                StrictMode = true,
            });
        var desktop = LinuxDesktop(trayAvailable: true, accepts: false);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-notifications");

        var saved = Settings();
        Assert.False(saved.NotificationsEnabled);
        Assert.True(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.False(h.Toggle("settings-notifications").IsChecked ?? false);
        var error = h.ControlText("settings-desktop-error");
        Assert.Contains("StatusNotifierItem", error);
        Assert.Contains("напоминания не включены", error);
        Assert.Contains("строгий режим не действует", error);
    }

    [AvaloniaFact]
    public async Task LinuxImportStrictWithHostKeepsModeAndEnablesTrayMinimize()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                StrictMode = true,
                MinimizeToTray = false,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = LinuxDesktop(trayAvailable: true);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.True(saved.StrictMode);
        Assert.True(saved.StrictModeActive);
        Assert.True(saved.MinimizeToTray);
        Assert.True(desktop.CloseToTray);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.False(h.IsVisible("settings-desktop-notice"));
        var strict = h.Toggle("settings-strict-mode");
        Assert.True(strict.IsChecked);
        Assert.True(strict.IsEffectivelyEnabled);
        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.True(tray.IsChecked);
        Assert.False(tray.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task LinuxImportStrictWithNotificationsOffKeepsInactiveMode()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                StrictMode = true,
                NotificationsEnabled = false,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = LinuxDesktop(trayAvailable: true);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.True(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.False(saved.NotificationsEnabled);
        Assert.Null(desktop.CloseToTray);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.False(h.IsVisible("settings-desktop-notice"));
        Assert.True(h.Toggle("settings-strict-mode").IsChecked);
    }

    [AvaloniaFact]
    public async Task LinuxImportStrictWithoutTrayHostDisablesAndExplains()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with { StrictMode = true },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = LinuxDesktop(trayAvailable: false);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.False(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.Null(desktop.CloseToTray);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.True(h.IsVisible("settings-desktop-notice"));
        var notice = h.ControlText("settings-desktop-notice");
        Assert.Contains("Строгий режим недоступен", notice);
        Assert.Contains("StatusNotifierItem", notice);
        Assert.Contains("поэтому он выключен", notice);
        var strict = h.Toggle("settings-strict-mode");
        Assert.False(strict.IsChecked ?? false);
        Assert.False(strict.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task LinuxImportStrictWithTrayRefusalDisablesAndShowsLinuxError()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with { StrictMode = true },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = LinuxDesktop(trayAvailable: true, accepts: false);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.False(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        var error = h.ControlText("settings-desktop-error");
        Assert.Contains("StatusNotifierItem", error);
        Assert.Contains("строгий режим выключен после импорта", error);
        Assert.False(h.IsVisible("settings-desktop-notice"));
    }

    [AvaloniaFact]
    public async Task LinuxImportMinimizeWithoutTrayHostDisablesAndExplains()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                MinimizeToTray = true,
                LaunchAtStartup = true,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = LinuxDesktop(trayAvailable: false);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.False(saved.MinimizeToTray);
        Assert.True(saved.LaunchAtStartup);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.True(h.IsVisible("settings-desktop-notice"));
        var notice = h.ControlText("settings-desktop-notice");
        Assert.Contains("StatusNotifierItem", notice);
        Assert.Contains("сворачивание в трей", notice);
        Assert.Contains("поэтому сворачивание в трей выключено", notice);
        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.False(tray.IsChecked ?? false);
        Assert.False(tray.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task LinuxImportStrictAndMinimizeWithoutTrayDisablesBothAndExplains()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                StrictMode = true,
                MinimizeToTray = true,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = LinuxDesktop(trayAvailable: false);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.False(saved.StrictMode);
        Assert.False(saved.MinimizeToTray);
        Assert.True(saved.NotificationsEnabled);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.True(h.IsVisible("settings-desktop-notice"));
        var notice = h.ControlText("settings-desktop-notice");
        Assert.Contains("Строгий режим недоступен", notice);
        Assert.Contains("StatusNotifierItem", notice);
        Assert.Contains("сворачивание в трей", notice);
    }

    [AvaloniaFact]
    public async Task ImportStrictOnDesktopWithoutSupportDisablesWithoutLinuxExplanation()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with { StrictMode = true },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = new FakeDesktopPreferences(platform: PlatformKind.Other, trayAvailable: true);
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.False(saved.StrictMode);
        Assert.False(saved.StrictModeActive);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.True(h.IsVisible("settings-desktop-notice"));
        var notice = h.ControlText("settings-desktop-notice");
        Assert.Contains("Строгий режим на этой платформе пока недоступен", notice);
        Assert.DoesNotContain("На Linux", notice);
        Assert.DoesNotContain("StatusNotifierItem", notice);
        var strict = h.Toggle("settings-strict-mode");
        Assert.False(strict.IsChecked ?? false);
        Assert.False(strict.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public async Task DesktopWithoutStrictSupportNotCalledLinuxWithoutHostFlag()
    {
        var desktop = new FakeDesktopPreferences(platform: PlatformKind.Other, trayAvailable: false);
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        Assert.True(h.HasText("Строгий режим на этой платформе пока недоступен"));
        Assert.False(h.HasTextContaining("На Linux"));
        Assert.False(h.HasTextContaining("StatusNotifierItem"));
        Assert.True(h.HasText(
            "Приложение стартует автоматически при входе в систему. " +
            "Без автозапуска после перезагрузки оно не запустится, " +
            "пока его не откроют вручную"));
    }

    [AvaloniaFact]
    public async Task WindowsLabelsAndSwitchActivityPreserved()
    {
        var desktop = new FakeDesktopPreferences();
        using var h = await PumpAppAsync(desktopPreferences: desktop);
        await OpenSettingsAsync();

        Assert.True(h.Toggle("settings-strict-mode").IsEffectivelyEnabled);
        Assert.True(h.HasText(
            "Через 15 секунд предложенный отдых начнётся сам: " +
            "приложение выйдет на передний план и удержит внимание " +
            "на отдыхе в пределах возможностей системы"));
        Assert.True(h.Toggle("settings-minimize-to-tray").IsEffectivelyEnabled);
        Assert.True(h.HasText(
            "Выключено: крестик закрывает приложение. " +
            "Включено: свёрнутое или закрытое окно " +
            "прячется в трей, ритм и напоминания " +
            "продолжаются, а значок живёт в области " +
            "уведомлений — если его не видно, откройте " +
            "«Показать скрытые значки» на панели задач"));
        Assert.True(h.HasText(
            "Приложение стартует автоматически при входе в Windows. " +
            "Без автозапуска после перезагрузки строгий режим не " +
            "работает, пока приложение не запустят вручную"));
        Assert.False(h.HasTextContaining("На Linux"));
        Assert.False(h.HasTextContaining("StatusNotifierItem"));

        await TapAsync("settings-strict-mode");

        var saved = Settings();
        Assert.True(saved.StrictMode);
        Assert.True(saved.NotificationsEnabled);
        Assert.True(saved.MinimizeToTray);
        Assert.True(desktop.CloseToTray);
        var lockedTray = h.Toggle("settings-minimize-to-tray");
        Assert.True(lockedTray.IsChecked);
        Assert.False(lockedTray.IsEffectivelyEnabled);
        Assert.True(h.HasTextContaining("нужен запущенный процесс"));
    }

    [AvaloniaFact]
    public async Task ImportStrictOnNotificationsOffDoesNotBreakScreen()
    {
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                NotificationsEnabled = false,
                StrictMode = true,
            },
            journal: Array.Empty<WorkDayEvent>());
        var gateway = new FakeFileGateway(picked: imported.ToJsonString());
        var desktop = new FakeDesktopPreferences();
        using var h = await PumpAppAsync(fileGateway: gateway, desktopPreferences: desktop);
        await OpenSettingsAsync();

        await TapAsync("settings-import");
        await TapAsync("import-confirm");

        var saved = Settings();
        Assert.True(saved.StrictMode);
        Assert.False(saved.NotificationsEnabled);
        Assert.False(saved.StrictModeActive);
        Assert.Null(desktop.CloseToTray);
        Assert.False(h.IsVisible("settings-desktop-error"));
        Assert.NotNull(_shell.Settings);
        Assert.False(h.Toggle("settings-notifications").IsChecked ?? false);
        Assert.True(h.Toggle("settings-strict-mode").IsChecked);
        var tray = h.Toggle("settings-minimize-to-tray");
        Assert.False(tray.IsChecked ?? false);
        Assert.True(tray.IsEffectivelyEnabled);
    }
}
