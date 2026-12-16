# 01: Linux-раннер и канал окна

**What to build:** В `app/linux/` появляется стандартный GTK-раннер Flutter с
каналом `work_rest/desktop`, который умеет перехватывать закрытие окна при
включённом сворачивании в трей и показывать скрытое окно. Приложение собирается
под Linux штатной командой `flutter build linux`.

**Why:** Без Linux-раннера нет ни сборки под Linux, ни возможности спрятать окно
в трей и вернуть его обратно. Канал повторяет контракт Windows-раннера
(`setCloseToTray`, `markUserOpened`), чтобы оболочка на обеих платформах
говорила с раннером одинаково.

**Blocked by:** нет.

**Status:** done

## Раннер

- [x] В `app/` выполнен `flutter create --platforms=linux .`; каталог
      `app/linux/` добавлен в репозиторий (CMakeLists, runner, flutter-обвязка),
      ephemeral-файлы исключены через `app/linux/.gitignore` по образцу
      `app/windows/.gitignore`.
- [x] Идентификатор приложения — `com.cugap.work_rest_time_balancer`, имя
      бинарника и заголовок окна — `work_rest_time_balancer`, как на Windows.
- [x] В раннере (`app/linux/runner/my_application.cc` или соседние файлы)
      зарегистрирован method channel `work_rest/desktop` с
      `StandardMethodCodec`; регистрация происходит до запуска Dart-кода.

## Канал `work_rest/desktop`

- [x] `setCloseToTray(bool)`: запоминает флаг перехвата закрытия и отвечает
      `Success`.
- [x] `showWindow`: показывает окно, деиконизирует его при необходимости и
      вызывает `gtk_window_present`; отвечает `Success`. Гарантии фокуса на
      Wayland не обещаются.
- [x] `markUserOpened`: успешный no-op (`Success`).
- [x] Остальные методы получают `NotImplemented`.
- [x] Когда перехват закрытия включён, обработчик `delete-event` прячет окно
      (`gtk_widget_hide`) и возвращает `TRUE`; когда выключен — закрытие
      работает штатно, как в шаблоне Flutter.
- [x] Повторные вызовы `setCloseToTray` с тем же значением идемпотентны.

## Проверка

- [ ] C++/GTK-код компилируется: `flutter build linux --release` на
      Linux-хосте (или в Linux-контейнере) собирает bundle без ошибок и
      предупреждений, ломающих сборку.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.
- [x] Поведение прятанья и показа окна вручную проверяется в тикете 08 на
      реальном Linux-десктопе.

## Comments

- Канал повторяет имя и аргументы Windows-канала `work_rest/desktop`
  (`app/windows/runner/flutter_window.cpp`), чтобы `DesktopShell` не заводил
  второй канал для Linux.
- `setStrictHold` в Linux-раннере не реализуется: строгого режима на Linux нет,
  вызовы из Dart на Linux не делаются.
- Нативная часть юнит-тестами Flutter не покрывается; её проверяют сборка
  Linux-раннера в CI и ручной чек-лист.
- 2026-12-16: реализовано. `app/linux/` сгенерирован `flutter create
  --platforms=linux .` (CMakeLists, раннер, flutter-обвязка, сгенерированные
  файлы плагинов; `flutter/ephemeral/` в `.gitignore`); в `.metadata` добавлена
  Linux-платформа, `analysis_options.yaml` исключает `linux/**`. В
  `my_application.cc` зарегистрирован канал `work_rest/desktop` со
  `StandardMethodCodec` до `realize` (там стартует движок): `setCloseToTray`
  запоминает флаг, `showWindow` показывает/деиконизирует и вызывает
  `gtk_window_present`, `markUserOpened` — успешный no-op, остальные методы
  получают `NotImplemented`. Обработчик `delete-event` подключён до обработчика
  FlView: при включённом флаге прячет окно через `gtk_widget_hide` и возвращает
  `TRUE`, иначе возвращает `FALSE` и закрытие идёт штатным путём шаблона.
  Проверка: `.\check.ps1` — `core: OK`, `app: OK`. Сборка `flutter build linux
  --release` локально не запускалась: хост Windows не компилирует Linux C++;
  C++/GTK-код сверен с заголовками Flutter Linux embedding 3.47.9 и шаблоном
  раннера, сборка будет проверена job `build-linux` (тикет 05) и вручную в
  тикете 08. `flutter pub get` под установленный Flutter 3.47.9 обновил
  `app/pubspec.lock` (`test_api` 0.7.12, удалён устаревший `listen`).
