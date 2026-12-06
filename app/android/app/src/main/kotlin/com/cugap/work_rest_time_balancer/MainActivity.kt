package com.cugap.work_rest_time_balancer

import android.app.NotificationManager
import android.os.Build
import android.view.WindowManager
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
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

    /**
     * Держать экран включённым, пока приложение на переднем плане. Флаг живёт
     * на окне Activity и снимается системой, когда окно уходит в фон; повторный
     * вызов с тем же значением ничего не меняет.
     */
    private fun setKeepScreenOn(enabled: Boolean) {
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
    }
}
