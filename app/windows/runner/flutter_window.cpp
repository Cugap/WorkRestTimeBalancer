#include "flutter_window.h"

#include <optional>

#include "flutter/generated_plugin_registrant.h"
#include "scheduled_notifications.h"

FlutterWindow::FlutterWindow(const flutter::DartProject& project)
    : project_(project) {}

FlutterWindow::~FlutterWindow() {}

bool FlutterWindow::OnCreate() {
  if (!Win32Window::OnCreate()) {
    return false;
  }

  RECT frame = GetClientArea();

  // The size here must match the window dimensions to avoid unnecessary surface
  // creation / destruction in the startup path.
  flutter_controller_ = std::make_unique<flutter::FlutterViewController>(
      frame.right - frame.left, frame.bottom - frame.top, project_);
  // Ensure that basic setup of the controller was successful.
  if (!flutter_controller_->engine() || !flutter_controller_->view()) {
    return false;
  }
  RegisterPlugins(flutter_controller_->engine());
  SetChildContent(flutter_controller_->view()->GetNativeWindow());

  desktop_channel_ =
      std::make_unique<flutter::MethodChannel<flutter::EncodableValue>>(
          flutter_controller_->engine()->messenger(), "work_rest/desktop",
          &flutter::StandardMethodCodec::GetInstance());
  desktop_channel_->SetMethodCallHandler(
      [this](const flutter::MethodCall<flutter::EncodableValue>& call,
             std::unique_ptr<flutter::MethodResult<flutter::EncodableValue>>
                 result) {
        if (call.method_name() == "setCloseToTray") {
          const auto* value = std::get_if<bool>(call.arguments());
          SetCloseToTray(value != nullptr && *value);
          result->Success();
          return;
        }
        if (call.method_name() == "setStrictHold") {
          const auto* value = std::get_if<bool>(call.arguments());
          SetStrictHold(value != nullptr && *value);
          result->Success();
          return;
        }
        if (call.method_name() == "markUserOpened") {
          MarkUserOpened();
          result->Success();
          return;
        }
        result->NotImplemented();
      });

  flutter_controller_->engine()->SetNextFrameCallback([&]() {
    this->Show();
  });

  // Flutter can complete the first frame before the "show window" callback is
  // registered. The following call ensures a frame is pending to ensure the
  // window is shown. It is a no-op if the first frame hasn't completed yet.
  flutter_controller_->ForceRedraw();

  return true;
}

void FlutterWindow::OnDestroy() {
  // Окно уничтожается — процесс завершается. Сворачивание в трей прячет окно,
  // не уничтожая его, поэтому сюда попадает только настоящий выход: устаревшие
  // toast'ы не должны пережить закрытие приложения.
  ClearAppNotifications();

  if (flutter_controller_) {
    flutter_controller_ = nullptr;
  }

  Win32Window::OnDestroy();
}

LRESULT
FlutterWindow::MessageHandler(HWND hwnd, UINT const message,
                              WPARAM const wparam,
                              LPARAM const lparam) noexcept {
  // Удержание строгого отдыха перехватывает сообщения до Flutter: встроенный
  // обработчик Flutter забирает WM_CLOSE как «закрыть приложение», и окно
  // отдыха завершилось бы по крестику или Alt+F4.
  if (strict_hold()) {
    LRESULT strict_result = 0;
    if (HandleStrictHoldMessage(hwnd, message, wparam, lparam,
                                &strict_result)) {
      return strict_result;
    }
  }

  // Windows завершает сеанс (выход из системы, перезагрузка, выключение):
  // процесс будет остановлен без штатного выхода из трея, поэтому раскладку
  // напоминаний снимаем сами. Windows хранит запланированные toast'ы в своём
  // расписании и доставляет их даже после перезагрузки, когда приложение уже
  // не запущено.
  if (message == WM_ENDSESSION && wparam != 0) {
    ClearAppNotifications();
  }

  // Give Flutter, including plugins, an opportunity to handle window messages.
  if (flutter_controller_) {
    std::optional<LRESULT> result =
        flutter_controller_->HandleTopLevelWindowProc(hwnd, message, wparam,
                                                      lparam);
    if (result) {
      return *result;
    }
  }

  switch (message) {
    case WM_FONTCHANGE:
      flutter_controller_->engine()->ReloadSystemFonts();
      break;
  }

  return Win32Window::MessageHandler(hwnd, message, wparam, lparam);
}
