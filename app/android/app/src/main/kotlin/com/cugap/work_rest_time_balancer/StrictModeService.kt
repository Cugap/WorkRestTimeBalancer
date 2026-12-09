package com.cugap.work_rest_time_balancer

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationCompat

/**
 * Держит процесс приложения живым, пока действует строгий режим.
 *
 * Без foreground-сервиса Android замораживает фоновый процесс: секундный
 * тикер останавливается, предложение и автостарт не наступают, а
 * полноэкранное намерение после долгого фона может не поднять Activity. Сервис
 * сам ничего не решает — только не даёт системе заморозить процесс; ритм,
 * удержание экрана и уведомления остаются в Dart-оболочке.
 *
 * Android требует постоянное уведомление: оно тихое и с низкой важностью.
 */
class StrictModeService : Service() {
    override fun onCreate() {
        super.onCreate()
        createChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            stopSelf()
            return START_NOT_STICKY
        }
        startForegroundCompat()
        // Если система выгрузит сервис, пусть попробует поднять его снова:
        // процесс с Dart-тикером ещё может быть жив.
        return START_STICKY
    }

    override fun onBind(intent: Intent?): IBinder? = null

    private fun startForegroundCompat() {
        val notification = buildNotification()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            startForeground(
                NOTIFICATION_ID,
                notification,
                ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE,
            )
        } else {
            startForeground(NOTIFICATION_ID, notification)
        }
    }

    private fun buildNotification(): Notification {
        val openIntent = Intent(this, MainActivity::class.java).apply {
            // Сервис — не Activity: без NEW_TASK система не откроет окно.
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or
                Intent.FLAG_ACTIVITY_SINGLE_TOP or
                Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val contentIntent = PendingIntent.getActivity(
            this,
            0,
            openIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
        return NotificationCompat.Builder(this, channelId)
            .setSmallIcon(R.drawable.app_icon)
            .setContentTitle("Строгий режим")
            .setContentText("Рабочий день идёт: приложение следит за отдыхом")
            .setContentIntent(contentIntent)
            .setOngoing(true)
            .setSilent(true)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .build()
    }

    private fun createChannel() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) {
            return
        }
        val manager = getSystemService(NotificationManager::class.java)
        val channel = NotificationChannel(
            channelId,
            "Строгий режим",
            NotificationManager.IMPORTANCE_LOW,
        ).apply {
            description = "Держит приложение активным, пока действует строгий режим"
            setShowBadge(false)
        }
        manager.createNotificationChannel(channel)
    }

    companion object {
        const val ACTION_START = "com.cugap.work_rest_time_balancer.STRICT_START"
        const val ACTION_STOP = "com.cugap.work_rest_time_balancer.STRICT_STOP"

        private const val channelId = "strict_mode_service"
        private const val NOTIFICATION_ID = 1001
    }
}
