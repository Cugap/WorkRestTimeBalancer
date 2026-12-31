using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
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
using AppApplication = WorkRestTimeBalancer.App.SharedApp;

namespace WorkRestTimeBalancer.Desktop;

/// <summary>
/// Ручная сборка зависимостей (без DI-контейнера) в порядке <c>main.dart</c>:
/// диагностика, напоминания, восстановление дня, часы, оболочка трея/окна,
/// затем окно и <see cref="ShellViewModel"/> с настоящими платформенными адаптерами.
/// </summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var platform = DetectPlatform();
        PlatformContext.Kind = platform;
        if (platform == PlatformKind.Windows)
        {
            WindowsRestNotificationPlatform.InitializeComApartment();
        }

        // Второй экземпляр (в том числе запуск кликом по toast) не создаёт
        // второе окно: передаёт команду первому через именованный канал и выходит 0.
        using var singleInstance = SingleInstance.TryAcquire();
        if (singleInstance is null)
        {
            SingleInstance.SignalExisting(
                pipeName: SingleInstance.DefaultPipeName,
                command: ActivationCommand.FromArgs(args));
            return 0;
        }

        var services = CreateServicesAsync(platform, args).GetAwaiter().GetResult();
        services.SingleInstance = singleInstance;
        if (platform == PlatformKind.Windows)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                WindowsRestNotificationPlatform.ClearAppNotifications(services.Diagnostics.Record);
        }

        AppApplication.DesktopLifetimeHandler = lifetime => StartDesktop(services, lifetime);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<AppApplication>().UsePlatformDetect();
        if (OperatingSystem.IsLinux())
        {
            builder = builder.UseWaylandWithFallback();
        }

        return builder.WithInterFont().LogToTrace();
    }

    private static PlatformKind DetectPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return PlatformKind.Windows;
        }

        if (OperatingSystem.IsMacOS())
        {
            return PlatformKind.MacOS;
        }

        return OperatingSystem.IsLinux() ? PlatformKind.Linux : PlatformKind.Other;
    }

    private static async Task<DesktopServices> CreateServicesAsync(PlatformKind platform, string[] args)
    {
        var appDataDirectory = ResolveAppDataDirectory();

        // 1. Журнал диагностики читается до восстановления рабочего дня.
        var diagnostics = new DiagnosticsLog(new JsonFileDiagnosticsStore(appDataDirectory));
        await diagnostics.LoadAsync().ConfigureAwait(false);
        diagnostics.Record("приложение запущено");

        var timers = new AvaloniaTimerFactory();
        var windowPort = new DesktopWindowPort(platform, diagnostics.Record);
        var windowActivator = new DesktopWindowActivator(
            platform,
            windowPort,
            diagnostics.Record);

        // 2. Напоминания инициализируются до восстановления рабочего дня.
        IRestNotificationPlatform notificationPlatform = platform switch
        {
            PlatformKind.Linux => new InProcessRestNotificationPlatform(
                plugin: new LinuxNotificationPlugin(
                    log: diagnostics.Record,
                    dispatch: action => Dispatcher.UIThread.Post(action)),
                timerFactory: timers,
                log: diagnostics.Record),
            PlatformKind.Windows => new WindowsRestNotificationPlatform(
                log: diagnostics.Record,
                launchArgs: args),
            PlatformKind.MacOS => new InProcessRestNotificationPlatform(
                plugin: new MacOsascriptNotificationPlugin(log: diagnostics.Record),
                timerFactory: timers,
                log: diagnostics.Record),
            _ => new UnavailableRestNotificationPlatform(),
        };
        var notifications = new RestNotifications(
            platform: notificationPlatform,
            diagnostics: diagnostics,
            log: diagnostics.Record);
        await notifications.InitializeAsync().ConfigureAwait(false);

        // 3. Восстановление рабочего дня из JSON-файла каталога данных.
        var session = await WorkDaySession
            .RestoreAsync(
                new JsonFileDocumentStore(appDataDirectory),
                reminders: notifications)
            .ConfigureAwait(false);

        var clock = new MonotonicClock();

        // 4. Трей, проверка хоста StatusNotifierItem и автозапуск.
        IAutostartPort autostart = platform switch
        {
            PlatformKind.Linux => new XdgAutostart(log: diagnostics.Record),
            PlatformKind.Windows => WindowsRegistryAutostart.Create(diagnostics.Record),
            PlatformKind.MacOS => new MacLoginItemAutostart(log: diagnostics.Record),
            _ => AutostartFactory.DefaultAutostart(platform),
        };
        // macOS не проверяет D-Bus-хост трея (как Windows): трей поднимается сразу.
        ITrayHostProbe trayHostProbe = platform == PlatformKind.Linux
            ? new TrayHostProbe(log: diagnostics.Record)
            : new UnavailableTrayHostProbe();
        var desktop = new DesktopShell(
            session.Engine,
            clock,
            autostart: autostart,
            platform: platform,
            trayHostProbe: trayHostProbe,
            tray: new TrayIconPort(),
            saveSession: session.SaveAsync,
            window: windowPort,
            windowActivator: windowActivator,
            log: diagnostics.Record);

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
        TopLevel? topLevelRef = null;
        var fileGateway = StorageProviderDocumentFileGateway.ForTopLevel(
            () => topLevelRef,
            services.Diagnostics.Record);
        var shell = new ShellViewModel(
            services.Session,
            clock: services.Clock,
            timers: services.Timers,
            fileGateway: fileGateway,
            notifications: services.Notifications,
            desktop: services.Desktop,
            diagnosticsLog: services.Diagnostics,
            platform: services.Platform,
            windowActivator: services.WindowActivator,
            clipboard: services.Clipboard,
            log: services.Diagnostics.Record);

        // На macOS закрытие окна крестиком не завершает приложение: его держат
        // Dock и значок в строке меню, выход — Cmd+Q или «Выход» в трее.
        if (services.Platform == PlatformKind.MacOS)
        {
            lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        var window = new MainWindow(shell);
        topLevelRef = window;
        lifetime.MainWindow = window;
        window.Show();
        services.WindowPort.Attach(window);
        services.Clipboard.Attach(window);
        services.WindowPort.OnAppHidden = () => _ = shell.OnAppHiddenAsync();
        services.WindowPort.OnAppPaused = () => _ = shell.OnAppPausedAsync();
        services.WindowPort.OnAppResumed = () => _ = shell.OnAppResumedAsync();
        services.WindowPort.OnNormalClose = () => OnNormalClose(services);

        services.Desktop.OnExitRequested = () => _ = ExitAsync(services, shell, lifetime);

        // Нативное меню приложения только на macOS: «Выход» (Cmd+Q) идёт тем же
        // путём, что «Выход» в трее.
        MacApplicationMenu.Install(
            services.Platform,
            () => services.Desktop.OnExitRequested?.Invoke());

        if (services.Platform == PlatformKind.Windows)
        {
            lifetime.Exit += (_, _) =>
                WindowsRestNotificationPlatform.ClearAppNotifications(services.Diagnostics.Record);
        }

        _ = InitializeDesktopAsync(services, shell);
    }

    private static async Task InitializeDesktopAsync(DesktopServices services, ShellViewModel shell)
    {
        try
        {
            await services.Desktop.StartAsync().ConfigureAwait(true);
            shell.OnDesktopStarted();
        }
        catch (Exception error)
        {
            services.Diagnostics.Record($"desktop: start failed: {error}");
        }

        var singleInstance = services.SingleInstance;
        if (singleInstance is not null)
        {
            singleInstance.SetCommandHandler(command =>
                Dispatcher.UIThread.Post(() => _ = HandleActivationCommandAsync(services, shell, command)));
        }
    }

    private static async Task HandleActivationCommandAsync(
        DesktopServices services,
        ShellViewModel shell,
        string command)
    {
        var activation = ActivationCommand.Parse(command);
        if (!activation.Show)
        {
            return;
        }

        try
        {
            await services.WindowPort.ShowWindowAsync().ConfigureAwait(true);
            await services.Desktop.MarkUserOpenedAsync().ConfigureAwait(true);
            shell.OpenRestScreen(userInitiated: true);
        }
        catch (Exception error)
        {
            services.Diagnostics.Record($"desktop: activation failed: {error}");
        }
    }

    private static void OnNormalClose(DesktopServices services)
    {
        try
        {
            services.Notifications.CancelAllAsync().GetAwaiter().GetResult();
        }
        catch (Exception error)
        {
            services.Diagnostics.Record($"desktop: cannot cancel reminders on close: {error}");
        }

        try
        {
            services.Session.SaveAsync().GetAwaiter().GetResult();
        }
        catch (Exception error)
        {
            services.Diagnostics.Record($"desktop: cannot save on close: {error}");
        }

        if (services.Platform == PlatformKind.Windows)
        {
            WindowsRestNotificationPlatform.ClearAppNotifications(services.Diagnostics.Record);
        }
    }

    private static async Task ExitAsync(
        DesktopServices services,
        ShellViewModel shell,
        IClassicDesktopStyleApplicationLifetime lifetime)
    {
        if (Interlocked.Exchange(ref services.ExitStarted, 1) != 0)
        {
            return;
        }

        try
        {
            await services.Notifications.CancelAllAsync().ConfigureAwait(false);
            await services.Session.SaveAsync().ConfigureAwait(false);
            await services.Desktop.DisposeAsync().ConfigureAwait(false);
            if (services.Platform == PlatformKind.Windows)
            {
                WindowsRestNotificationPlatform.ClearAppNotifications(services.Diagnostics.Record);
            }
        }
        catch (Exception error)
        {
            services.Diagnostics.Record($"desktop: exit cleanup failed: {error}");
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            services.WindowPort.PrepareForExit();
            shell.Dispose();
            services.WindowPort.Dispose();
            lifetime.Shutdown();
        });
    }
}

