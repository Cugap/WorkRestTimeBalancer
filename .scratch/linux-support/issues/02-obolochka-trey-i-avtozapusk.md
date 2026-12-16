# 02: Оболочка: трей, показ окна и XDG-автозапуск

**What to build:** `DesktopShell` и платформенные порты оболочки начинают
работать на Linux: трей через `tray_manager` с PNG-иконкой, проверка
доступности хоста StatusNotifier, сворачивание в трей только при доступном
трее, показ скрытого окна через канал `work_rest/desktop` и автозапуск через
XDG autostart. Windows-поведение не меняется.

**Why:** Это ядро десктопной интеграции Linux: без него нет трея, автозапуска
и возврата спрятанного окна. Проверка хоста трея защищает от невидимого окна в
сессиях без AppIndicator.

**Blocked by:** 01.

**Status:** done

## Возможности платформы

- [x] `DesktopPreferences` (и `DesktopShell`) получает признаки:
      - `isSupported` — десктопные интеграции доступны (Windows и Linux);
      - `supportsStrictMode` — строгий режим с удержанием окна (только
        Windows; на Linux `false`);
      - `trayAvailable` — трей доступен сейчас (Windows — `true`; Linux — по
        результату проверки хоста).
- [x] `DesktopShell` определяет платформу через подменяемый механизм (например,
      `defaultTargetPlatform`), чтобы тесты могли проверить обе платформы.
- [x] `setCloseToTray(true)` на Linux при недоступном трее возвращает `false`;
      `setLaunchAtStartup` работает независимо от доступности трея.
- [x] Признаки проброшены в `WorkRestApp`/экраны; существующие фейки в тестах
      обновлены так, чтобы Windows-тесты продолжали проходить.

## XDG-автозапуск

- [x] Реализация `AutostartPort` для Linux (например, `XdgAutostart`):
      - файл `work-rest-time-balancer.desktop` в `$XDG_CONFIG_HOME/autostart`,
        при отсутствии `XDG_CONFIG_HOME` — в `$HOME/.config/autostart`;
      - содержимое: `[Desktop Entry]`, `Type=Application`,
        `Name=WorkRestTimeBalancer`, `Exec="<абсолютный путь>"` (в кавычках;
        путь с пробелами экранируется по правилам Desktop Entry),
        `Terminal=false`, `X-GNOME-Autostart-enabled=true`;
      - `isEnabled()` отражает наличие файла; `setEnabled(true)` создаёт файл и
        возвращает фактическое состояние; `setEnabled(false)` удаляет файл и
        возвращает фактическое состояние;
      - если недоступны и `HOME`, и `XDG_CONFIG_HOME` — `setEnabled` возвращает
        `false`;
      - в конструктор можно подставить каталог/переменные окружения для тестов.
- [x] В композиции приложения (main) для Linux выбирается XDG-реализация, для
      Windows — прежний `RegistryAutostart`; поведение на Windows не меняется.
- [x] Как и раньше, при старте `DesktopShell.start()` приводит автозапуск к
      настройке `launchAtStartup` (создаёт или удаляет файл).
- [x] При входе в систему приложение стартует с обычным видимым окном (не
      прячется в трей).

## Трей и доступность хоста

- [x] Проверка хоста трея на Linux: в сессионном D-Bus вызывается
      `NameHasOwner('org.kde.StatusNotifierWatcher')` на
      `org.freedesktop.DBus` / `/org/freedesktop/DBus` через пакет `dbus`;
      `dbus` объявлен прямой зависимостью в `app/pubspec.yaml` (совместимая с
      уже зафиксированной в `pubspec.lock` версия). Любая ошибка, отказ или
      таймаут проверки → `false`. Для тестов проверка подменяется.
- [x] `DesktopShell.start()` на Linux:
      - сначала выясняет доступность трея;
      - если трея нет — не поднимает трей, не отправляет раннеру
        `setCloseToTray(true)`, `_closeToTray` остаётся `false`; автозапуск
        всё равно синхронизируется;
      - если трей доступен — после успешного `setIcon`/меню/подписки включает
        перехват закрытия (`setCloseToTray`) по настройке;
      - ошибка инициализации трея (например, не загрузилась иконка) также
        оставляет перехват закрытия выключенным и не роняет приложение.
- [x] Иконка трея на Linux — `assets/tray_icon.png`; ассет добавлен в
      `app/assets/` (PNG не меньше 64×64, из существующей иконки приложения) и
      объявлен в `flutter.assets`; на Windows по-прежнему используется
      `assets/tray_icon.ico`.
- [x] Пункты меню трея, `refresh()` при смене состояния, пункт «Выход» через
      `onExitRequested` и `dispose()` работают на Linux так же, как на Windows;
      при недоступном трее `refresh()` — no-op.

