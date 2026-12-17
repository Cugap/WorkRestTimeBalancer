#include "my_application.h"

#include <flutter_linux/flutter_linux.h>
#include <gdk/gdk.h>
#ifdef GDK_WINDOWING_X11
#include <gdk/gdkx.h>
#endif
#ifdef GDK_WINDOWING_WAYLAND
#include <gdk/gdkwayland.h>
#endif

#include <cstring>

#include "flutter/generated_plugin_registrant.h"

// Задержка проверки фокуса после gtk_window_present: активация асинхронна,
// а отдельного сигнала об отказе менеджера окон или композитора в GTK нет.
constexpr guint kActivationCheckMs = 300;

enum class DisplayKind { kX11, kWayland, kOther };

struct _MyApplication {
  GtkApplication parent_instance;
  char** dart_entrypoint_arguments;

  // Главное окно приложения и канал оболочки: Dart-код управляет закрытием
  // окна и просит показать его из трея или по клику на уведомление.
  GtkWindow* window;
  FlMethodChannel* desktop_channel;
  gboolean close_to_tray;

  // Окно было спрятано в трей закрытием крестиком и человек сам его ещё не
  // открывал: после строгого отдыха окно возвращается в трей.
  gboolean tray_hidden;

  // Удержание строгого отдыха включено: окно поверх всех, закрытие и
  // сворачивание перехватываются.
  gboolean strict_hold;

  // Состояние окна до удержания: возвращается после отдыха.
  gboolean saved_decorated;
  gboolean saved_maximized;
  gboolean saved_above;
  gboolean saved_sticky;
  gboolean saved_geometry_valid;
  gint saved_x;
  gint saved_y;
  gint saved_width;
  gint saved_height;

  // Последнее известное состояние «поверх всех» и липкости: геттеров
  // keep-above и sticky в GTK3 нет, поэтому признаки отслеживаются по
  // window-state-event и собственным установкам.
  gboolean window_above;
  gboolean window_sticky;

  // Отложенные операции удержания: возврат окна наверх и переподтверждение
  // состояния после сброса менеджером окон.
  guint hold_raise_idle_id;
  guint hold_reassert_idle_id;

  // Проверка, получило ли окно фокус после показа: при отказе на X11
  // выставляется urgency hint.
  guint activation_check_id;
  gboolean awaiting_activation;
};

G_DEFINE_TYPE(MyApplication, my_application, GTK_TYPE_APPLICATION)

// Called when first Flutter frame received.
static void first_frame_cb(MyApplication* self, FlView* view) {
  gtk_widget_show(gtk_widget_get_toplevel(GTK_WIDGET(view)));
}

// Тип GDK-дисплея: от него зависит, какие операции удержания доступны. Тип
// сессии в Dart не определяется, поэтому раннер выбирает ветку сам.
static DisplayKind window_display_kind(GtkWindow* window) {
  if (window == nullptr) {
    return DisplayKind::kOther;
  }
  GdkDisplay* display = gtk_widget_get_display(GTK_WIDGET(window));
  if (display == nullptr) {
    return DisplayKind::kOther;
  }
#ifdef GDK_WINDOWING_X11
  if (GDK_IS_X11_DISPLAY(display)) {
    return DisplayKind::kX11;
  }
#endif
#ifdef GDK_WINDOWING_WAYLAND
  if (GDK_IS_WAYLAND_DISPLAY(display)) {
    return DisplayKind::kWayland;
  }
#endif
  return DisplayKind::kOther;
}

static GdkWindowState window_gdk_state(GtkWindow* window) {
  GdkWindow* gdk_window = gtk_widget_get_window(GTK_WIDGET(window));
  if (gdk_window == nullptr) {
    return static_cast<GdkWindowState>(0);
  }
  return gdk_window_get_state(gdk_window);
}

