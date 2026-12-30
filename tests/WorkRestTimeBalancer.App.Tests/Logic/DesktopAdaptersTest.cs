using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.Desktop.Platform;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class DesktopAdaptersTest : IDisposable
{
    private readonly string _tempDir;

    public DesktopAdaptersTest()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "wrb-adapter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void WindowsToastXmlHasLaunchShowAndEscapesText()
    {
        var xml = WindowsToastXml.Build("Пора <отдохнуть> & \"пойти\"", "Короткий отдых · 3 мин", silent: false);

        Assert.Contains("<toast launch=\"show\">", xml);
        Assert.Contains("Пора &lt;отдохнуть&gt; &amp; &quot;пойти&quot;", xml);
        Assert.Contains("<text>Короткий отдых · 3 мин</text>", xml);
        Assert.DoesNotContain("<audio", xml);
    }

    [Fact]
    public void WindowsToastXmlAddsSilentAudioOnlyWhenSilent()
    {
        var xml = WindowsToastXml.Build("Заголовок", "Тело", silent: true);

        Assert.Contains("<audio silent=\"true\"/>", xml);
        Assert.False(WindowsToastXml.IsSilent(null));
        Assert.False(WindowsToastXml.IsSilent(new WindowsNotificationDetails()));
        Assert.True(WindowsToastXml.IsSilent(WindowsNotificationDetails.Silent()));
    }

    [Fact]
    public void WindowsScheduledCancellationKeepsKeepIdAndDueWindow()
    {
        var now = new DateTime(2026, 3, 4, 9, 25, 0);
        var scheduled = new Dictionary<int, DateTime>
        {
            [10] = now,
            [11] = now.AddMilliseconds(500),
            [12] = now.AddMinutes(1),
            [13] = now.AddMinutes(5),
        };

        var cancel = WindowsToastRules.ScheduledIdsToCancel(
            scheduled,
            keepId: 13,
            keepDueAt: now.Add(WindowsToastRules.DueWindow));

        Assert.Equal([12], cancel);
        Assert.Equal(TimeSpan.FromSeconds(1), WindowsToastRules.DueWindow);
    }

    [Fact]
    public void WindowsToastTagAndIdFitWinRtLimits()
    {
        Assert.Equal("990001", WindowsToastRules.ToastTag(990001));
        var id = WindowsToastRules.ToastId(990001);
        Assert.Equal("rest-990001", id);
        Assert.True(id.Length <= 16);
        Assert.True(WindowsToastRules.ToastId(14392).Length <= 16);
        Assert.True(WindowsNotificationConstants.Group.Length <= 16);
        Assert.True(WindowsToastRules.ToastTag(14392).Length <= 16);
        Assert.Equal("Com.Cugap.WorkRestTimeBalancer", WindowsNotificationConstants.Aumid);
        Assert.Equal("WorkRestTimeBalancer.lnk", WindowsNotificationConstants.ShortcutName);
        Assert.Equal("d49b0314-ee7a-4626-bf79-97cdb8a991bb", WindowsNotificationConstants.HandlerGuid);
    }

    [Fact]
    public void NotificationLaunchArgsRecognizeToastShowAndOptionalReminder()
    {
        var plain = NotificationLaunchArgs.Parse([]);
        Assert.False(plain.LaunchedFromNotification);
        Assert.Null(plain.ReminderId);

        var show = NotificationLaunchArgs.Parse(["show"]);
        Assert.True(show.LaunchedFromNotification);
        Assert.Null(show.ReminderId);

        var withId = NotificationLaunchArgs.Parse(["show", "rest:offer:5650"]);
        Assert.True(withId.LaunchedFromNotification);
        Assert.Equal(5650, withId.ReminderId);

        var optionId = NotificationLaunchArgs.Parse(["--reminder", "42"]);
        Assert.Equal(42, optionId.ReminderId);
    }

    [Fact]
    public void ActivationCommandRoundTripsShowAndReminderId()
    {
        Assert.Equal("show", ActivationCommand.FromArgs([]));
        Assert.Equal("show", ActivationCommand.FromArgs(["show"]));
        Assert.Equal("show rest:offer:5650", ActivationCommand.FromArgs(["show", "rest:offer:5650"]));

        var plain = ActivationCommand.Parse("show");
        Assert.True(plain.Show);
        Assert.Null(plain.ReminderId);

        var withId = ActivationCommand.Parse("show rest:offer:5650");
        Assert.True(withId.Show);
        Assert.Equal(5650, withId.ReminderId);

        Assert.False(ActivationCommand.Parse("unknown").Show);
    }

    [Fact]
    public void LinuxNotificationHintsSuppressSoundOnlyWhenRequested()
    {
        var silent = LinuxNotificationHints.For(
            new RestNotificationDetails(Linux: new LinuxNotificationDetails { SuppressSound = true }));
        var audible = LinuxNotificationHints.For(
            new RestNotificationDetails(Linux: new LinuxNotificationDetails { SuppressSound = false }));

        var hint = Assert.Single(silent);
        Assert.Equal("suppress-sound", hint.Key);
        Assert.True(hint.Value);
        Assert.Empty(audible);
        Assert.Empty(LinuxNotificationHints.For(null));
    }

    [Fact]
    public async Task LinuxNotificationPluginWithoutSessionBusFailsGracefully()
    {
        var logs = new List<string>();
        var plugin = new LinuxNotificationPlugin(
            log: logs.Add,
            sessionAddress: () => null);

        var ready = await plugin.InitializeAsync(
            new NotificationInitializationSettings("Открыть"),
            () => { });
        await plugin.ShowAsync(1, "t", "b", null, null);
        await plugin.CancelAsync(1);
        await plugin.CancelAllAsync();

        Assert.False(ready);
        Assert.Contains(logs, message => message.Contains("rest reminders: initialize failed", StringComparison.Ordinal));
        Assert.Contains(logs, message => message.Contains("rest reminders: show failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TrayHostProbeWithoutSessionBusIsUnavailableAndLogged()
    {
        var logs = new List<string>();
        var probe = new TrayHostProbe(log: logs.Add, sessionAddress: () => null);

        Assert.False(await probe.ProbeAsync());
        Assert.Contains(logs, message => message.Contains("tray host check failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TrayHostProbeTimeoutCountsAsUnavailable()
    {
        var never = new TaskCompletionSource<bool>();

        var result = await TrayHostProbe.WithTimeoutAsync(
            () => never.Task,
            TimeSpan.FromMilliseconds(30));

        Assert.False(result);
        Assert.True(await TrayHostProbe.WithTimeoutAsync(
            () => Task.FromResult(true),
            TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void TrayIconUriResolvesAssetsFromSharedAssembly()
    {
        Assert.Equal(
            "avares://WorkRestTimeBalancer.App/Assets/tray_icon.png",
            TrayIconPort.ResolveIconUri("assets/tray_icon.png"));
        Assert.Equal(
            "avares://WorkRestTimeBalancer.App/Assets/tray_icon.ico",
            TrayIconPort.ResolveIconUri("assets/tray_icon.ico"));
        Assert.Equal(
            "avares://Other/Icon.png",
            TrayIconPort.ResolveIconUri("avares://Other/Icon.png"));
    }

    [Fact]
    public async Task SingleInstanceSecondAcquireFailsWhileFirstHoldsLock()
    {
        var lockName = "wrb-test-" + Guid.NewGuid().ToString("N") + ".lock";
        var pipeName = "WrbTest." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.TryAcquire(lockName, pipeName, _tempDir);
        Assert.NotNull(first);

        var second = SingleInstance.TryAcquire(lockName, pipeName, _tempDir);
        Assert.Null(second);
    }

    [Fact]
    public async Task SingleInstanceForwardsCommandsOverPipe()
    {
        var lockName = "wrb-test-" + Guid.NewGuid().ToString("N") + ".lock";
        var pipeName = "WrbTest." + Guid.NewGuid().ToString("N");
        using var instance = SingleInstance.TryAcquire(lockName, pipeName, _tempDir);
        Assert.NotNull(instance);

        var firstCommand = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCommand = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var received = 0;
        instance!.SetCommandHandler(command =>
        {
            if (Interlocked.Increment(ref received) == 1)
            {
                firstCommand.TrySetResult(command);
            }
            else
            {
                secondCommand.TrySetResult(command);
            }
        });

        Assert.True(SingleInstance.SignalExisting(pipeName, "show", timeoutMs: 2000));
        Assert.Equal("show", await WaitAsync(firstCommand.Task, TimeSpan.FromSeconds(3)));

        Assert.True(SingleInstance.SignalExisting(pipeName, "show rest:offer:42", timeoutMs: 2000));
        Assert.Equal("show rest:offer:42", await WaitAsync(secondCommand.Task, TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public async Task SingleInstanceDeliversCommandQueuedBeforeHandlerIsSet()
    {
        var lockName = "wrb-test-" + Guid.NewGuid().ToString("N") + ".lock";
        var pipeName = "WrbTest." + Guid.NewGuid().ToString("N");
        using var instance = SingleInstance.TryAcquire(lockName, pipeName, _tempDir);
        Assert.NotNull(instance);

        Assert.True(SingleInstance.SignalExisting(pipeName, "show", timeoutMs: 2000));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        var commandTask = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        instance!.SetCommandHandler(command => commandTask.TrySetResult(command));

        Assert.Equal("show", await WaitAsync(commandTask.Task, TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public async Task SingleInstanceDisposeReleasesLockAndSignalToMissingServerFails()
    {
        var lockName = "wrb-test-" + Guid.NewGuid().ToString("N") + ".lock";
        var pipeName = "WrbTest." + Guid.NewGuid().ToString("N");
        var instance = SingleInstance.TryAcquire(lockName, pipeName, _tempDir);
        Assert.NotNull(instance);
        instance!.Dispose();

        using var again = SingleInstance.TryAcquire(lockName, pipeName, _tempDir);
        Assert.NotNull(again);
        Assert.False(SingleInstance.SignalExisting(
            "WrbTest.Missing." + Guid.NewGuid().ToString("N"),
            "show",
            timeoutMs: 50));
    }

    [Fact]
    public async Task WindowsRegistryAutostartUsesQuotedExeAndVerifiesReadback()
    {
        var store = new FakeRegistryRunStore();
        var autostart = new WindowsRegistryAutostart(
            executable: @"C:\Apps\WorkRestTimeBalancer\work_rest_time_balancer.exe",
            store: store);

        Assert.False(await autostart.IsEnabledAsync());
        Assert.True(await autostart.SetEnabledAsync(true));
        Assert.Equal(
            "\"C:\\Apps\\WorkRestTimeBalancer\\work_rest_time_balancer.exe\"",
            store.GetValue(WindowsRegistryAutostart.ValueName));
        Assert.True(await autostart.IsEnabledAsync());

        Assert.True(await autostart.SetEnabledAsync(false));
        Assert.Null(store.GetValue(WindowsRegistryAutostart.ValueName));
        Assert.False(await autostart.IsEnabledAsync());
        Assert.True(await autostart.SetEnabledAsync(false));
    }

    [Fact]
    public async Task WindowsRegistryAutostartReportsReadbackMismatchAndErrors()
    {
        var ignoresWrites = new FakeRegistryRunStore { IgnoreWrites = true };
        var mismatch = new WindowsRegistryAutostart(executable: "/app/bin/wrtb", store: ignoresWrites);
        Assert.False(await mismatch.SetEnabledAsync(true));

        var logs = new List<string>();
        var failing = new WindowsRegistryAutostart(
            executable: "/app/bin/wrtb",
            store: new FakeRegistryRunStore { Failure = new InvalidOperationException("denied") },
            log: logs.Add);
        Assert.False(await failing.IsEnabledAsync());
        Assert.False(await failing.SetEnabledAsync(true));
        Assert.False(await failing.SetEnabledAsync(false));
        Assert.NotEmpty(logs);
        Assert.False(await failing.IsEnabledAsync());
    }

    [Fact]
    public async Task WindowsRegistryAutostartWithoutExecutableFails()
    {
        var autostart = new WindowsRegistryAutostart(executable: null, store: new FakeRegistryRunStore());
        Assert.False(await autostart.SetEnabledAsync(true));
        Assert.False(await autostart.SetEnabledAsync(false));
    }

    [Fact]
    public async Task WindowsRegistryAutostartIsUnavailableOnNonWindowsByDefault()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var autostart = new WindowsRegistryAutostart(executable: "/usr/bin/work_rest_time_balancer");
        Assert.False(await autostart.IsEnabledAsync());
        Assert.False(await autostart.SetEnabledAsync(true));
        Assert.False(await autostart.SetEnabledAsync(false));
    }


    [Fact]
    public async Task WindowsPlatformReportsLaunchArgsAndHonestNonWindowsFallback()
    {
        var logs = new List<string>();
        var fromToast = new WindowsRestNotificationPlatform(
            launchArgs: ["show"],
            log: logs.Add);
        Assert.True(await fromToast.LaunchedFromNotificationAsync());
        Assert.Null(await fromToast.LaunchedReminderIdAsync());

        var withId = new WindowsRestNotificationPlatform(
            launchArgs: ["show", "rest:offer:5650"]);
        Assert.True(await withId.LaunchedFromNotificationAsync());
        Assert.Equal(5650, await withId.LaunchedReminderIdAsync());

        var normal = new WindowsRestNotificationPlatform(launchArgs: [], log: logs.Add);
        Assert.False(await normal.LaunchedFromNotificationAsync());

        await normal.InitializeAsync(() => { });
        Assert.False(normal.IsReady);
        Assert.False(normal.SupportsNativeOffer);
        Assert.Null(await normal.ScheduleAsync(
            1,
            "t",
            "b",
            DateTime.Now.AddMinutes(5),
            new RestNotificationDetails(),
            "rest:offer"));
        Assert.False(await normal.ShowOfferNotificationAsync(1, "rest_short", "t", "b", true));
        Assert.False(await normal.ScheduleTestOfferNotificationAsync(
            1, "rest_short", "t", "b", true, TimeSpan.FromSeconds(1)));
        var status = await normal.ReadStatusAsync();
        Assert.True(status.ExactAlarms);
        Assert.True(status.NotificationsAllowed);
        Assert.Contains(logs, message => message.Contains("platform did not initialize", StringComparison.Ordinal));
    }

    [Fact]
    public void AndroidChannelsMatchParityContract()
    {
        Assert.Equal(
            ("rest_short", "Короткий отдых", "Напоминания о коротком отдыхе"),
            (RestNotificationChannels.ShortRest.Id, RestNotificationChannels.ShortRest.Name, RestNotificationChannels.ShortRest.Description));
        Assert.Equal(
            ("rest_long", "Длинный отдых", "Напоминания о длинном отдыхе"),
            (RestNotificationChannels.LongRest.Id, RestNotificationChannels.LongRest.Name, RestNotificationChannels.LongRest.Description));
        Assert.Equal(
            ("rest_meal", "Обед", "Напоминания об обеде"),
            (RestNotificationChannels.MealRest.Id, RestNotificationChannels.MealRest.Name, RestNotificationChannels.MealRest.Description));
    }

    private static async Task<T> WaitAsync<T>(Task<T> task, TimeSpan timeout)
    {
        var completed = await Task.WhenAny(task, Task.Delay(timeout));
        Assert.Same(task, completed);
        return await task;
    }

    private sealed class FakeRegistryRunStore : IRegistryRunStore
    {
        private readonly Dictionary<string, string> _values = new();

        public bool IgnoreWrites { get; init; }

        public Exception? Failure { get; init; }

        public string? GetValue(string name)
        {
            ThrowIfNeeded();
            return _values.TryGetValue(name, out var value) ? value : null;
        }

        public void SetValue(string name, string value)
        {
            ThrowIfNeeded();
            if (!IgnoreWrites)
            {
                _values[name] = value;
            }
        }

        public void DeleteValue(string name)
        {
            ThrowIfNeeded();
            if (!IgnoreWrites)
            {
                _values.Remove(name);
            }
        }

        private void ThrowIfNeeded()
        {
            if (Failure is not null)
            {
                throw Failure;
            }
        }
    }
}
