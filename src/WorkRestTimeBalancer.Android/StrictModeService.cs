using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace WorkRestTimeBalancer.Android;

/// <summary>
/// Foreground-сервис строгого режима: держит процесс живым, пока действует
/// строгий режим и рабочий день активен. Тихий постоянный уведомитель с
/// типом specialUse и подтипом strict_mode_timer.
/// </summary>
[Service(
    Name = "com.cugap.work_rest_time_balancer.StrictModeService",
    Exported = false,
    ForegroundServiceType = ForegroundService.TypeSpecialUse)]
public class StrictModeService : Service
{
    public const int NotificationId = App.Notifications.AndroidNotificationRules.StrictModeNotificationId;
    public const string ActionStart = App.Notifications.AndroidNotificationRules.StrictModeActionStart;
    public const string ActionStop = App.Notifications.AndroidNotificationRules.StrictModeActionStop;

    public override void OnCreate()
    {
        base.OnCreate();
        AndroidNotifications.EnsureStrictModeChannel(this);
    }

    public override StartCommandResult OnStartCommand(
        Intent? intent,
        StartCommandFlags flags,
        int startId)
    {
        if (intent?.Action == ActionStop)
        {
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        try
        {
            StartForegroundCompat();
            AndroidLog.Write("strict background service started");
        }
        catch (Exception error)
        {
            AndroidLog.Write($"strict background service failed: {error}");
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        return StartCommandResult.Sticky;
    }

    public override IBinder? OnBind(Intent? intent) => null;

    private void StartForegroundCompat()
    {
        var notification = AndroidNotifications.BuildStrictModeNotification(this);
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            StartForeground(NotificationId, notification, ForegroundService.TypeSpecialUse);
        }
        else
        {
            StartForeground(NotificationId, notification);
        }
    }
}
