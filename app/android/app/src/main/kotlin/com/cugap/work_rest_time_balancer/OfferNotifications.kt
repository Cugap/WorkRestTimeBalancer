package com.cugap.work_rest_time_balancer

import android.app.ActivityOptions
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.Build
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat

/**
 * Показ напоминания о предложении с полноэкранным намерением.
 *
 * Общий билдер для двух путей: немедленного показа из Dart-оболочки и
 * отложенного теста из диагностики. PendingIntent создаётся с явным
 * разрешением фонового запуска Activity: после долгого фона Android иначе не
 * поднимает Activity, и экран не загорается.
 */
object OfferNotifications {
    const val extraId = "id"
    const val extraChannelId = "channelId"
    const val extraTitle = "title"
    const val extraBody = "body"
    const val extraPlaySound = "playSound"

    /**
     * Сдвиг request code, чтобы PendingIntent уведомления не совпал с
     * PendingIntent нажатия, созданным плагином для того же номера.
     */
    private const val requestOffset = 100000

    fun show(
        context: Context,
        id: Int,
        channelId: String,
        title: String,
        body: String,
        playSound: Boolean,
    ): Boolean {
        val openIntent = Intent(context, MainActivity::class.java).apply {
            // NEW_TASK обязателен для запуска Activity из уведомления, когда
            // приложение в фоне; плагин получает его через
            // getLaunchIntentForPackage, а свой Intent без него не поднимал окно.
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or
                Intent.FLAG_ACTIVITY_SINGLE_TOP or
                Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val pendingFlags =
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        val contentIntent = if (
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE
        ) {
            val options = ActivityOptions.makeBasic()
            options.setPendingIntentCreatorBackgroundActivityStartMode(
                ActivityOptions.MODE_BACKGROUND_ACTIVITY_START_ALLOWED,
            )
            PendingIntent.getActivity(
                context,
                id + requestOffset,
                openIntent,
                pendingFlags,
                options.toBundle(),
            )
        } else {
            PendingIntent.getActivity(
                context,
                id + requestOffset,
                openIntent,
                pendingFlags,
            )
        }
        val notification = NotificationCompat.Builder(context, channelId)
            .setSmallIcon(R.drawable.app_icon)
            .setContentTitle(title)
            .setContentText(body)
            .setContentIntent(contentIntent)
            .setFullScreenIntent(contentIntent, true)
            .setAutoCancel(true)
            .setOngoing(false)
            .setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
            .setCategory(NotificationCompat.CATEGORY_REMINDER)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setSilent(!playSound)
            .build()
        return try {
            NotificationManagerCompat.from(context).notify(id, notification)
            true
        } catch (error: SecurityException) {
            Log.w("WorkRest", "cannot show offer notification", error)
            false
        }
    }
}

/**
 * Отложенный тест пробуждения из диагностики: будильник срабатывает в
 * BroadcastReceiver и показывает то же нативное уведомление, что настоящее
 * предложение строгого режима. Иначе тест проверял бы другой PendingIntent и
 * не отличал ошибку ритма от ограничения прошивки.
 */
class TestOfferReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val id = intent.getIntExtra(OfferNotifications.extraId, -1)
        val channelId = intent.getStringExtra(OfferNotifications.extraChannelId)
        val title = intent.getStringExtra(OfferNotifications.extraTitle)
        val body = intent.getStringExtra(OfferNotifications.extraBody)
        if (id < 0 || channelId == null || title == null || body == null) {
            return
        }
        OfferNotifications.show(
            context,
            id,
            channelId,
            title,
            body,
            intent.getBooleanExtra(OfferNotifications.extraPlaySound, true),
        )
    }
}
