# Сборка, проверка и CI нового стека

Сборка решения .NET (Avalonia UI + C#/.NET 10) в `src/` и `tests/`.
Стек и ограничения поставки — [ADR-0015](adr/0015-avalonia-ui-i-net-kak-stek.md),
[ADR-0016](adr/0016-macos-kak-celevaya-platforma.md) и
[спецификация миграции](../.scratch/avalonia-migration/spec.md).

## Структура решения

- `WorkRestTimeBalancer.slnx` в корне включает все проекты:
  `src/WorkRestTimeBalancer.Core`, `src/WorkRestTimeBalancer.App`,
  `src/WorkRestTimeBalancer.Desktop`, `src/WorkRestTimeBalancer.Android`,
  `tests/WorkRestTimeBalancer.Core.Tests`, `tests/WorkRestTimeBalancer.App.Tests`.
- `Directory.Build.props` — общие свойства: `TargetFramework=net10.0` по
  умолчанию (Desktop переопределяет на `net10.0;net10.0-windows10.0.19041.0`,
  Android — на `net10.0-android`), `Nullable=enable`,
  `ImplicitUsings=enable`, `LangVersion=latest`,
  `TreatWarningsAsErrors=true`, единое место версии `<Version>` и явные
  `PublishAot`, `PublishReadyToRun`, `PublishTrimmed`, `PublishSingleFile` =
  `false`.
- `Directory.Packages.props` — централизованные версии NuGet-пакетов
  (Avalonia 12.2.2, CommunityToolkit.Mvvm 8.4.2, xUnit 2.9.3 / xUnit v3
  3.2.2, xunit.runner.visualstudio 4.0.2, Microsoft.NET.Test.Sdk 18.13.0 и
  др.).
- `global.json` — закрепляет .NET SDK `10.0.405`
  (`rollForward: latestPatch`).
- `.editorconfig` — кодировка UTF-8, переводы строк LF, отступы (4 пробела
  для C#, 2 для XML/XAML/YAML/Markdown) и предпочтения стиля и именования
  C#; стилевые правила заданы с уровнем `suggestion`, чтобы не конфликтовать
  с `TreatWarningsAsErrors`.

## Требования к окружению

| Компонент | Версия | Примечание |
|---|---|---|
| .NET SDK | 10.0.405 (runtime 10.0.16) | закреплён в `global.json` |
| Android workload | `android`, Microsoft.Android.Sdk 36.1.135 | `dotnet workload install android` |
| JDK | OpenJDK 21 (Microsoft OpenJDK 21.0.13.1) | поддерживаются 17–21; JDK 25 падает с XA0030 |
| Android SDK | cmdline-tools, platform `android-36`, build-tools `36.0.0` | `ANDROID_HOME` и `ANDROID_SDK_ROOT` |

JDK, Android SDK и workload нужны и для проверки: решение включает
Android-голову, и `dotnet restore`/`dotnet build` решения используют
Android workload. Для десктопа MSVC, GTK, CMake и ninja не нужны:
Windows-цель кросс-публикуется с Linux благодаря `EnableWindowsTargeting=true`,
macOS-цели — кросс-публикацией `-r osx-arm64`/`osx-x64` без macOS-раннера
(ADR-0016).

Локальный пример (Linux-хост, как в spike): JDK 21 в `~/tools/jdk21`,
Android SDK в `~/tools/android-sdk`; .NET SDK в `~/.dotnet`:

```bash
export JAVA_HOME="$HOME/tools/jdk21"
export ANDROID_HOME="$HOME/tools/android-sdk"
export ANDROID_SDK_ROOT="$ANDROID_HOME"
export PATH="$JAVA_HOME/bin:$ANDROID_HOME/platform-tools:$HOME/.dotnet:$PATH"

dotnet workload install android
"$ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager" \
  --install 'platforms;android-36' 'build-tools;36.0.0'
```

## Проверка

Единственная команда проверки из корня решения:

```bash
dotnet test --nologo
```

Она собирает проекты (анализаторы и `TreatWarningsAsErrors=true` через
сборку) и запускает оба набора тестов xUnit: `Core.Tests` (294 теста) и
`App.Tests` (408 тестов, Avalonia.Headless.XUnit; дисплей, X11 и Wayland не
нужны). PowerShell-обвязка не используется; команда одинаково работает на
Linux и Windows.

## Сборка (publish)

Поставка — self-contained папка x64 для Windows/Linux, `.app`-бандл для
macOS и универсальный APK для Android; без Native AOT, ReadyToRun, trimming и
single-file. Ограничения
заданы явно в `Directory.Build.props`; для Android дополнительно отключены
`RunAOTCompilation` и `AndroidEnableProfiledAot` (иначе Release-сборка
Android включает Mono AOT и linker). Все команды выполняются на Linux;
Windows-цель кросс-публикуется без Windows-хоста и MSVC благодаря
`EnableWindowsTargeting=true`, macOS-цели — кросс-публикацией с Linux без
macOS-раннера (Path B из ADR-0016).

### Linux (x64)

```bash
dotnet publish src/WorkRestTimeBalancer.Desktop/WorkRestTimeBalancer.Desktop.csproj \
  -c Release -f net10.0 -r linux-x64 --self-contained true -o dist/release/linux-x64
```

Результат — `dist/release/linux-x64/` с исполняемым файлом
`work_rest_time_balancer` и библиотеками: около 106 МиБ (архив `tar.gz`
~46,4 МБ). Запускается без установленного .NET. В Релизе CI упаковывает
содержимое папки в `work_rest_time_balancer/` внутри `linux-x64.tar.gz`.

Для запуска нужны системные библиотеки (не входят в поставку):

- glibc ≥ 2.27 (максимальная требуемая версия символов в бинарниках;
  сборка релиза идёт на `ubuntu-22.04` с glibc 2.35);
- X11: `libX11.so.6`, `libXext.so.6`, `libXi.so.6`, `libXrandr.so.2`,
  `libXcursor.so.1`, `libICE.so.6`, `libSM.so.6` — или Wayland:
  `libwayland-client.so.0`, `libwayland-cursor.so.0`,
  `libwayland-egl.so.1`, `libxkbcommon.so.0`;
- Skia: `libfontconfig.so.1`, `libfreetype.so.6`, `libexpat.so.1`,
  `libpng16.so.16`, `libz.so.1`, `libbz2.so.1.0`;
- базовые: `libstdc++.so.6`, `libgcc_s.so.1`, `libc.so.6`.

На обычных Ubuntu-десктопах это пакеты `libx11-6`, `libxext6`, `libxi6`,
`libxrandr2`, `libxcursor1`, `libice6`, `libsm6`, `libfontconfig1`,
`libfreetype6`, `libxkbcommon0`, `libwayland-client0`, `libwayland-cursor0`,
`libwayland-egl1`. Проверено на Ubuntu 26.04 (GNOME/Wayland); бинарники
требуют glibc не ниже 2.27, поэтому совместимы с Ubuntu 22.04 (glibc 2.35).

### Windows (x64, кросс-публикация с Linux)

```bash
dotnet publish src/WorkRestTimeBalancer.Desktop/WorkRestTimeBalancer.Desktop.csproj \
  -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -o dist/release/win-x64
```

Результат — `dist/release/win-x64/` с `work_rest_time_balancer.exe` и
библиотеками: около 233 МиБ (архив `zip` ~81,4 МБ). Ни Windows-хост, ни
MSVC не нужны. Целевая ОС — Windows 10 (сборка 10.0.19041) и Windows 11.
В Релизе CI упаковывает содержимое папки в `work_rest_time_balancer/` внутри
`windows-x64.zip`.

### macOS (arm64 и x64, кросс-публикация с Linux)

```bash
dotnet publish src/WorkRestTimeBalancer.Desktop/WorkRestTimeBalancer.Desktop.csproj \
  -c Release -f net10.0 -r osx-arm64 --self-contained true -o dist/release/osx-arm64

build/macos/build_app_bundle.sh \
  --publish-dir dist/release/osx-arm64 \
  --output-dir dist/release \
  --version 2.1.0 \
  --build-number 42 \
  --rid osx-arm64
```

Результат — `dist/release/work_rest_time_balancer-<version>-build.<n>-macos-arm64.zip`,
в корне архива — `WorkRestTimeBalancer.app`: вся self-contained публикация в
`Contents/MacOS` (бинарник с `+x`), `Contents/Info.plist` и
`Contents/Resources/AppIcon.icns`. Для Intel — `-r osx-x64` и `--rid osx-x64`
(архив `…-macos-x64.zip`). Ни macOS-раннера, ни Xcode не нужны: Avalonia.Native
и Skia приходят из runtime-паков по RID; `net10.0-macos` и workload `macos` не
используются, иначе `dotnet test` на Linux не собрал бы решение (Path B из
ADR-0016). Бандл unsigned — как Windows без Authenticode. Скрипт и генератор
иконки — в [`build/macos/README.md`](../build/macos/README.md).

### Android

```bash
dotnet publish src/WorkRestTimeBalancer.Android/WorkRestTimeBalancer.Android.csproj \
  -c Release -f net10.0-android -o dist/release/android
```

Результат — `dist/release/android/com.cugap.work_rest_time_balancer.apk` и
`com.cugap.work_rest_time_balancer-Signed.apk`: универсальный APK для
`armeabi-v7a`, `arm64-v8a` и `x86_64`, около 98 МБ каждый (каталог ~187 МиБ),
без trimming и AOT. Три ABI заданы в `RuntimeIdentifiers`
(`android-arm;android-arm64;android-x64`): 32-битный ARM (`armeabi-v7a`)
сохранён для обновления с Flutter 1.4.0 на 32-битных устройствах.
`applicationId` — `com.cugap.work_rest_time_balancer`; локально без
upload-ключа APK подписан отладочным ключом (`CN=Android Debug`);
релизная подпись upload-ключом выполняется в CI (ADR-0010), а ассет в Релизе
называется `work_rest_time_balancer-<version>-build.<run_number>-android.apk`.

## Версия

Единственный источник версии — `<Version>` в `Directory.Build.props`: сейчас
`2.1.0`. От этого значения автоматически берутся версии
.NET-сборок и `ApplicationDisplayVersion` Android; менять версию нужно только
здесь. Android `versionCode` — `ApplicationVersion` (по умолчанию `1`; в
Релизе — `run_number` workflow `Check`).

## CI

`.github/workflows/check.yml` — workflow `Check` (имя менять нельзя:
`run_number` закреплён за Android `versionCode` и номером сборки, ADR-0009):

- запуск на `pull_request` и `push` (в любую ветку) при изменениях
  релизно-значимых путей: `src/**`, `tests/**` и инфраструктуры решения
  (`WorkRestTimeBalancer.slnx`, `Directory.Build.props`, `Directory.Packages.props`,
  `global.json`); в `pull_request.paths` дополнительно входит `.github/**`,
  чтобы изменения workflow и CI проверялись на PR. Push с изменениями только в
  `.github/**` (CI-only, dependabot) workflow не запускает и Релиз не создаёт.
  Также вручную через `workflow_dispatch`; Релиз собирается только на `main`
  (push или `workflow_dispatch`), на остальных ветках выполняются только
  проверки;
- job `check` (`ubuntu-latest`) и smoke-job `check-windows` (`windows-latest`)
  — `dotnet test --nologo` (сборка с анализаторами и
  `TreatWarningsAsErrors`, оба набора тестов); `windows-latest` Сборок
  не производит и от него не зависит публикация;
- гейт `approve` (`environment: release`) после `check` — одно подтверждение на
  запуск до подписи Android и до публикации;
- на push в `main` и `workflow_dispatch` на `main` — параллельные сборки на
  Linux-раннерах: `build-android` (`ubuntu-latest`, подпись upload-ключом из
  секретов `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`,
  `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`), `build-windows`
  (`ubuntu-latest`, кросс-публикация `win-x64`), `build-linux` (`ubuntu-22.04`
  ради glibc 2.35) и `build-macos` (`ubuntu-latest`, кросс-публикация
  `osx-arm64` и `osx-x64` и собрание `.app` скриптом `build/macos/
  build_app_bundle.sh`); каждый job упаковывает и загружает готовые файлы
  Сборки как artifact GitHub Actions;
- job `release` на `ubuntu-latest` скачивает готовые файлы четырёх Сборок, считает
  `SHA256SUMS.txt`, создаёт тег и Релиз `v<version>+build.<run_number>` с
  ассетами `work_rest_time_balancer-<version>-build.<run_number>-android.apk`,
  `...-windows-x64.zip`, `...-linux-x64.tar.gz`, `...-macos-arm64.zip`,
  `...-macos-x64.zip` и `SHA256SUMS.txt`;
- права `contents: read` у проверки и сборок, `contents: write` только у
  `release`; контракт Релиза и секретов — в [README](../README.md#релизы) и
  ADR-0009/0010/0014.
