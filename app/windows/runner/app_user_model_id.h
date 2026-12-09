#ifndef RUNNER_APP_USER_MODEL_ID_H_
#define RUNNER_APP_USER_MODEL_ID_H_

// Идентификатор приложения для Windows (AUMID): один для ярлыка в меню «Пуск»
// (notification_shortcut.cpp) и для снятия toast'ов (scheduled_notifications.cpp).
// Должен совпадать с WindowsInitializationSettings.appUserModelId в
// app/lib/src/notifications/rest_notification_platform.dart.
inline constexpr wchar_t kAppUserModelId[] = L"Com.Cugap.WorkRestTimeBalancer";

#endif  // RUNNER_APP_USER_MODEL_ID_H_