// Объединение геометрий всех мониторов в координатах дисплея (пиксели
// приложения). Промежутки между мониторами входят в прямоугольник: окно
// удержания должно перекрыть рабочий стол целиком.
static gboolean monitor_union_geometry(GdkDisplay* display,
                                       GdkRectangle* out) {
  if (display == nullptr) {
    return FALSE;
  }
  const gint count = gdk_display_get_n_monitors(display);
  if (count <= 0) {
    return FALSE;
  }
  gboolean have = FALSE;
  gint min_x = 0;
  gint min_y = 0;
  gint max_x = 0;
  gint max_y = 0;
  for (gint i = 0; i < count; ++i) {
    GdkMonitor* monitor = gdk_display_get_monitor(display, i);
    if (monitor == nullptr) {
      continue;
    }
    GdkRectangle geometry = {0, 0, 0, 0};
    gdk_monitor_get_geometry(monitor, &geometry);
    if (geometry.width <= 0 || geometry.height <= 0) {
      continue;
    }
    const gint right = geometry.x + geometry.width;
    const gint bottom = geometry.y + geometry.height;
    if (!have) {
      min_x = geometry.x;
      min_y = geometry.y;
      max_x = right;
      max_y = bottom;
      have = TRUE;
    } else {
      min_x = MIN(min_x, geometry.x);
      min_y = MIN(min_y, geometry.y);
      max_x = MAX(max_x, right);
      max_y = MAX(max_y, bottom);
    }
  }
  if (!have) {
    return FALSE;
  }
  out->x = min_x;
  out->y = min_y;
  out->width = max_x - min_x;
  out->height = max_y - min_y;
  return out->width > 0 && out->height > 0;
}

static gboolean window_matches_geometry(GtkWindow* window,
                                        const GdkRectangle* target) {
  gint x = 0;
  gint y = 0;
  gint width = 0;
  gint height = 0;
  gtk_window_get_position(window, &x, &y);
  gtk_window_get_size(window, &width, &height);
  return x == target->x && y == target->y && width == target->width &&
         height == target->height;
}

// Проверка, получило ли окно фокус после показа: gtk_window_present
// асинхронный, а отдельного сигнала об отказе активации в GTK нет. Если фокус
// не пришёл, на X11 выставляется urgency hint; при активации он снимается в
// window_active_changed_cb.
static gboolean activation_check_cb(gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  self->activation_check_id = 0;
  GtkWindow* window = self->window;
  if (window == nullptr) {
    return G_SOURCE_REMOVE;
  }
  const gboolean should_check =
      self->strict_hold || self->awaiting_activation;
  self->awaiting_activation = FALSE;
  if (!should_check || window_display_kind(window) != DisplayKind::kX11) {
    return G_SOURCE_REMOVE;
  }
  GtkWidget* widget = GTK_WIDGET(window);
  if (!gtk_window_is_active(window) && gtk_widget_get_realized(widget) &&
      gtk_widget_get_visible(widget)) {
    gtk_window_set_urgency_hint(window, TRUE);
  }
  return G_SOURCE_REMOVE;
}

static void remove_activation_timer(MyApplication* self) {
  if (self->activation_check_id != 0) {
    g_source_remove(self->activation_check_id);
    self->activation_check_id = 0;
  }
}

static void cancel_activation_check(MyApplication* self) {
  remove_activation_timer(self);
  self->awaiting_activation = FALSE;
}

static void start_activation_check(MyApplication* self) {
  if (self->window == nullptr) {
    return;
  }
  remove_activation_timer(self);
  if (window_display_kind(self->window) != DisplayKind::kX11) {
    // Urgency hint на Wayland не применяется: ждать активацию незачем.
    self->awaiting_activation = FALSE;
    return;
  }
  self->activation_check_id =
      g_timeout_add(kActivationCheckMs, activation_check_cb, self);
}

static void cancel_hold_raise(MyApplication* self) {
  if (self->hold_raise_idle_id != 0) {
    g_source_remove(self->hold_raise_idle_id);
    self->hold_raise_idle_id = 0;
  }
}

