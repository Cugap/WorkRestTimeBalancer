#ifndef RUNNER_WIN32_WINDOW_H_
#define RUNNER_WIN32_WINDOW_H_

#include <windows.h>

#include <functional>
#include <memory>
#include <string>

// A class abstraction for a high DPI-aware Win32 Window. Intended to be
// inherited from by classes that wish to specialize with custom
// rendering and input handling
class Win32Window {
 public:
  struct Point {
    unsigned int x;
    unsigned int y;
    Point(unsigned int x, unsigned int y) : x(x), y(y) {}
  };

  struct Size {
    unsigned int width;
    unsigned int height;
    Size(unsigned int width, unsigned int height)
        : width(width), height(height) {}
  };

  Win32Window();
  virtual ~Win32Window();

  // Creates a win32 window with |title| that is positioned and sized using
  // |origin| and |size|. New windows are created on the default monitor. Window
  // sizes are specified to the OS in physical pixels, hence to ensure a
  // consistent size this function will scale the inputted width and height as
  // as appropriate for the default monitor. The window is invisible until
  // |Show| is called. Returns true if the window was created successfully.
  bool Create(const std::wstring& title, const Point& origin, const Size& size);

  // Show the current window. Returns true if the window was successfully shown.
  bool Show();

  // Release OS resources associated with window.
  void Destroy();

  // Inserts |content| into the window tree.
  void SetChildContent(HWND content);

  // Returns the backing Window handle to enable clients to set icon and other
  // window properties. Returns nullptr if the window has been destroyed.
  HWND GetHandle();

  // If true, closing this window will quit the application.
  void SetQuitOnClose(bool quit_on_close);

  // Если true, закрытие окна прячет его вместо завершения приложения: ритм и
  // напоминания продолжаются, а окно возвращается из трея.
  void SetCloseToTray(bool close_to_tray);

  // Включить или снять удержание строгого отдыха: безрамочное окно на весь
  // виртуальный рабочий стол поверх всех, закрытие и сворачивание
  // перехватываются. Повторный вызов с тем же значением ничего не делает.
  void SetStrictHold(bool strict_hold);

  // Человек сам открыл приложение из трея: после следующего строгого отдыха
  // окно останется на экране рабочего дня, а не вернётся в трей.
  void MarkUserOpened();

  // Return a RECT representing the bounds of the current client area.
  RECT GetClientArea();

 protected:
  // Processes and route salient window messages for mouse handling,
  // size change and DPI. Delegates handling of these to member overloads that
  // inheriting classes can handle.
  virtual LRESULT MessageHandler(HWND window,
                                 UINT const message,
                                 WPARAM const wparam,
                                 LPARAM const lparam) noexcept;

  // Перехват сообщений, пока идёт удержание строгого отдыха. Возвращает true,
  // если сообщение обработано и передавать его дальше (в том числе Flutter)
  // не нужно. Вызывается и здесь, и в FlutterWindow::MessageHandler до Flutter:
  // встроенный обработчик иначе забирает WM_CLOSE и завершает приложение.
  bool HandleStrictHoldMessage(HWND window,
                               UINT const message,
                               WPARAM const wparam,
                               LPARAM const lparam,
                               LRESULT* result) noexcept;

  // Удержание строгого отдыха включено.
  bool strict_hold() const { return strict_hold_; }

  // Called when CreateAndShow is called, allowing subclass window-related
  // setup. Subclasses should return false if setup fails.
  virtual bool OnCreate();

  // Called when Destroy is called.
  virtual void OnDestroy();

 private:
  friend class WindowClassRegistrar;

  // OS callback called by message pump. Handles the WM_NCCREATE message which
  // is passed when the non-client area is being created and enables automatic
  // non-client DPI scaling so that the non-client area automatically
  // responds to changes in DPI. All other messages are handled by
  // MessageHandler.
  static LRESULT CALLBACK WndProc(HWND const window,
                                  UINT const message,
                                  WPARAM const wparam,
                                  LPARAM const lparam) noexcept;

  // Retrieves a class instance pointer for |window|
  static Win32Window* GetThisFromHandle(HWND const window) noexcept;

  // Update the window frame's theme to match the system theme.
  static void UpdateTheme(HWND const window);

  // Перевести окно в режим удержания и обратно. Сохраняют и возвращают
  // размещение, стиль и видимость, поэтому вызываются только парой.
  void EnterStrictHold(HWND window);
  void ExitStrictHold(HWND window);

  // Вернуть окно наверх, если человек переключился на другое приложение.
  // Отказ Windows в активации не считается ошибкой.
  static void RaiseStrictHoldWindow(HWND window);

  // Растянуть Flutter-содержимое на клиентскую область после смены стиля.
  void ResizeChildToClient(HWND window);

  bool quit_on_close_ = false;

  // Прятать окно вместо закрытия (настройка «сворачивать в трей»).
  bool close_to_tray_ = false;

  // Окно было спрятано в трей и человек ещё не открыл его сам. Предложение
  // строгого режима показывает окно, но не сбрасывает этот признак: после
  // отдыха окно должно вернуться туда, где было до предложения.
  bool tray_hidden_ = false;

  // Удержание строгого отдыха включено: окно поверх всех, закрытие и
  // сворачивание перехвачены.
  bool strict_hold_ = false;

  // Состояние окна до удержания: возвращается после отдыха.
  WINDOWPLACEMENT saved_placement_ = {};
  bool saved_placement_valid_ = false;
  LONG_PTR saved_style_ = 0;
  LONG_PTR saved_ex_style_ = 0;
  bool saved_visible_ = false;

  // window handle for top level window.
  HWND window_handle_ = nullptr;

  // window handle for hosted content.
  HWND child_content_ = nullptr;
};

#endif  // RUNNER_WIN32_WINDOW_H_
