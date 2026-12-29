# Сборка `.app` для macOS

Здесь — скрипты поставки macOS. Все macOS-Сборки собираются на Linux
кросс-публикацией `dotnet publish` (инвариант ADR-0015/0016): macOS-раннер,
`sips`, `iconutil` и Xcode не нужны.

## Файлы

- `build_app_bundle.sh` — собирает `WorkRestTimeBalancer.app` из результата
  `dotnet publish` и упаковывает zip. Только копирование, `Info.plist` и `zip`;
  зависимостей нет (нужны `bash`, `zip`, `python3` — все есть на ubuntu-раннере).
- `make_icns.py` — генератор `AppIcon.icns` из PNG-мастера (Pillow). Запускается
  локально; сгенерированный `AppIcon.icns` закоммичен в
  `src/WorkRestTimeBalancer.App/Assets/`, поэтому CI не нужен Pillow — CI только
  копирует файл.

## Как собрать бандл

```bash
export PATH="$HOME/.dotnet:$PATH"

dotnet publish src/WorkRestTimeBalancer.Desktop/WorkRestTimeBalancer.Desktop.csproj \
  -c Release -f net10.0 -r osx-arm64 --self-contained true -o dist/macos/publish-arm64

build/macos/build_app_bundle.sh \
  --publish-dir dist/macos/publish-arm64 \
  --output-dir dist/release \
  --version 2.1.0 \
  --build-number 42 \
  --rid osx-arm64
```

Результат: `dist/release/work_rest_time_balancer-2.1.0-build.42-macos-arm64.zip`.
Для `osx-x64` — те же команды с `-r osx-x64` и `--rid osx-x64`
(архив `…-macos-x64.zip`). Именование архивов — как у Windows/Linux в
`.github/workflows/check.yml`; вызывающая сторона (job `build-macos`, тикет 07)
передаёт `--version` из `Directory.Build.props` и `--build-number` из
`GITHUB_RUN_NUMBER`.

Что делает скрипт:

- `WorkRestTimeBalancer.app/Contents/{MacOS,Resources}`;
- вся self-contained публикация — в `Contents/MacOS`, бинарнику
  `work_rest_time_balancer` выставлен `+x`;
- `Contents/Info.plist`: `CFBundleIdentifier = com.cugap.work-rest-time-balancer`,
  `CFBundleName = WorkRestTimeBalancer`, `CFBundleExecutable =
  work_rest_time_balancer`, `CFBundleIconFile = AppIcon`, `LSUIElement = false`,
  `CFBundleShortVersionString` = версия, `CFBundleVersion` = номер сборки;
- `Contents/Resources/AppIcon.icns`;
- zip `zip -X -r` — в корне ровно `WorkRestTimeBalancer.app`, без `__MACOSX`,
  исполняемый бит сохранён;
- самопроверка: корень архива, `+x` бинарника (zip `external_attr`), валидность
  и ключи `Info.plist` через `plistlib`.

Бандл unsigned: Gatekeeper на первом запуске требует right-click → Open (та же
модель, что Windows без Authenticode).

## Иконка

```bash
python3 build/macos/make_icns.py   # нужен Pillow
```

Мастер — `src/WorkRestTimeBalancer.App/Assets/tray_icon.png` (256×256, RGBA).
Отклонение от формулировки спеки: спека называет мастером `app_icon.png`
(Android), но он 48×48 — слишком мал для иконки Dock; `ic_launcher.png` —
192×192 и в палитре. `tray_icon.png` — крупнейший и без квантования; это тот же
логотип. Размеры 512 и 1024 — апскейл из 256 (LANCZOS). Контейнер `.icns`
хранит PNG-потоки напрямую в типах `ic11`/`ic07`/`ic08`/`ic09`/`ic10`
(32/128/256/512/1024) — macOS читает такой контейнер без конвертации.

## Данные приложения

Приложение пишет документ в
`~/Library/Application Support/WorkRestTimeBalancer`: на macOS
`Environment.SpecialFolder.ApplicationData` возвращает `~/Library/Application
Support` (реализация — `NSSearchPathForDirectoriesInDomains(NSApplicationSupport
Directory)` в `Environment.GetFolderPathCore.Unix.cs`, ветка `#if TARGET_OSX`
рантайма .NET), а `Program.ResolveAppDataDirectory` добавляет имя приложения.
Кода под это не писалось — поведение есть у рантайма.
