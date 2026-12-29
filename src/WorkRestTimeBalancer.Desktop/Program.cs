using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using AppApplication = WorkRestTimeBalancer.App.SharedApp;
using Avalonia.Threading;
using WorkRestTimeBalancer.App;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Storage;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.Timing;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.App.Window;
using WorkRestTimeBalancer.Desktop.Platform;

namespace WorkRestTimeBalancer.Desktop;

/// <summary>
/// Ручная сборка зависимостей (без DI-контейнера). Платформенные адаптеры —
/// заглушки до тикета 04; каждый заменяется в одном месте этого файла.
/// </summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var platform = DetectPlatform();
        PlatformContext.Kind = platform;
        var services = CreateServicesAsync(platform).GetAwaiter().GetResult();
        AppApplication.DesktopLifetimeHandler = lifetime => StartDesktop(services, lifetime);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<AppApplication>()
            .UsePlatformDetect()
            .UseWaylandWithFallback()
            .WithInterFont()
            .LogToTrace();

    private static PlatformKind DetectPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return PlatformKind.Windows;
        }

        return OperatingSystem.IsLinux() ? PlatformKind.Linux : PlatformKind.Other;
    }

    private static async Task<DesktopServices> CreateServicesAsync(PlatformKind platform)
    {
        var appDataDirectory = ResolveAppDataDirectory();

        // 1. Журнал диагностики читается до восстановления рабочего дня.
        var diagnostics = new DiagnosticsLog(new JsonFileDiagnosticsStore(appDataDirectory));
        await diagnostics.LoadAsync().ConfigureAwait(false);
        diagnostics.Record("приложение запущено");

        var timers = new AvaloniaTimerFactory();
        var windowPort = new DesktopWindowPort();
        var windowActivator = new DesktopWindowActivator(
            platform,
            windowPort,
            message => diagnostics.Record(message));

        // 2. Напоминания инициализируются до восстановления рабочего дня.
        //    На Linux — таймеры в процессе поверх заглушки плагина (D-Bus
        //    подключается в тикете 04); на Windows/Android — заглушка платформы.
        IRestNotificationPlatform notificationPlatform = platform == PlatformKind.Linux
            ? new LinuxRestNotificationPlatform(
                plugin: new StubLinuxNotificationPlugin(),
                timerFactory: timers,
                log: message => diagnostics.Record(message))
            : new UnavailableRestNotificationPlatform();
        var notifications = new RestNotifications(
            platform: notificationPlatform,
            diagnostics: diagnostics,
            log: message => diagnostics.Record(message));
        await notifications.InitializeAsync().ConfigureAwait(false);

        // 3. Восстановление рабочего дня из JSON-файла каталога данных.
        var session = await WorkDaySession
            .RestoreAsync(
                new JsonFileDocumentStore(appDataDirectory),
                reminders: notifications)
            .ConfigureAwait(false);

        var clock = new MonotonicClock();

        // 4. Трей и поведение окна. Трей-заглушка честно отказывает при
        //    подъёме, пока нет настоящего адаптера Avalonia TrayIcon; на Linux
        //    дополнительно проверяется хост StatusNotifierItem (тикет 04).
        var desktop = new DesktopShell(
            session.Engine,
            clock,
            autostart: AutostartFactory.DefaultAutostart(platform),
            platform: platform,
            trayHostProbe: new UnavailableTrayHostProbe(),
            tray: new NullTrayPort { FailOnStartup = true },
            saveSession: session.SaveAsync,
            window: windowPort,
            windowActivator: windowActivator,
            log: message => diagnostics.Record(message));
        await desktop.StartAsync().ConfigureAwait(false);

        return new DesktopServices(
            Platform: platform,
            Timers: timers,
            Diagnostics: diagnostics,
            Notifications: notifications,
            Session: session,
            Clock: clock,
            Desktop: desktop,
            WindowPort: windowPort,
            WindowActivator: windowActivator,
            Clipboard: new AvaloniaClipboard());
    }

    private static string ResolveAppDataDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        }

        if (string.IsNullOrWhiteSpace(root))
        {
            var home = Environment.GetEnvironmentVariable("HOME");
            if (!string.IsNullOrWhiteSpace(home))
            {
                root = Path.Combine(home, ".config");
            }
        }

        if (string.IsNullOrWhiteSpace(root))
        {
            root = AppContext.BaseDirectory;
        }

        return Path.Combine(root, "WorkRestTimeBalancer");
    }

    /// <summary>Создание окна и оболочки после инициализации Avalonia.</summary>
    internal static void StartDesktop(
        DesktopServices services,
        IClassicDesktopStyleApplicationLifetime lifetime)
    {
        var shell = new ShellViewModel(
            services.Session,
            clock: services.Clock,
            timers: services.Timers,
            fileGateway: new NoopDocumentFileGateway(),
            notifications: services.Notifications,
            desktop: services.Desktop,
            diagnosticsLog: services.Diagnostics,
            platform: services.Platform,
            windowActivator: services.WindowActivator,
            clipboard: services.Clipboard,
            log: message => services.Diagnostics.Record(message));

        var window = new MainWindow(shell);
        services.WindowPort.Attach(window);
        services.Clipboard.Attach(window);
        services.Desktop.OnExitRequested = () => _ = ExitAsync(services, shell, lifetime);
        lifetime.MainWindow = window;
    }

    private static async Task ExitAsync(
        DesktopServices services,
        ShellViewModel shell,
        IClassicDesktopStyleApplicationLifetime lifetime)
    {
        await services.Notifications.CancelAllAsync().ConfigureAwait(false);
        await services.Session.SaveAsync().ConfigureAwait(false);
        await services.Desktop.DisposeAsync().ConfigureAwait(false);
        Dispatcher.UIThread.Post(() =>
        {
            shell.Dispose();
            lifetime.Shutdown();
        });
    }
}

public sealed record DesktopServices(
    PlatformKind Platform,
    IAppTimerFactory Timers,
    DiagnosticsLog Diagnostics,
    RestNotifications Notifications,
    WorkDaySession Session,
    IClock Clock,
    DesktopShell Desktop,
    DesktopWindowPort WindowPort,
    IWindowActivator WindowActivator,
    AvaloniaClipboard Clipboard);
