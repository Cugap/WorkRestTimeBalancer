package com.cugap.work_rest_time_balancer

import android.app.AlarmManager
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.util.Log
import android.view.WindowManager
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
                                OfferNotifications.show(
                                    this@MainActivity,
                                    id,
                                    channelId,
                                    title,
                                    body,
                                    playSound,
                                ),
                            )
                        }
                    }
                    "scheduleTestOfferNotification" -> {
                        val args = call.arguments as? Map<*, *>
                        val id = (args?.get("id") as? Number)?.toInt()
                        val channelId = args?.get("channelId") as? String
                        val title = args?.get("title") as? String
                        val body = args?.get("body") as? String
                        val playSound = args?.get("playSound") as? Boolean ?: true
                        val delayMs = (args?.get("delayMs") as? Number)?.toLong()
                        if (
                            id == null || channelId == null || title == null ||
                            body == null || delayMs == null
                        ) {
                            result.error(
                                "bad_args",
                                "scheduleTestOfferNotification arguments are missing",
                                null,
                            )
                        } else {
                            result.success(
                                scheduleTestOfferNotification(
                                    id,
                                    channelId,
                                    title,
                                    body,
                                    playSound,
                                    delayMs,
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
     * Запланировать тестовое полноэкранное напоминание через будильник.
     *
     * Диагностика проверяет тот же нативный путь, что настоящее предложение:
     * BroadcastReceiver [TestOfferReceiver] показывает уведомление, созданное
     * общим билдером [OfferNotifications]. Без разрешения на точные будильники
     * тест всё равно сработает, но система может отложить его.
     */
    private fun scheduleTestOfferNotification(
        id: Int,
        channelId: String,
        title: String,
        body: String,
        playSound: Boolean,
        delayMs: Long,
    ): Boolean {
        val intent = Intent(this, TestOfferReceiver::class.java).apply {
            putExtra(OfferNotifications.extraId, id)
            putExtra(OfferNotifications.extraChannelId, channelId)
            putExtra(OfferNotifications.extraTitle, title)
            putExtra(OfferNotifications.extraBody, body)
            putExtra(OfferNotifications.extraPlaySound, playSound)
        }
        val pendingIntent = PendingIntent.getBroadcast(
            this,
            id + testRequestOffset,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
        val at = System.currentTimeMillis() + delayMs
        val alarms = getSystemService(AlarmManager::class.java)
        return try {
            if (
                Build.VERSION.SDK_INT >= Build.VERSION_CODES.S &&
                !alarms.canScheduleExactAlarms()
            ) {
                alarms.setAndAllowWhileIdle(
                    AlarmManager.RTC_WAKEUP,
                    at,
                    pendingIntent,
                )
            } else {
                alarms.setExactAndAllowWhileIdle(
                    AlarmManager.RTC_WAKEUP,
                    at,
                    pendingIntent,
                )
            }
            true
        } catch (error: SecurityException) {
            Log.w("WorkRest", "cannot schedule test offer notification", error)
            false
        }
    }

    /**
     * Запустить или остановить foreground-сервис строгого режима.
     *
     * На Android 12+ запуск foreground-сервиса из фона запрещён: в этом случае
     * возвращаем false, а оболочка повторит попытку при возврате в приложение.
     */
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

        /// Сдвиг request code тестового будильника: не пересекается ни с
        /// уведомлением предложения, ни с PendingIntent плагина.
        const val testRequestOffset = 200000

        /// Последнее запрошенное удержание экрана: переживает пересоздание
        /// Activity в том же процессе.
        var keepScreenOnRequested = false
    }
}
