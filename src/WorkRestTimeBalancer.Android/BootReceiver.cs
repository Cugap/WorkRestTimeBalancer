using Android.App;
using Android.Content;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Android;

/// <summary>
/// Перезагрузка и обновление приложения: восстанавливает будильники по
/// сохранённой раскладке напоминаний.
/// </summary>
[BroadcastReceiver(
    Name = "com.cugap.work_rest_time_balancer.BootReceiver",
    Exported = false,
    Enabled = true)]
[IntentFilter(new[]
{
    "android.intent.action.BOOT_COMPLETED",
    "android.intent.action.MY_PACKAGE_REPLACED",
    "android.intent.action.QUICKBOOT_POWERON",
    "com.htc.intent.action.QUICKBOOT_POWERON",
})]
public class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        var filesDir = context?.FilesDir?.AbsolutePath;
        if (filesDir is null)
        {
            return;
        }

        try
        {
            var store = new ScheduledReminderPlanStore(filesDir);
            var items = store.LoadAsync().GetAwaiter().GetResult();
            foreach (var item in items)
            {
                var pendingIntent = AndroidAlarmScheduler.BuildReminderPendingIntent(
                    context!,
                    item.Id,
                    item.Title,
                    item.Body,
                    item.ChannelId,
                    item.PlaySound,
                    item.Payload);
                var triggerAt = new DateTimeOffset(item.At).ToUnixTimeMilliseconds();
                AndroidAlarmScheduler.Schedule(context!, pendingIntent, triggerAt, out _);
            }

            AndroidLog.Write($"boot: rescheduled {items.Count} reminders");
        }
        catch (Exception error)
        {
            AndroidLog.Write($"boot: cannot reschedule reminders: {error}");
        }
    }
}