// Снять все отложенные операции: они не привязаны к времени жизни окна.
static void cancel_pending_sources(MyApplication* self) {
  cancel_hold_raise(self);
  if (self->hold_reassert_idle_id != 0) {
    g_source_remove(self->hold_reassert_idle_id);
    self->hold_reassert_idle_id = 0;
  }
  cancel_activation_check(self);
}

// Растянуть окно удержания на объединение геометрий всех мониторов. На
// Wayland не вызывается: позиционирование и размер там задаёт композитор.
static void x11_apply_hold_geometry(GtkWindow* window) {
  GdkDisplay* display = gtk_widget_get_display(GTK_WIDGET(window));
  GdkRectangle geometry = {0, 0, 0, 0};
  if (!monitor_union_geometry(display, &geometry)) {
    return;
  }
  gtk_window_resize(window, geometry.width, geometry.height);
  gtk_window_move(window, geometry.x, geometry.y);
}

// Переподтвердить состояние удержания на X11: менеджер окон может сбросить
// геометрию, keep-above или липкость при сворачивании и возврате окна.
// Сеттеры вызываются только для недостающего состояния, чтобы не зациклить
// window-state-event.
static void x11_reassert_hold_state(MyApplication* self,
                                    gboolean force_geometry) {
  GtkWindow* window = self->window;
  if (window == nullptr ||
      window_display_kind(window) != DisplayKind::kX11) {
    return;
  }
  GdkDisplay* display = gtk_widget_get_display(GTK_WIDGET(window));
  GdkRectangle geometry = {0, 0, 0, 0};
  if (monitor_union_geometry(display, &geometry) &&
      (force_geometry || !window_matches_geometry(window, &geometry))) {
    gtk_window_resize(window, geometry.width, geometry.height);
    gtk_window_move(window, geometry.x, geometry.y);
  }
  const GdkWindowState state = window_gdk_state(window);
  if ((state & GDK_WINDOW_STATE_ABOVE) == 0) {
    gtk_window_set_keep_above(window, TRUE);
  }
  if ((state & GDK_WINDOW_STATE_STICKY) == 0) {
    gtk_window_stick(window);
  }
}

static gboolean hold_reassert_idle_cb(gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  self->hold_reassert_idle_id = 0;
  if (self->window != nullptr && self->strict_hold) {
    x11_reassert_hold_state(self, TRUE);
  }
  return G_SOURCE_REMOVE;
}

static void schedule_hold_reassert(MyApplication* self) {
  if (self->hold_reassert_idle_id != 0) {
    return;
  }
  self->hold_reassert_idle_id = g_idle_add(hold_reassert_idle_cb, self);
}

// Вернуть окно наверх, если его свернули или человек переключился на другое
// приложение. Отложенно, чтобы не менять состояние окна прямо из обработчика
// сигнала.
static gboolean hold_raise_idle_cb(gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  self->hold_raise_idle_id = 0;
  if (self->window == nullptr || !self->strict_hold) {
    return G_SOURCE_REMOVE;
  }
  GtkWindow* window = self->window;
  GtkWidget* widget = GTK_WIDGET(window);
  gtk_widget_show(widget);
  gtk_window_deiconify(window);
  if (window_display_kind(window) == DisplayKind::kX11) {
    x11_reassert_hold_state(self, TRUE);
  }
  start_activation_check(self);
  gtk_window_present(window);
  return G_SOURCE_REMOVE;
}

static void schedule_hold_raise(MyApplication* self) {
  if (self->hold_raise_idle_id != 0) {
    return;
  }
  self->hold_raise_idle_id = g_idle_add(hold_raise_idle_cb, self);
}