public sealed class DesktopServices
{
    public DesktopServices(
        PlatformKind Platform,
        IAppTimerFactory Timers,
        DiagnosticsLog Diagnostics,
        RestNotifications Notifications,
        WorkDaySession Session,
        IClock Clock,
        DesktopShell Desktop,
        DesktopWindowPort WindowPort,
        IWindowActivator WindowActivator,
        AvaloniaClipboard Clipboard)
    {
        this.Platform = Platform;
        this.Timers = Timers;
        this.Diagnostics = Diagnostics;
        this.Notifications = Notifications;
        this.Session = Session;
        this.Clock = Clock;
        this.Desktop = Desktop;
        this.WindowPort = WindowPort;
        this.WindowActivator = WindowActivator;
        this.Clipboard = Clipboard;
    }

    public PlatformKind Platform { get; }

    public IAppTimerFactory Timers { get; }

    public DiagnosticsLog Diagnostics { get; }

    public RestNotifications Notifications { get; }

    public WorkDaySession Session { get; }

    public IClock Clock { get; }

    public DesktopShell Desktop { get; }

    public DesktopWindowPort WindowPort { get; }

    public IWindowActivator WindowActivator { get; }

    public AvaloniaClipboard Clipboard { get; }

    public SingleInstance? SingleInstance { get; set; }

    public int ExitStarted;
}