## Показ скрытого окна

- [x] `activateAppWindow()` (`app/lib/src/window_activation.dart`) на Linux
      вызывает `showWindow` канала `work_rest/desktop`; ошибки канала только
      логируются и не бросают исключение. На Windows-ветка FFI не меняется.
- [x] Пункт трея «Открыть приложение» и клик по уведомлению показывают скрытое
      окно (вызов идёт через существующие пути `_showWindow` и
      `_openRestScreen`).
- [x] `markUserOpened()` на Linux не приводит к необработанной ошибке (раннер
      отвечает успехом на этот метод).

## Проверка

- [x] Юнит-тесты `XdgAutostart`: создание файла с ожидаемым содержимым и
      кавычками, чтение, удаление, `XDG_CONFIG_HOME` и fallback на `HOME`,
      отсутствие окружения.
- [x] Тесты оболочки с фейковым хостом трея и фейковым каналом: недоступный
      трей → перехват закрытия не включается, автозапуск синхронизируется;
      доступный трей → включается по настройке; ошибка инициализации трея →
      закрытие не перехватывается; Linux-признаки `supportsStrictMode=false`,
      `trayAvailable`.
- [x] Существующие тесты Windows-поведения (`desktop_shell_test.dart` и
      смежные) проходят без ослабления проверок.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- Реальное поведение трея, D-Bus и показа окна в тестах не поднимается: пробы,
  канал и платформа подменяются фейками.
- На Linux `tray_manager` не сообщает клики по значку — меню открывает панель;
  пункты меню и `onTrayMenuItemClick` используются как раньше.
- 2026-12-16: реализовано. `DesktopPreferences` и `DesktopShell` получили
  `supportsStrictMode` (только Windows) и `trayAvailable` (Windows — `true`,
  Linux — по результату проверки хоста), `isSupported` теперь Windows и Linux.
  Платформа в `DesktopShell` задаётся необязательным `platform` или
  `defaultTargetPlatform`; для тестов есть швы `trayHostProbe` (проверка хоста)
  и `tray` (`TrayPort`, боевая `PlatformTray` поверх `tray_manager`).
  `WorkRestApp._windowHoldSupported` опирается на `supportsStrictMode`,
  `setHold` на Linux ничего не отправляет; фейки в существующих тестах
  дополнены новыми признаками без изменения Windows-ожиданий. Добавлен
  `XdgAutostart`: файл `work-rest-time-balancer.desktop` в
  `$XDG_CONFIG_HOME/autostart` или `$HOME/.config/autostart`, содержимое
  `[Desktop Entry]`, `Exec` в кавычках с экранированием по Desktop Entry,
  `isEnabled`/`setEnabled(true/false)` с фактическим состоянием и `false` без
  окружения; в конструктор подставляются окружение, каталог и путь. В `main()`
  автозапуск выбирает `defaultAutostart()` (XDG на Linux, реестр на Windows).
  `dbus` объявлен прямой зависимостью 0.8.0 (версия из `pubspec.lock`);
  `defaultTrayHostProbe` вызывает
  `NameHasOwner('org.kde.StatusNotifierWatcher')` на `org.freedesktop.DBus` /
  `/org/freedesktop/DBus` с таймаутом 2 с и любую ошибку считает `false`.
  `DesktopShell.start()` на Linux сначала проверяет хост, затем синхронизирует
  автозапуск; при отсутствии хоста или ошибке инициализации трея трей не
  поднимается, перехват закрытия выключен (`setCloseToTray(true)` не шлётся),
  при успехе трей получает `assets/tray_icon.png` (PNG 256×256 из
  существующей иконки, добавлен в `flutter.assets`), а `setCloseToTray`
  включается по настройке; Windows по-прежнему использует `.ico` и прежний
  порядок старта. `refresh()` при недоступном трее — no-op, `dispose()` снимает
  подписку и уничтожает только поднятый трей. `activateAppWindow()` на Linux
  вызывает `showWindow` канала `work_rest/desktop` с логированием ошибок,
  Windows-ветка FFI не менялась; открытие окна из меню трея и по клику на
  уведомление проверено тестами. Проверка: `.\check.ps1` — `core: OK`,
  `app: OK`; добавлены `xdg_autostart_test.dart`,
  `desktop_shell_linux_test.dart`, `window_activation_test.dart` и Linux-тест
  открытия окна по уведомлению. Реальные D-Bus, StatusNotifierItem, вход в
  систему с автозапуском и видимость окна после логина на Windows не
  проверить — это ручная проверка Linux-десктопа в тикете 08; C++ Linux-раннера
  тикет 02 не менял.
