using Android.App;
using Android.Content;
using AndroidX.Core.Content;
using Avalonia.Controls;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Storage;
using WorkRestTimeBalancer.App.Strict;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.Timing;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.App.Window;

namespace WorkRestTimeBalancer.Android;

/// <summary>
/// Ручная сборка зависимостей Android-головы в порядке <c>main.dart</c>:
/// диагностика, напоминания, восстановление дня в приватном каталоге,
/// часы, оболочка, экраны и Android-порты удержания экрана и сервиса.
/// </summary>
public static class AndroidComposition
{
    private static readonly object Gate = new();
    private static bool _initialized;

    public static AndroidRestNotificationPlatform? NotificationPlatform { get; private set; }

    public static RestNotifications? Notifications { get; private set; }

    public static WorkDaySession? Session { get; private set; }

    public static DiagnosticsLog? Diagnostics { get; private set; }

    public static ShellViewModel? Shell { get; private set; }

    public static AvaloniaClipboard? Clipboard { get; private set; }

    public static ScheduledReminderPlanStore? PlanStore { get; private set; }

    public static Control? MainView { get; private set; }

    public static bool IsInitialized
    {
        get
        {
            lock (Gate)
            {
                return _initialized;
            }
        }
    }

    public static void Initialize(Activity activity, Intent? launchIntent)
    {
        lock (Gate)
        {
            if (_initialized)
            {
                return;
            }

            PlatformContext.Kind = PlatformKind.Android;
            var filesDir = activity.FilesDir?.AbsolutePath ??
                throw new InvalidOperationException("Android FilesDir is unavailable");

            var diagnostics = new DiagnosticsLog(new JsonFileDiagnosticsStore(filesDir));
            diagnostics.LoadAsync().GetAwaiter().GetResult();
            diagnostics.Record("приложение запущено");

            void Log(string message)
            {
                AndroidLog.Write(message);
                diagnostics.Record(message);
            }

            var planStore = new ScheduledReminderPlanStore(filesDir);
            var notificationPlatform = new AndroidRestNotificationPlatform(
                activity.ApplicationContext ?? activity,
                planStore,
                () => MainActivity.Instance,
                log: Log);
            notificationPlatform.RecordLaunchIntent(launchIntent);

            var notifications = new RestNotifications(
                platform: notificationPlatform,
                diagnostics: diagnostics,
                log: Log);
            notifications.InitializeAsync().GetAwaiter().GetResult();

            var session = WorkDaySession
                .RestoreAsync(new JsonFileDocumentStore(filesDir), reminders: notifications)
                .GetAwaiter()
                .GetResult();

            // Дальше — только UI-поток: таймеры Avalonia и ShellViewModel.
            var timers = new AvaloniaTimerFactory();
            var clock = new MonotonicClock();
            var keepScreenOn = new AndroidKeepScreenOnPort();
            var strictBackground = new AndroidStrictBackgroundPort(activity, Log);
            var clipboard = new AvaloniaClipboard();
            clipboard.AttachProvider(() => TopLevel.GetTopLevel(MainView));
            var fileGateway = StorageProviderDocumentFileGateway.ForTopLevel(
                () => TopLevel.GetTopLevel(MainView),
                Log);

            var shell = new ShellViewModel(
                session,
                clock: clock,
                timers: timers,
                fileGateway: fileGateway,
                notifications: notifications,
                reminderStatus: notifications,
                desktop: null,
                desktopPreferences: null,
                strictHold: null,
                trayMenu: null,
                keepScreenOn: keepScreenOn,
                strictBackground: strictBackground,
                diagnosticsLog: diagnostics,
                platform: PlatformKind.Android,
                windowActivator: new NoopWindowActivator(),
                clipboard: clipboard,
                log: Log);

            PlanStore = planStore;
            NotificationPlatform = notificationPlatform;
            Notifications = notifications;
            Session = session;
            Diagnostics = diagnostics;
            Shell = shell;
            Clipboard = clipboard;
            _initialized = true;
            if (MainView is not null)
            {
                MainView.DataContext = shell;
            }
        }
    }

    public static void AttachMainView(Control view)
    {
        MainView = view;
        var shell = Shell;
        if (shell is not null)
        {
            view.DataContext = shell;
        }
    }

    public static void HandleNotificationIntent(Intent? intent)
    {
        if (intent is null)
        {
            return;
        }

        var payload = intent.GetStringExtra(AndroidNotificationRules.ExtraPayload);
        if (!AndroidNotificationRules.IsOfferPayload(payload))
        {
            return;
        }

        var shell = Shell;
        if (shell is null)
        {
            return;
        }

        AndroidLog.Write("notification clicked: opening rest screen");
        shell.OpenRestScreen(userInitiated: true);
    }

    public static void HandlePermissionResult(int requestCode, global::Android.Content.PM.Permission[]? grantResults)
    {
        NotificationPlatform?.HandlePermissionResult(requestCode, grantResults);
    }

    public static void NotifyResumed()
    {
        var shell = Shell;
        if (shell is not null)
        {
            _ = shell.OnAppResumedAsync();
        }
    }

    public static void NotifyPaused()
    {
        var shell = Shell;
        if (shell is not null)
        {
            _ = shell.OnAppPausedAsync();
        }
    }

    public static void NotifyHidden()
    {
        var shell = Shell;
        if (shell is not null)
        {
            _ = shell.OnAppHiddenAsync();
        }
    }
}
