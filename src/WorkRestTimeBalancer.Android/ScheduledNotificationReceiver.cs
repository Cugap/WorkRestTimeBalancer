using Android.App;
using Android.Content;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Android;

/// <summary>Будильник напоминания: показывает уведомление с полноэкранным намерением.</summary>
[BroadcastReceiver(
    Name = "com.cugap.work_rest_time_balancer.ScheduledNotificationReceiver",
    Exported = false)]
public class ScheduledNotificationReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }

        var id = intent.GetIntExtra(AndroidNotificationRules.ExtraId, -1);
        var channelId = intent.GetStringExtra(AndroidNotificationRules.ExtraChannelId) ??
            RestNotificationChannels.ShortRest.Id;
        var title = intent.GetStringExtra(AndroidNotificationRules.ExtraTitle);
        var body = intent.GetStringExtra(AndroidNotificationRules.ExtraBody);
        if (id < 0 || title is null || body is null)
        {
            AndroidLog.Write("scheduled notification: arguments are missing");
            return;
        }

        var playSound = intent.GetBooleanExtra(AndroidNotificationRules.ExtraPlaySound, true);
        var payload = intent.GetStringExtra(AndroidNotificationRules.ExtraPayload) ??
            RestNotifications.RestReminderPayload;
        var shown = AndroidNotifications.ShowOffer(
            context,
            id,
            channelId,
            title,
            body,
            playSound,
            payload);
        AndroidLog.Write($"scheduled notification shown: id={id}, shown={shown}");

        var filesDir = context.FilesDir?.AbsolutePath;
        if (filesDir is not null)
        {
            try
            {
                new ScheduledReminderPlanStore(filesDir).RemoveAsync(id).GetAwaiter().GetResult();
            }
            catch (Exception error)
            {
                AndroidLog.Write($"scheduled notification: cannot update plan: {error}");
            }
        }
    }
}
