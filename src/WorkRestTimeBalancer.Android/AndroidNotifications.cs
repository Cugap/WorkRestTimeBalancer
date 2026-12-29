using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using WorkRestTimeBalancer.App.Notifications;
using AndroidNotificationImportance = Android.App.NotificationImportance;

namespace WorkRestTimeBalancer.Android;

/// <summary>Общий помощник для уведомлений и каналов Android.</summary>
internal static class AndroidNotifications
{
    public static void EnsureChannels(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var manager = GetNotificationManager(context);
        foreach (var channelInfo in new[]
                 {
                     RestNotificationChannels.ShortRest,
                     RestNotificationChannels.LongRest,
                     RestNotificationChannels.MealRest,
                 })
        {
            if (manager.GetNotificationChannel(channelInfo.Id) is not null)
            {
                continue;
            }

            var channel = new NotificationChannel(
                channelInfo.Id,
                channelInfo.Name,
                AndroidNotificationImportance.High)
            {
                Description = channelInfo.Description,
            };
            manager.CreateNotificationChannel(channel);
        }

        EnsureStrictModeChannel(context);
    }

    public static void EnsureStrictModeChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var manager = GetNotificationManager(context);
        if (manager.GetNotificationChannel(AndroidNotificationRules.StrictModeChannelId) is not null)
        {
            return;
        }

        var channel = new NotificationChannel(
            AndroidNotificationRules.StrictModeChannelId,
            new Java.Lang.String(AndroidNotificationRules.StrictModeChannelName),
            AndroidNotificationImportance.Low)
        {
            Description = AndroidNotificationRules.StrictModeChannelDescription,
        };
        channel.SetShowBadge(false);
        manager.CreateNotificationChannel(channel);
    }

    private static void ConfigureHighChannelSound(NotificationChannel channel)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        channel.EnableVibration(true);
        var soundUri = global::Android.Media.RingtoneManager.GetDefaultUri(
            global::Android.Media.RingtoneType.Notification);
        if (soundUri is null)
        {
            return;
        }

        var attributesBuilder = new global::Android.Media.AudioAttributes.Builder();
        attributesBuilder.SetUsage(global::Android.Media.AudioUsageKind.Notification);
        attributesBuilder.SetContentType(global::Android.Media.AudioContentType.Sonification);
        var attributes = attributesBuilder.Build();
        if (attributes is not null)
        {
            channel.SetSound(soundUri, attributes);
        }
    }

    public static PendingIntent BuildContentIntent(Context context, int id, string payload)
    {
        var openIntent = new Intent(context, typeof(MainActivity));
        openIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        openIntent.PutExtra(AndroidNotificationRules.ExtraId, id);
        openIntent.PutExtra(AndroidNotificationRules.ExtraPayload, payload);
        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
        var requestCode = AndroidNotificationRules.OfferContentRequestCode(id);
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            var options = ActivityOptions.MakeBasic();
            options?.SetPendingIntentCreatorBackgroundActivityStartMode(
                BackgroundActivityStartMode.Allowed);
            var bundle = options?.ToBundle();
            if (bundle is not null)
            {
                return PendingIntent.GetActivity(context, requestCode, openIntent, flags, bundle)!;
            }
        }

        return PendingIntent.GetActivity(context, requestCode, openIntent, flags)!;
    }

    public static Notification BuildOfferNotification(
        Context context,
        int id,
        string channelId,
        string title,
        string body,
        bool playSound,
        string payload)
    {
        EnsureChannels(context);
        var contentIntent = BuildContentIntent(context, id, payload);
        var builder = new NotificationCompat.Builder(context, channelId);
        builder.SetSmallIcon(Resource.Drawable.app_icon);
        builder.SetContentTitle(title);
        builder.SetContentText(body);
        builder.SetContentIntent(contentIntent);
        builder.SetFullScreenIntent(contentIntent, true);
        builder.SetAutoCancel(true);
        builder.SetOngoing(false);
        builder.SetVisibility(NotificationCompat.VisibilityPublic);
        builder.SetCategory(NotificationCompat.CategoryReminder);
        builder.SetPriority(NotificationCompat.PriorityHigh);
        builder.SetSilent(!playSound);
        return builder.Build()!;
    }

    public static bool ShowOffer(
        Context context,
        int id,
        string channelId,
        string title,
        string body,
        bool playSound,
        string payload)
    {
        try
        {
            var notification = BuildOfferNotification(
                context,
                id,
                channelId,
                title,
                body,
                playSound,
                payload);
            NotificationManagerCompat.From(context)!.Notify(id, notification);
            return true;
        }
        catch (Java.Lang.SecurityException error)
        {
            AndroidLog.Write($"cannot show offer notification: {error.Message}");
            return false;
        }
        catch (Exception error)
        {
            AndroidLog.Write($"cannot show offer notification: {error}");
            return false;
        }
    }

    public static Notification BuildStrictModeNotification(Context context)
    {
        EnsureStrictModeChannel(context);
        var openIntent = new Intent(context, typeof(MainActivity));
        openIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var contentIntent = PendingIntent.GetActivity(
            context,
            0,
            openIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
        var builder = new NotificationCompat.Builder(
            context,
            AndroidNotificationRules.StrictModeChannelId);
        builder.SetSmallIcon(Resource.Drawable.app_icon);
        builder.SetContentTitle(AndroidNotificationRules.StrictModeNotificationTitle);
        builder.SetContentText(AndroidNotificationRules.StrictModeNotificationText);
        builder.SetContentIntent(contentIntent);
        builder.SetOngoing(true);
        builder.SetSilent(true);
        builder.SetPriority(NotificationCompat.PriorityLow);
        return builder.Build()!;
    }

    private static NotificationManager GetNotificationManager(Context context) =>
        (NotificationManager)context.GetSystemService(Context.NotificationService)!;
}
