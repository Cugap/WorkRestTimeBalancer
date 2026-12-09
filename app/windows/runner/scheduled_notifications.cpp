#include "scheduled_notifications.h"

#include "app_user_model_id.h"

#include <roapi.h>

#include <windows.foundation.collections.h>
#include <windows.ui.notifications.h>
#include <wrl/client.h>
#include <wrl/wrappers/corewrappers.h>

namespace {

using Microsoft::WRL::ComPtr;
using Microsoft::WRL::Wrappers::HStringReference;
using namespace ABI::Windows::Foundation::Collections;
using namespace ABI::Windows::UI::Notifications;

// Снять ещё не показанные toast'ы. Идентификатор приходит из того же AUMID,
// что использует плагин уведомлений, поэтому снимается ровно его раскладка.
void RemoveScheduledToasts(IToastNotifier* notifier) {
  ComPtr<IVectorView<ScheduledToastNotification*>> scheduled;
  if (FAILED(notifier->GetScheduledToastNotifications(&scheduled))) {
    return;
  }
  unsigned int size = 0;
  if (FAILED(scheduled->get_Size(&size))) {
    return;
  }
  for (unsigned int index = 0; index < size; ++index) {
    ComPtr<IScheduledToastNotification> toast;
    if (FAILED(scheduled->GetAt(index, toast.GetAddressOf())) ||
        toast.Get() == nullptr) {
      continue;
    }
    notifier->RemoveFromSchedule(toast.Get());
  }
}

// Убрать уже показанные уведомления из центра уведомлений: после перезагрузки
// они так же устарели, как и запланированные. У неприпакованного приложения
// история очищается по AUMID — тем же вызовом, что делает плагин.
void ClearHistory(IToastNotificationManagerStatics* manager) {
  ComPtr<IToastNotificationManagerStatics2> manager2;
  if (FAILED(manager->QueryInterface(IID_PPV_ARGS(&manager2)))) {
    return;
  }
  ComPtr<IToastNotificationHistory> history;
  if (FAILED(manager2->get_History(&history))) {
    return;
  }
  history->ClearWithId(HStringReference(kAppUserModelId).Get());
}

void ClearNotificationsOnCurrentThread() {
  ComPtr<IToastNotificationManagerStatics> manager;
  if (FAILED(::RoGetActivationFactory(
          HStringReference(
              RuntimeClass_Windows_UI_Notifications_ToastNotificationManager)
              .Get(),
          IID_PPV_ARGS(&manager)))) {
    return;
  }
  // История очищается независимо от notifier: если создать notifier не
  // удастся, доставленные toast'ы всё равно должны исчезнуть.
  ClearHistory(manager.Get());
  ComPtr<IToastNotifier> notifier;
  if (FAILED(manager->CreateToastNotifierWithId(
          HStringReference(kAppUserModelId).Get(), &notifier))) {
    return;
  }
  RemoveScheduledToasts(notifier.Get());
}

// Работа идёт на отдельном потоке с MTA: к моменту завершения сеанса главный
// поток раннера — Main STA, и активация WinRT с него отвечает E_UNEXPECTED.
// Отдельный MTA-поток активирует уведомления стабильно; главный поток ждёт
// его не дольше двух секунд, чтобы не задерживать выключение компьютера.
DWORD WINAPI ClearThreadProc(void*) {
  const HRESULT init = ::CoInitializeEx(nullptr, COINIT_MULTITHREADED);
  ClearNotificationsOnCurrentThread();
  if (SUCCEEDED(init)) {
    ::CoUninitialize();
  }
  return 0;
}

}  // namespace

void ClearAppNotifications() {
  HANDLE thread =
      ::CreateThread(nullptr, 0, ClearThreadProc, nullptr, 0, nullptr);
  if (thread == nullptr) {
    return;
  }
  ::WaitForSingleObject(thread, 2000);
  ::CloseHandle(thread);
}
