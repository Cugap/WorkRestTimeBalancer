using Android.App;
using Android.Content;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Android;

/// <summary>Отложенный тест пробуждения из диагностики: то же нативное предложение.</summary>
[BroadcastReceiver(
    Name = "com.cugap.work_rest_time_balancer.TestOfferReceiver",
    Exported = false)]
public class TestOfferReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }

        var id = intent.GetIntExtra(AndroidNotificationRules.ExtraId, -1);
        var channelId = intent.GetStringExtra(AndroidNotificationRules.ExtraChannelId);
        var title = intent.GetStringExtra(AndroidNotificationRules.ExtraTitle);
        var body = intent.GetStringExtra(AndroidNotificationRules.ExtraBody);
        if (id < 0 || channelId is null || title is null || body is null)
        {
            AndroidLog.Write("test offer notification: arguments are missing");
            return;
        }

        var playSound = intent.GetBooleanExtra(AndroidNotificationRules.ExtraPlaySound, true);
        var shown = AndroidNotifications.ShowOffer(
            context,
            id,
            channelId,
            title,
            body,
            playSound,
            RestNotifications.RestReminderPayload);
        AndroidLog.Write($"test offer notification shown: id={id}, shown={shown}");
    }
}