// Показать скрытое или свёрнутое окно. На Wayland композитор может не дать
// фокус: gtk_window_present — лучшее усилие, как и у остальных приложений.
// Признак tray_hidden не меняется: программный показ предложения не должен
// забывать, что окно было спрятано в трей. На X11 при отказе активации
// выставляется urgency hint, который снимается при активации окна.
static void show_app_window(MyApplication* self) {
  if (self->window == nullptr) {
    return;
  }
  gtk_widget_show(GTK_WIDGET(self->window));
  gtk_window_deiconify(self->window);
  self->awaiting_activation = TRUE;
  start_activation_check(self);
  gtk_window_present(self->window);
}

// Сохранить прежнее состояние окна для возврата после удержания.
// Вызывается только при входе в удержание, поэтому повторные вызовы его не
// затирают.
static void save_window_state(MyApplication* self) {
  GtkWindow* window = self->window;
  self->saved_decorated = gtk_window_get_decorated(window);
  self->saved_maximized = gtk_window_is_maximized(window);
  const GdkWindowState state = window_gdk_state(window);
  if ((state & GDK_WINDOW_STATE_MAXIMIZED) != 0) {
    self->saved_maximized = TRUE;
  }
  // Геттеров keep-above и sticky в GTK3 нет: берём отслеживаемые признаки,
  // которые обновляются по window-state-event и нашим установкам.
  self->saved_above = self->window_above;
  self->saved_sticky = self->window_sticky;
  gint x = 0;
  gint y = 0;
  gint width = 0;
  gint height = 0;
  gtk_window_get_position(window, &x, &y);
  gtk_window_get_size(window, &width, &height);
  self->saved_x = x;
  self->saved_y = y;
  self->saved_width = width;
  self->saved_height = height;
  self->saved_geometry_valid = width > 0 && height > 0;
}

static void enter_strict_hold_x11(MyApplication* self) {
  GtkWindow* window = self->window;
  GtkWidget* widget = GTK_WIDGET(window);
  save_window_state(self);

  // Развёрнутое окно менеджер окон не двигает и не растягивает: сначала
  // снимаем развёрнутость, а геометрию переподтвердим, когда состояние
  // сбросится (window_state_cb).
  if (self->saved_maximized) {
    gtk_window_unmaximize(window);
  }
  // Без рамки и заголовка: на GNOME set_decorated(FALSE) скрывает и
  // GtkHeaderBar. Если окно спрятано в трей, снимаем декор до показа.
  gtk_window_set_decorated(window, FALSE);
  if (!gtk_widget_get_visible(widget)) {
    gtk_widget_show(widget);
  }
  gtk_window_deiconify(window);
  gtk_window_set_keep_above(window, TRUE);
  self->window_above = TRUE;
  gtk_window_stick(window);
  self->window_sticky = TRUE;
  x11_apply_hold_geometry(window);
  start_activation_check(self);
  gtk_window_present(window);
}

static void enter_strict_hold_wayland(MyApplication* self) {
  GtkWindow* window = self->window;
  GtkWidget* widget = GTK_WIDGET(window);
  save_window_state(self);
  if (!gtk_widget_get_visible(widget)) {
    gtk_widget_show(widget);
  }
  gtk_window_deiconify(window);
  // Wayland не даёт keep-above, липкости и позиционирования: полноэкранный
  // режим на текущем мониторе — лучшее, что доступно.
  gtk_window_fullscreen(window);
  gtk_window_present(window);
}

static void enter_strict_hold(MyApplication* self) {
  if (window_display_kind(self->window) == DisplayKind::kX11) {
    enter_strict_hold_x11(self);
  } else {
    enter_strict_hold_wayland(self);
  }
}

// Вернуть окно туда, где оно было до предложения, или показать его на
// экране рабочего дня. Свёрнутое состояние не восстанавливаем: после отдыха
// окно остаётся видимым (как на Windows).
static void restore_window_after_hold(MyApplication* self) {
  GtkWindow* window = self->window;
  GtkWidget* widget = GTK_WIDGET(window);
  if (self->tray_hidden) {
    // До предложения окно было спрятано в трей и человек сам его не открывал:
    // возвращаем окно в трей.
    gtk_widget_hide(widget);
    return;
  }
  gtk_widget_show(widget);
  gtk_window_deiconify(window);
}

