using Android.App;
using Android.Content;
using Android.OS;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Android;

/// <summary>Планирование и отмена будильников RTC_WAKEUP напоминаний и тестов.</summary>
internal static class AndroidAlarmScheduler
{
    public static PendingIntent BuildReminderPendingIntent(
        Context context,
        int id,
        string title,
        string body,
        string channelId,
        bool playSound,
        string payload)
    {
        var intent = new Intent(context, typeof(ScheduledNotificationReceiver));
        intent.PutExtra(AndroidNotificationRules.ExtraId, id);
        intent.PutExtra(AndroidNotificationRules.ExtraTitle, title);
        intent.PutExtra(AndroidNotificationRules.ExtraBody, body);
        intent.PutExtra(AndroidNotificationRules.ExtraChannelId, channelId);
        intent.PutExtra(AndroidNotificationRules.ExtraPlaySound, playSound);
        intent.PutExtra(AndroidNotificationRules.ExtraPayload, payload);
        return PendingIntent.GetBroadcast(
            context,
            id,
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    public static PendingIntent BuildCancelReminderPendingIntent(Context context, int id)
    {
        var intent = new Intent(context, typeof(ScheduledNotificationReceiver));
        return PendingIntent.GetBroadcast(
            context,
            id,
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    public static PendingIntent BuildTestOfferPendingIntent(
        Context context,
        int id,
        string channelId,
        string title,
        string body,
        bool playSound)
    {
        var intent = new Intent(context, typeof(TestOfferReceiver));
        intent.PutExtra(AndroidNotificationRules.ExtraId, id);
        intent.PutExtra(AndroidNotificationRules.ExtraTitle, title);
        intent.PutExtra(AndroidNotificationRules.ExtraBody, body);
        intent.PutExtra(AndroidNotificationRules.ExtraChannelId, channelId);
        intent.PutExtra(AndroidNotificationRules.ExtraPlaySound, playSound);
        return PendingIntent.GetBroadcast(
            context,
            AndroidNotificationRules.TestOfferRequestCode(id),
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    public static bool Schedule(
        Context context,
        PendingIntent pendingIntent,
        long triggerAtMillis,
        out bool exact)
    {
        exact = false;
        var alarms = (AlarmManager)context.GetSystemService(Context.AlarmService)!;
        bool canScheduleExact;
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            canScheduleExact = alarms.CanScheduleExactAlarms();
        }
        else
        {
            canScheduleExact = true;
        }

        exact = AndroidNotificationRules.ShouldUseExactAlarm(
            (int)Build.VERSION.SdkInt,
            canScheduleExact);
        try
        {
            if (exact)
            {
                alarms.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAtMillis, pendingIntent);
            }
            else
            {
                alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAtMillis, pendingIntent);
            }

            return true;
        }
        catch (Java.Lang.SecurityException error)
        {
            AndroidLog.Write($"exact alarm denied, falling back to inexact: {error.Message}");
            try
            {
                alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAtMillis, pendingIntent);
                exact = false;
                return true;
            }
            catch (Exception fallbackError)
            {
                AndroidLog.Write($"cannot schedule alarm: {fallbackError}");
                return false;
            }
        }
        catch (Exception error)
        {
            AndroidLog.Write($"cannot schedule alarm: {error}");
            return false;
        }
    }

    public static void Cancel(Context context, int id)
    {
        var alarms = (AlarmManager)context.GetSystemService(Context.AlarmService)!;
        alarms.Cancel(BuildCancelReminderPendingIntent(context, id));
    }
}
