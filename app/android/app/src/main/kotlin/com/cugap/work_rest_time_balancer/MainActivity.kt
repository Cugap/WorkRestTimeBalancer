package com.cugap.work_rest_time_balancer

import android.app.NotificationManager
import android.os.Build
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

    private companion object {
        const val channelName = "work_rest/android"
    }
}