static void exit_strict_hold_x11(MyApplication* self) {
  GtkWindow* window = self->window;

  gtk_window_set_urgency_hint(window, FALSE);
  gtk_window_set_keep_above(window, self->saved_above);
  self->window_above = self->saved_above;
  if (self->saved_sticky) {
    gtk_window_stick(window);
  } else {
    gtk_window_unstick(window);
  }
  self->window_sticky = self->saved_sticky;
  gtk_window_set_decorated(window, self->saved_decorated);

  if (self->saved_maximized) {
    // Позиция и размер, снятые у развёрнутого окна, — это его развёрнутые
    // границы, а не обычная геометрия: возвращаем развёрнутость.
    gtk_window_maximize(window);
  } else {
    gtk_window_unmaximize(window);
    if (self->saved_geometry_valid) {
      gtk_window_resize(window, self->saved_width, self->saved_height);
      gtk_window_move(window, self->saved_x, self->saved_y);
    }
  }

  restore_window_after_hold(self);
}

static void exit_strict_hold_wayland(MyApplication* self) {
  GtkWindow* window = self->window;
  // Keep-above, липкость, декор, позиционирование и urgency на Wayland не
  // применяются. Размер и размещение композитор восстанавливает сам после
  // выхода из полноэкранного режима.
  gtk_window_unfullscreen(window);
  if (self->saved_maximized) {
    gtk_window_maximize(window);
  } else {
    gtk_window_unmaximize(window);
  }
  restore_window_after_hold(self);
}

static void exit_strict_hold(MyApplication* self) {
  cancel_pending_sources(self);
  if (window_display_kind(self->window) == DisplayKind::kX11) {
    exit_strict_hold_x11(self);
  } else {
    exit_strict_hold_wayland(self);
  }
}

// Включить или снять удержание строгого отдыха. Повторный вызов с тем же
// значением идемпотентен; ошибки платформы — лучшее усилие и не срывают
// отдых.
static void set_strict_hold(MyApplication* self, gboolean hold) {
  if (self->window == nullptr || self->strict_hold == hold) {
    return;
  }
  // Состояние меняется до операций с окном: события, пришедшие во время
  // смены режима, уже должны видеть новый режим.
  self->strict_hold = hold;
  if (hold) {
    enter_strict_hold(self);
  } else {
    exit_strict_hold(self);
  }
}

// Перехват закрытия окна: во время удержания крестик и Alt+F4 ничего не
// делают; иначе при включённом сворачивании в трей окно прячется и остаётся
// живым, а без него закрывается штатно, как в шаблоне Flutter.
static gboolean window_delete_cb(GtkWidget* widget,
                                 GdkEvent* /*event*/,
                                 gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  if (self->window != GTK_WINDOW(widget)) {
    return FALSE;
  }
  if (self->strict_hold) {
    // Удержание важнее сворачивания в трей: окно отдыха не прячется и не
    // закрывается.
    return TRUE;
  }
  if (!self->close_to_tray) {
    return FALSE;
  }
  self->tray_hidden = TRUE;
  gtk_widget_hide(widget);
  return TRUE;
}

