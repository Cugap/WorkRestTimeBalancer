using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Android;

/// <summary>
/// Android-напоминания: каналы, точные/неточные будильники RTC_WAKEUP,
/// нативный полноэкранный показ предложения, разрешения и состояние доступов.
/// Единственная платформа, реализующая <see
/// cref="IAndroidRestNotificationPlatform"/>: канал строится из вида отдыха
/// намерения, звук и вибрация — из его флага звука.
/// </summary>
public sealed class AndroidRestNotificationPlatform :
    IRestNotificationPlatform,
    IAndroidRestNotificationPlatform
{
    public const int NotificationPermissionRequestCode = 1001;

    private readonly Context _context;
    private readonly ScheduledReminderPlanStore _planStore;
    private readonly Func<Activity?> _activityProvider;
    private readonly Func<DateTime> _now;
    private readonly Action<string>? _log;
    private readonly object _gate = new();
    private readonly Dictionary<int, DateTime> _scheduled = new();
    private bool _ready;
    private bool _launchedFromNotification;
    private int? _launchedReminderId;
    private TaskCompletionSource<bool>? _pendingPermission;

    public AndroidRestNotificationPlatform(
        Context context,
        ScheduledReminderPlanStore planStore,
        Func<Activity?>? activityProvider = null,
        Func<DateTime>? now = null,
        Action<string>? log = null)
    {
        _context = context;
        _planStore = planStore;
        _activityProvider = activityProvider ?? (() => MainActivity.Instance);
        _now = now ?? (() => DateTime.Now);
        _log = log;
    }

    public bool IsReady => _ready;

    public IReadOnlyDictionary<int, DateTime> ScheduledReminders
    {
        get
        {
            lock (_gate)
            {
                return new Dictionary<int, DateTime>(_scheduled);
            }
        }
    }

    public bool SupportsNativeOffer => true;

    public void RecordLaunchIntent(Intent? intent)
    {
        if (intent is null)
        {
            _launchedFromNotification = false;
            _launchedReminderId = null;
            return;
        }

        var payload = intent.GetStringExtra(AndroidNotificationRules.ExtraPayload);
        var launched = AndroidNotificationRules.IsOfferPayload(payload);
        var id = intent.GetIntExtra(AndroidNotificationRules.ExtraId, -1);
        _launchedFromNotification = launched;
        _launchedReminderId = launched && id >= 0 ? id : null;
    }

    public void HandlePermissionResult(int requestCode, Permission[]? grantResults)
    {
        if (requestCode != NotificationPermissionRequestCode)
        {
            return;
        }

        TaskCompletionSource<bool>? pending;
        lock (_gate)
        {
            pending = _pendingPermission;
            _pendingPermission = null;
        }

        var granted = grantResults is { Length: > 0 } &&
            grantResults[0] == Permission.Granted;
        pending?.TrySetResult(granted);
    }

    public Task InitializeAsync(Action onOpen)
    {
        try
        {
            AndroidNotifications.EnsureChannels(_context);
            _ready = true;
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: initialize failed: {error}");
            _ready = false;
        }

        if (!_ready)
        {
            _log?.Invoke("rest reminders: platform did not initialize");
        }

        return Task.CompletedTask;
    }

    public async Task ClearPreviousRunAsync(int? keepId)
    {
        if (!_ready)
        {
            return;
        }

        try
        {
            var plan = await _planStore.LoadAsync().ConfigureAwait(false);
            foreach (var item in plan)
            {
                AndroidAlarmScheduler.Cancel(_context, item.Id);
            }

            await _planStore.ClearAsync().ConfigureAwait(false);
            lock (_gate)
            {
                _scheduled.Clear();
            }

            var manager = GetNotificationManager();
            if (keepId is null)
            {
                manager.CancelAll();
            }
            else
            {
                var active = manager.GetActiveNotifications();
                if (active is not null)
                {
                    foreach (var notification in active)
                    {
                        if (notification.Id != keepId.Value)
                        {
                            manager.Cancel(notification.Id);
                        }
                    }
                }
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: platform error: {error}");
        }
    }

    public Task<int?> LaunchedReminderIdAsync() => Task.FromResult(_launchedReminderId);

    public Task<bool> LaunchedFromNotificationAsync() => Task.FromResult(_launchedFromNotification);

    public Task<ReminderStatus> ReadStatusAsync()
    {
        try
        {
            return Task.FromResult(ReadStatusCore());
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: cannot read status: {error}");
            return Task.FromResult(new ReminderStatus(ExactAlarms: true, NotificationsAllowed: true));
        }
    }

    public async Task<ReminderStatus> RequestPermissionsAsync()
    {
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33) && !NotificationsAllowed())
            {
                await RequestNotificationPermissionAsync().ConfigureAwait(false);
            }

            if (OperatingSystem.IsAndroidVersionAtLeast(31) &&
                !GetAlarmManager().CanScheduleExactAlarms())
            {
                RequestExactAlarmsPermission();
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: permission request failed: {error}");
        }

        return await ReadStatusAsync().ConfigureAwait(false);
    }

    public Task<ReminderStatus> RequestExactAlarmsAsync()
    {
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                RequestExactAlarmsPermission();
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: exact alarm request failed: {error}");
        }

        return ReadStatusAsync();
    }

    public Task<ReminderStatus> RequestFullScreenIntentAsync()
    {
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(34))
            {
                var intent = new Intent(
                    global::Android.Provider.Settings.ActionManageAppUseFullScreenIntent,
                    global::Android.Net.Uri.Parse("package:" + _context.PackageName));
                StartSettingsIntent(intent);
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: full-screen intent request failed: {error}");
        }

        return ReadStatusAsync();
    }

    public async Task CancelAllAsync(int? keepId = null)
    {
        if (!_ready)
        {
            return;
        }

        try
        {
            var plan = (await _planStore.LoadAsync().ConfigureAwait(false)).ToList();
            Dictionary<int, DateTime> snapshot;
            lock (_gate)
            {
                snapshot = new Dictionary<int, DateTime>(_scheduled);
                _scheduled.Clear();
            }

            var shown = new HashSet<int>();
            try
            {
                var active = GetNotificationManager().GetActiveNotifications();
                if (active is not null)
                {
                    foreach (var notification in active)
                    {
                        shown.Add(notification.Id);
                    }
                }
            }
            catch (Exception error)
            {
                _log?.Invoke($"rest reminders: cannot read active notifications: {error}");
            }

            if (keepId is null)
            {
                foreach (var item in plan)
                {
                    AndroidAlarmScheduler.Cancel(_context, item.Id);
                }

                await _planStore.ClearAsync().ConfigureAwait(false);
                return;
            }

            var keep = keepId.Value;
            var remaining = new List<ScheduledReminderPlanItem>();
            foreach (var item in plan)
            {
                if (item.Id == keep || shown.Contains(item.Id))
                {
                    remaining.Add(item);
                    continue;
                }

                AndroidAlarmScheduler.Cancel(_context, item.Id);
            }

            foreach (var id in snapshot.Keys)
            {
                if (id == keep || shown.Contains(id) || plan.Any(item => item.Id == id))
                {
                    continue;
                }

                AndroidAlarmScheduler.Cancel(_context, id);
            }

            if (remaining.Count == 0)
            {
                await _planStore.ClearAsync().ConfigureAwait(false);
            }
            else
            {
                await _planStore.SaveAsync(remaining).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: platform error: {error}");
        }
    }

    public async Task CancelAsync(int id)
    {
        if (!_ready)
        {
            return;
        }

        lock (_gate)
        {
            _scheduled.Remove(id);
        }

        try
        {
            AndroidAlarmScheduler.Cancel(_context, id);
            await _planStore.RemoveAsync(id).ConfigureAwait(false);
            GetNotificationManager().Cancel(id);
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: cancel failed: {error}");
        }
    }

    public async Task<bool?> ScheduleAsync(int id, RestNotificationIntent intent, string payload)
    {
        if (!_ready)
        {
            return null;
        }

        if (intent.At <= _now())
        {
            return null;
        }

        var channelId = RestNotificationChannels.For(intent.Kind).Id;
        var playSound = intent.PlaySound;
        try
        {
            var pendingIntent = AndroidAlarmScheduler.BuildReminderPendingIntent(
                _context,
                id,
                intent.Title,
                intent.Body,
                channelId,
                playSound,
                payload);
            var triggerAt = new DateTimeOffset(intent.At).ToUnixTimeMilliseconds();
            if (!AndroidAlarmScheduler.Schedule(_context, pendingIntent, triggerAt, out var exact))
            {
                return null;
            }

            lock (_gate)
            {
                _scheduled[id] = intent.At;
            }

            await _planStore.UpsertAsync(new ScheduledReminderPlanItem(
                id,
                intent.Title,
                intent.Body,
                intent.At,
                channelId,
                playSound,
                payload)).ConfigureAwait(false);
            return exact;
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: schedule failed: {error}");
            return null;
        }
    }

    public Task<bool> ShowOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound)
    {
        if (!_ready)
        {
            return Task.FromResult(false);
        }

        try
        {
            var shown = AndroidNotifications.ShowOffer(
                _context,
                id,
                channelId,
                title,
                body,
                playSound,
                RestNotifications.RestReminderPayload);
            return Task.FromResult(shown);
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: native offer failed: {error}");
            return Task.FromResult(false);
        }
    }

    public Task<bool> ScheduleTestOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound,
        TimeSpan delay)
    {
        if (!_ready)
        {
            return Task.FromResult(false);
        }

        try
        {
            var pendingIntent = AndroidAlarmScheduler.BuildTestOfferPendingIntent(
                _context,
                id,
                channelId,
                title,
                body,
                playSound);
            var triggerAt = Java.Lang.JavaSystem.CurrentTimeMillis() +
                (long)delay.TotalMilliseconds;
            var scheduled = AndroidAlarmScheduler.Schedule(_context, pendingIntent, triggerAt, out _);
            return Task.FromResult(scheduled);
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: test offer schedule failed: {error}");
            return Task.FromResult(false);
        }
    }

    private ReminderStatus ReadStatusCore()
    {
        var manager = GetNotificationManager();
        var notificationsAllowed = manager.AreNotificationsEnabled();
        var alarms = GetAlarmManager();
        bool canScheduleExact;
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            canScheduleExact = alarms.CanScheduleExactAlarms();
        }
        else
        {
            canScheduleExact = true;
        }

        var exactAlarms = AndroidNotificationRules.ShouldUseExactAlarm(
            (int)Build.VERSION.SdkInt,
            canScheduleExact);
        var fullScreenIntent = FullScreenIntentPermission.Granted;
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            fullScreenIntent = manager.CanUseFullScreenIntent()
                ? FullScreenIntentPermission.Granted
                : FullScreenIntentPermission.Denied;
        }

        bool? batteryIgnored = null;
        if (_context.GetSystemService(Context.PowerService) is PowerManager power)
        {
            batteryIgnored = power.IsIgnoringBatteryOptimizations(_context.PackageName);
        }

        return new ReminderStatus(exactAlarms, notificationsAllowed)
        {
            FullScreenIntent = fullScreenIntent,
            BatteryOptimizationsIgnored = batteryIgnored,
            OemBackgroundHint = true,
        };
    }

    private async Task RequestNotificationPermissionAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return;
        }

        var activity = _activityProvider();
        if (activity is null)
        {
            return;
        }

        TaskCompletionSource<bool> pending;
        lock (_gate)
        {
            if (_pendingPermission is not null)
            {
                pending = _pendingPermission;
            }
            else
            {
                pending = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                _pendingPermission = pending;
            }
        }

        var postNotificationsPermission =
            global::Android.Manifest.Permission.PostNotifications;
        activity.RunOnUiThread(() =>
        {
            try
            {
                activity.RequestPermissions(
                    new[] { postNotificationsPermission },
                    NotificationPermissionRequestCode);
            }
            catch (Exception error)
            {
                _log?.Invoke($"rest reminders: cannot request notifications permission: {error}");
                HandlePermissionResult(NotificationPermissionRequestCode, null);
            }
        });

        await pending.Task.ConfigureAwait(false);
    }

    private void RequestExactAlarmsPermission()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            return;
        }

        var intent = new Intent(
            global::Android.Provider.Settings.ActionRequestScheduleExactAlarm,
            global::Android.Net.Uri.Parse("package:" + _context.PackageName));
        StartSettingsIntent(intent);
    }

    private void StartSettingsIntent(Intent intent)
    {
        var activity = _activityProvider();
        if (activity is not null)
        {
            activity.StartActivity(intent);
            return;
        }

        intent.AddFlags(ActivityFlags.NewTask);
        _context.StartActivity(intent);
    }

    private bool NotificationsAllowed() => GetNotificationManager().AreNotificationsEnabled();

    private NotificationManager GetNotificationManager() =>
        (NotificationManager)_context.GetSystemService(Context.NotificationService)!;

    private AlarmManager GetAlarmManager() =>
        (AlarmManager)_context.GetSystemService(Context.AlarmService)!;
}
