package com.cugap.work_rest_time_balancer

import android.app.ActivityOptions
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.util.Log
import android.view.WindowManager
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
    /**
     * Повторно применить удержание экрана к новому окну Activity. Флаг живёт на
     * окне, а Activity может быть пересоздана (поворот, возврат из фона,
     * полноэкранное намерение) без нового вызова из Dart: контроллер считает
     * состояние уже применённым. Тогда экран гаснет через системный таймаут,
     * хотя отдых идёт.
     */
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        applyKeepScreenOn()
    }

    /**
     * Показать Activity поверх замка и разбудить экран при каждом возврате.
     *
     * Флаги `turnScreenOn`/`showWhenLocked` разовые: система гасит их после
     * первого пробуждения, а полноэкранное уведомление может привести уже
     * существующую Activity на передний план, не создавая её заново, — тогда
     * `onCreate` не вызывается. Без повторной установки будит только первое
     * предложение после запуска приложения, а следующие остаются за замком.
     */
    override fun onResume() {
        super.onResume()
        showOverLockScreen()
        applyKeepScreenOn()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        showOverLockScreen()
    }

    private fun showOverLockScreen() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O_MR1) {
            setShowWhenLocked(true)
            setTurnScreenOn(true)
        }
        // Прямые флаги окна нужны ниже API 27; на новых версиях они
        // дополнительно страхуют прошивки, которые не перечитывают флаг
        // Activity при повторном намерении.
        @Suppress("DEPRECATION")
        window.addFlags(
            WindowManager.LayoutParams.FLAG_SHOW_WHEN_LOCKED or
                WindowManager.LayoutParams.FLAG_TURN_SCREEN_ON,
        )
    }

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        // Плагин уведомлений умеет просить разрешение на full-screen intent, но
        // не читать его состояние. Экран настроек показывает состояние честно,
        // поэтому читаем его здесь: на Android 14+ — у NotificationManager,
        // ниже — разрешение не требуется.
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, channelName)
            .setMethodCallHandler { call, result ->
                when (call.method) {
                    "canUseFullScreenIntent" -> result.success(canUseFullScreenIntent())
                    "isIgnoringBatteryOptimizations" -> {
                        // Энергосбережение может заморозить фоновый процесс, и
                        // строгий отдых не начнётся сам. Состояние показывает
                        // главный экран и настройки.
                        result.success(isIgnoringBatteryOptimizations())
                    }
                    "setStrictBackgroundService" -> {
                        // Foreground-сервис держит процесс живым, пока действует
                        // строгий режим; без него система замораживает тикер.
                        val enabled = call.arguments as? Boolean ?: false
                        result.success(setStrictBackgroundService(enabled))
                    }
                    "showOfferNotification" -> {
                        val args = call.arguments as? Map<*, *>
                        val id = (args?.get("id") as? Number)?.toInt()
                        val channelId = args?.get("channelId") as? String
                        val title = args?.get("title") as? String
                        val body = args?.get("body") as? String
                        val playSound = args?.get("playSound") as? Boolean ?: true
                        if (
                            id == null || channelId == null ||
                            title == null || body == null
                        ) {
                            result.error(
                                "bad_args",
                                "showOfferNotification arguments are missing",
                                null,
                            )
                        } else {
                            result.success(
                                showOfferNotification(
                                    id,
                                    channelId,
                                    title,
                                    body,
                                    playSound,
                                ),
                            )
                        }
                    }
                    "setKeepScreenOn" -> {
                        // Флаг удержания экрана на время строгого предложения и
                        // отдыха. WAKE_LOCK и новые разрешения не нужны.
                        setKeepScreenOn(call.arguments as? Boolean ?: false)
                        result.success(null)
                    }
                    else -> result.notImplemented()
                }
            }
    }

    private fun canUseFullScreenIntent(): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            return true
        }
        return getSystemService(NotificationManager::class.java).canUseFullScreenIntent()
    }

    private fun isIgnoringBatteryOptimizations(): Boolean =
        getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(packageName)

    /**
     * Запустить или остановить foreground-сервис строгого режима.
     *
     * На Android 12+ запуск foreground-сервиса из фона запрещён: в этом случае
     * возвращаем false, а оболочка повторит попытку при возврате в приложение.
     */
    /**
     * Показать напоминание о предложении с полноэкранным намерением.
     *
     * PendingIntent создаётся с явным разрешением фонового запуска Activity:
     * после долгого фона Android иначе не поднимает Activity, и экран не
     * загорается. Номер и канал те же, что у запланированного напоминания,
     * поэтому замена не создаёт дубля.
     */
    private fun showOfferNotification(
        id: Int,
        channelId: String,
        title: String,
        body: String,
        playSound: Boolean,
    ): Boolean {
        val openIntent = Intent(this, MainActivity::class.java).apply {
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
                this,
                id + offerRequestOffset,
                openIntent,
                pendingFlags,
                options.toBundle(),
            )
        } else {
            PendingIntent.getActivity(
                this,
                id + offerRequestOffset,
                openIntent,
                pendingFlags,
            )
        }
        val notification = NotificationCompat.Builder(this, channelId)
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
            NotificationManagerCompat.from(this).notify(id, notification)
            true
        } catch (error: SecurityException) {
            Log.w("WorkRest", "cannot show offer notification", error)
            false
        }
    }

    private fun setStrictBackgroundService(enabled: Boolean): Boolean {
        val intent = Intent(this, StrictModeService::class.java)
        return try {
            if (enabled) {
                intent.action = StrictModeService.ACTION_START
                ContextCompat.startForegroundService(this, intent)
            } else {
                stopService(intent)
            }
            true
        } catch (error: IllegalStateException) {
            Log.w("WorkRest", "cannot start strict background service", error)
            false
        } catch (error: SecurityException) {
            Log.w("WorkRest", "strict background service is not permitted", error)
            false
        }
    }

    /**
     * Держать экран включённым, пока приложение на переднем плане. Флаг живёт
     * на окне Activity и снимается системой, когда окно уходит в фон; повторный
     * вызов с тем же значением ничего не меняет.
     */
    private fun applyKeepScreenOn() {
        setKeepScreenOn(keepScreenOnRequested)
    }

    private fun setKeepScreenOn(enabled: Boolean) {
        keepScreenOnRequested = enabled
        val flag = WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON
        val flags = window.attributes.flags
        if (enabled) {
            if ((flags and flag) == 0) {
                window.addFlags(flag)
            }
        } else if ((flags and flag) != 0) {
            window.clearFlags(flag)
        }
    }

    private companion object {
        const val channelName = "work_rest/android"

        /// Сдвиг request code, чтобы PendingIntent уведомления не совпал с
        /// PendingIntent нажатия, созданным плагином для того же номера.
        const val offerRequestOffset = 100000

        /// Последнее запрошенное удержание экрана: переживает пересоздание
        /// Activity в том же процессе.
        var keepScreenOnRequested = false
    }
}