// Состояние окна изменил менеджер окон или композитор. Во время удержания
// сворачивание возвращает окно, а сброшенные менеджером флаги и геометрия
// переподтверждаются. Возвращаем FALSE, чтобы GtkWindow сам обновил
// состояние.
static gboolean window_state_cb(GtkWidget* widget,
                                GdkEventWindowState* event,
                                gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  if (self->window != GTK_WINDOW(widget)) {
    return FALSE;
  }
  if ((event->changed_mask & GDK_WINDOW_STATE_ABOVE) != 0) {
    self->window_above =
        (event->new_window_state & GDK_WINDOW_STATE_ABOVE) != 0;
  }
  if ((event->changed_mask & GDK_WINDOW_STATE_STICKY) != 0) {
    self->window_sticky =
        (event->new_window_state & GDK_WINDOW_STATE_STICKY) != 0;
  }
  if (!self->strict_hold) {
    return FALSE;
  }
  const gboolean iconified =
      ((event->changed_mask & GDK_WINDOW_STATE_ICONIFIED) != 0) &&
      ((event->new_window_state & GDK_WINDOW_STATE_ICONIFIED) != 0);
  if (iconified) {
    // Окно свернули при удержании: возвращаем его на экран. На Wayland
    // iconified не приходит, но попытка безвредна.
    schedule_hold_raise(self);
  }
  if (window_display_kind(self->window) == DisplayKind::kX11) {
    const gboolean above_dropped =
        ((event->changed_mask & GDK_WINDOW_STATE_ABOVE) != 0) &&
        ((event->new_window_state & GDK_WINDOW_STATE_ABOVE) == 0);
    const gboolean sticky_dropped =
        ((event->changed_mask & GDK_WINDOW_STATE_STICKY) != 0) &&
        ((event->new_window_state & GDK_WINDOW_STATE_STICKY) == 0);
    const gboolean maximized_cleared =
        ((event->changed_mask & GDK_WINDOW_STATE_MAXIMIZED) != 0) &&
        ((event->new_window_state & GDK_WINDOW_STATE_MAXIMIZED) == 0);
    if (!iconified &&
        (above_dropped || sticky_dropped || maximized_cleared)) {
      schedule_hold_reassert(self);
    }
  }
  return FALSE;
}

// Окно активировалось или потеряло фокус. При удержании потеря фокуса
// возвращает окно наверх (отложенно), а активация снимает urgency hint.
static void window_active_changed_cb(GObject* object,
                                     GParamSpec* /*pspec*/,
                                     gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  if (self->window == nullptr || G_OBJECT(self->window) != object) {
    return;
  }
  GtkWindow* window = self->window;
  if (gtk_window_is_active(window)) {
    cancel_activation_check(self);
    cancel_hold_raise(self);
    if (window_display_kind(window) == DisplayKind::kX11) {
      gtk_window_set_urgency_hint(window, FALSE);
      if (self->strict_hold) {
        x11_reassert_hold_state(self, FALSE);
      }
    }
    return;
  }
  if (self->strict_hold) {
    schedule_hold_raise(self);
  }
}

// Окно уничтожено штатным закрытием: забываем указатель и состояние, чтобы
// запоздалый вызов канала или таймер не трогали освобождённый виджет.
static void window_destroy_cb(GtkWidget* widget, gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  if (self->window != GTK_WINDOW(widget)) {
    return;
  }
  cancel_pending_sources(self);
  self->window = nullptr;
  self->strict_hold = FALSE;
  self->tray_hidden = FALSE;
  self->window_above = FALSE;
  self->window_sticky = FALSE;
  self->saved_decorated = FALSE;
  self->saved_maximized = FALSE;
  self->saved_above = FALSE;
  self->saved_sticky = FALSE;
  self->saved_geometry_valid = FALSE;
  self->saved_x = 0;
  self->saved_y = 0;
  self->saved_width = 0;
  self->saved_height = 0;
}

// Канал work_rest/desktop повторяет контракт Windows-раннера: оболочка шлёт
// одни и те же методы на обеих платформах.
static void desktop_method_call_cb(FlMethodChannel* /*channel*/,
                                   FlMethodCall* method_call,
                                   gpointer user_data) {
  MyApplication* self = MY_APPLICATION(user_data);
  g_autoptr(FlMethodResponse) response = nullptr;
  const gchar* method = fl_method_call_get_name(method_call);

  if (strcmp(method, "setCloseToTray") == 0) {
    FlValue* args = fl_method_call_get_args(method_call);
    gboolean enabled = FALSE;
    if (args != nullptr && fl_value_get_type(args) == FL_VALUE_TYPE_BOOL) {
      enabled = fl_value_get_bool(args);
    }
    self->close_to_tray = enabled;
    response = FL_METHOD_RESPONSE(fl_method_success_response_new(nullptr));
  } else if (strcmp(method, "setStrictHold") == 0) {
    FlValue* args = fl_method_call_get_args(method_call);
    gboolean hold = FALSE;
    if (args != nullptr && fl_value_get_type(args) == FL_VALUE_TYPE_BOOL) {
      hold = fl_value_get_bool(args);
    }
    set_strict_hold(self, hold);
    response = FL_METHOD_RESPONSE(fl_method_success_response_new(nullptr));
  } else if (strcmp(method, "showWindow") == 0) {
    show_app_window(self);
    response = FL_METHOD_RESPONSE(fl_method_success_response_new(nullptr));
  } else if (strcmp(method, "markUserOpened") == 0) {
    // Человек сам открыл приложение: после следующего строгого отдыха окно
    // останется на экране рабочего дня, а не вернётся в трей.
    self->tray_hidden = FALSE;
    response = FL_METHOD_RESPONSE(fl_method_success_response_new(nullptr));
  } else {
    response = FL_METHOD_RESPONSE(fl_method_not_implemented_response_new());
  }

  g_autoptr(GError) error = nullptr;
  if (!fl_method_call_respond(method_call, response, &error)) {
    g_warning("Failed to send response: %s", error->message);
  }
}

// Регистрация канала до запуска Dart-кода: обработчики готовы к первому
// вызову оболочки.
static void create_desktop_channel(MyApplication* self, FlView* view) {
  FlEngine* engine = fl_view_get_engine(view);
  FlBinaryMessenger* messenger = fl_engine_get_binary_messenger(engine);
  g_autoptr(FlStandardMethodCodec) codec = fl_standard_method_codec_new();
  self->desktop_channel =
      fl_method_channel_new(messenger, "work_rest/desktop",
                            FL_METHOD_CODEC(codec));
  fl_method_channel_set_method_call_handler(
      self->desktop_channel, desktop_method_call_cb, self, nullptr);
}

// Implements GApplication::activate.
static void my_application_activate(GApplication* application) {
  MyApplication* self = MY_APPLICATION(application);
  GtkWindow* window =
      GTK_WINDOW(gtk_application_window_new(GTK_APPLICATION(application)));
  self->window = window;
  g_signal_connect(window, "delete-event", G_CALLBACK(window_delete_cb), self);
  g_signal_connect(window, "window-state-event", G_CALLBACK(window_state_cb),
                   self);
  g_signal_connect(window, "notify::is-active",
                   G_CALLBACK(window_active_changed_cb), self);
  g_signal_connect(window, "destroy", G_CALLBACK(window_destroy_cb), self);

  // Use a header bar when running in GNOME as this is the common style used
  // by applications and is the setup most users will be using (e.g. Ubuntu
  // desktop).
  // If running on X and not using GNOME then just use a traditional title bar
  // in case the window manager does more exotic layout, e.g. tiling.
  // If running on Wayland assume the header bar will work (may need changing
  // if future cases occur).
  gboolean use_header_bar = TRUE;
#ifdef GDK_WINDOWING_X11
  GdkScreen* screen = gtk_window_get_screen(window);
  if (GDK_IS_X11_SCREEN(screen)) {
    const gchar* wm_name = gdk_x11_screen_get_window_manager_name(screen);
    if (g_strcmp0(wm_name, "GNOME Shell") != 0) {
      use_header_bar = FALSE;
    }
  }
#endif
  if (use_header_bar) {
    GtkHeaderBar* header_bar = GTK_HEADER_BAR(gtk_header_bar_new());
    gtk_widget_show(GTK_WIDGET(header_bar));
    gtk_header_bar_set_title(header_bar, "work_rest_time_balancer");
    gtk_header_bar_set_show_close_button(header_bar, TRUE);
    gtk_window_set_titlebar(window, GTK_WIDGET(header_bar));
  } else {
    gtk_window_set_title(window, "work_rest_time_balancer");
  }

  gtk_window_set_default_size(window, 1280, 720);

  g_autoptr(FlDartProject) project = fl_dart_project_new();
  fl_dart_project_set_dart_entrypoint_arguments(
      project, self->dart_entrypoint_arguments);

  FlView* view = fl_view_new(project);
  GdkRGBA background_color;
  // Background defaults to black, override it here if necessary, e.g. #00000000
  // for transparent.
  gdk_rgba_parse(&background_color, "#000000");
  fl_view_set_background_color(view, &background_color);
  gtk_widget_show(GTK_WIDGET(view));
  gtk_container_add(GTK_CONTAINER(window), GTK_WIDGET(view));

  // Show the window when Flutter renders.
  // Requires the view to be realized so we can start rendering.
  g_signal_connect_swapped(view, "first-frame", G_CALLBACK(first_frame_cb),
                           self);

  // Канал окна регистрируется до realize: движок стартует там, и Dart-код
  // должен сразу видеть обработчики канала.
  create_desktop_channel(self, view);

  gtk_widget_realize(GTK_WIDGET(view));

  fl_register_plugins(FL_PLUGIN_REGISTRY(view));

  gtk_widget_grab_focus(GTK_WIDGET(view));
}

// Implements GApplication::local_command_line.
static gboolean my_application_local_command_line(GApplication* application,
                                                  gchar*** arguments,
                                                  int* exit_status) {
  MyApplication* self = MY_APPLICATION(application);
  // Strip out the first argument as it is the binary name.
  self->dart_entrypoint_arguments = g_strdupv(*arguments + 1);

  g_autoptr(GError) error = nullptr;
  if (!g_application_register(application, nullptr, &error)) {
    g_warning("Failed to register: %s", error->message);
    *exit_status = 1;
    return TRUE;
  }

  g_application_activate(application);
  *exit_status = 0;

  return TRUE;
}

// Implements GApplication::startup.
static void my_application_startup(GApplication* application) {
  // MyApplication* self = MY_APPLICATION(object);

  // Perform any actions required at application startup.

  G_APPLICATION_CLASS(my_application_parent_class)->startup(application);
}

// Implements GApplication::shutdown.
static void my_application_shutdown(GApplication* application) {
  // MyApplication* self = MY_APPLICATION(object);

  // Perform any actions required at application shutdown.

  G_APPLICATION_CLASS(my_application_parent_class)->shutdown(application);
}

// Implements GObject::dispose.
static void my_application_dispose(GObject* object) {
  MyApplication* self = MY_APPLICATION(object);
  cancel_pending_sources(self);
  g_clear_object(&self->desktop_channel);
  g_clear_pointer(&self->dart_entrypoint_arguments, g_strfreev);
  self->window = nullptr;
  G_OBJECT_CLASS(my_application_parent_class)->dispose(object);
}

static void my_application_class_init(MyApplicationClass* klass) {
  G_APPLICATION_CLASS(klass)->activate = my_application_activate;
  G_APPLICATION_CLASS(klass)->local_command_line =
      my_application_local_command_line;
  G_APPLICATION_CLASS(klass)->startup = my_application_startup;
  G_APPLICATION_CLASS(klass)->shutdown = my_application_shutdown;
  G_OBJECT_CLASS(klass)->dispose = my_application_dispose;
}

static void my_application_init(MyApplication* self) {}

MyApplication* my_application_new() {
  // Set the program name to the application ID, which helps various systems
  // like GTK and desktop environments map this running application to its
  // corresponding .desktop file. This ensures better integration by allowing
  // the application to be recognized beyond its binary name.
  g_set_prgname(APPLICATION_ID);

  return MY_APPLICATION(g_object_new(my_application_get_type(),
                                     "application-id", APPLICATION_ID, "flags",
                                     G_APPLICATION_NON_UNIQUE, nullptr));
}
