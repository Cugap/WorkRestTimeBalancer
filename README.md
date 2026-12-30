# WorkRestTimeBalancer

Приложение для баланса работы и отдыха в течение рабочего дня для Android, Windows, Linux и macOS.

Версия 2.0.0 — перенос Flutter-версии 1.4.0 на Avalonia UI + C#/.NET 10: экраны, тексты и поведение перенесены 1:1. Редизайн UI и перепроектирование ядра остаются отдельными будущими этапами и в эту версию не входят. Версия 2.1.0 добавляет macOS четвёртой целевой платформой ([ADR-0016](./docs/adr/0016-macos-kak-celevaya-platforma.md)).

## Структура

- `src/WorkRestTimeBalancer.Core` — чистое C#-ядро без Avalonia: рабочий день, правила ритма, ротация упражнений, формат документа `formatVersion: 1` и экспорт/импорт.
- `src/WorkRestTimeBalancer.App` — общий Avalonia UI, ViewModels, порты и логика оболочки: экраны, тексты, уведомления, строгий режим, диагностика. Без платформенного кода.
- `src/WorkRestTimeBalancer.Desktop` — голова Windows, Linux и macOS: трей, системные уведомления, автозапуск, single instance, файловые диалоги, удержание окна, JSON-хранилище в каталоге данных приложения.
- `src/WorkRestTimeBalancer.Android` — голова Android: Activity, каналы и уведомления, точные будильники, foreground-сервис строгого режима, приёмники загрузки и будильников, пробуждение экрана.
- `tests/WorkRestTimeBalancer.Core.Tests` — 294 теста ядра (xUnit), контракт паритета с Dart-ядром 1.4.0.
- `tests/WorkRestTimeBalancer.App.Tests` — 408 тестов оболочки и экранов (xUnit + Avalonia.Headless.XUnit; дисплей, X11 и Wayland не нужны).
- `WorkRestTimeBalancer.slnx` — решение, включающее все проекты `src/` и `tests/`.
- `Directory.Build.props` — общие свойства сборки: `net10.0` по умолчанию, `Nullable`, `ImplicitUsings`, `LangVersion`, `TreatWarningsAsErrors=true`, единое место версии `<Version>` и явные `PublishAot`, `PublishReadyToRun`, `PublishTrimmed`, `PublishSingleFile` = `false`.
- `Directory.Packages.props` — централизованные версии NuGet-пакетов (Avalonia 12.2.2, CommunityToolkit.Mvvm 8.4.2, xUnit, `Tmds.DBus.Protocol` и др.).
- `global.json` — закрепляет .NET SDK `10.0.405` (`rollForward: latestPatch`).
- `.editorconfig` — кодировка UTF-8, LF, отступы и предпочтения стиля/именования C# (стилевые правила — `suggestion`, сборка остаётся с `TreatWarningsAsErrors=true`).
- `docs/` — ADR в [`docs/adr/`](./docs/adr), сборка в [`docs/build.md`](./docs/build.md), чек-листы ручной проверки в [`docs/agents/`](./docs/agents).
- `.scratch/` — спецификации и тикеты.

Подробности — в [AGENTS.md](./AGENTS.md), [GLOSSARY.md](./GLOSSARY.md), [`docs/adr/`](./docs/adr), [`docs/build.md`](./docs/build.md) и [спецификации миграции](./.scratch/avalonia-migration/spec.md).

## Требования к окружению

| Что | Версия и зачем |
| --- | --- |
| .NET SDK | `10.0.405` (runtime 10.0.16), закреплён в `global.json`; нужен для проверки и всех сборок |
| Android workload | `android`, Microsoft.Android.Sdk 36.1.135: `dotnet workload install android` |
| JDK | OpenJDK 21 (Microsoft OpenJDK 21.0.13.1); поддерживаются 17–21, JDK 25 падает с `XA0030`; задайте `JAVA_HOME` |
| Android SDK | cmdline-tools, платформа `android-36`, `build-tools;36.0.0`; задайте `ANDROID_HOME` и `ANDROID_SDK_ROOT` |
| Desktop-сборка | MSVC, GTK, CMake и ninja **не нужны**: Windows-цель (`win-x64`) и macOS-цели (`osx-arm64`, `osx-x64`) кросс-публикуются с Linux, Linux-цель собирается там же |
| Linux-запуск | x86_64, glibc ≥ 2.27; системные библиотеки X11/Wayland и Skia (см. [«Сборка → Linux»](#linux-x64)) |
| macOS-запуск | Apple Silicon (`arm64`) или Intel (`x64`); бандл unsigned — Gatekeeper требует ручного снятия карантина (см. [«Установка → macOS»](#macos)) |

Android-тулчейн нужен и для `dotnet test`: решение включает Android-голову, и `dotnet restore`/`dotnet build` решения используют Android workload. Подробный пример локального окружения и установка компонентов Android SDK — в [`docs/build.md`](./docs/build.md#требования-к-окружению):

```bash
export JAVA_HOME="$HOME/tools/jdk21"
export ANDROID_HOME="$HOME/tools/android-sdk"
export ANDROID_SDK_ROOT="$ANDROID_HOME"
export PATH="$JAVA_HOME/bin:$ANDROID_HOME/platform-tools:$HOME/.dotnet:$PATH"

dotnet workload install android
"$ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager" \
  --install 'platforms;android-36' 'build-tools;36.0.0'
```

## Разработка

Единственная команда проверки — из корня репозитория:

```bash
dotnet test --nologo
```

Она собирает все проекты решения (анализаторы и `TreatWarningsAsErrors=true` действуют через сборку) и запускает оба набора тестов xUnit: `Core.Tests` и `App.Tests`. Команда одинаково работает на Linux и Windows; PowerShell-обвязка не нужна. Перед запуском должны быть выполнены [требования к окружению](#требования-к-окружению), включая Android-тулчейн.

Если нужно разобраться в одном наборе тестов, можно запустить его отдельно, но полной проверкой считается только `dotnet test` из корня:

```bash
dotnet test tests/WorkRestTimeBalancer.Core.Tests/WorkRestTimeBalancer.Core.Tests.csproj
dotnet test tests/WorkRestTimeBalancer.App.Tests/WorkRestTimeBalancer.App.Tests.csproj
```

## Сборка

Собираются четыре платформы: Android, Windows, Linux и macOS; iOS выведен из MVP
([ADR-0006](./docs/adr/0006-bez-ios-v-mvp.md)), Linux добавлен третьей целевой платформой
([ADR-0012](./docs/adr/0012-linux-kak-celevaya-platforma.md)), macOS — четвёртой
([ADR-0016](./docs/adr/0016-macos-kak-celevaya-platforma.md)). Все четыре Сборки собираются на
Linux-хосте; Windows-цель кросс-публикуется с Linux без Windows-хоста и MSVC благодаря
`EnableWindowsTargeting=true`, macOS-цели — кросс-публикацией `-r osx-arm64`/`osx-x64` без
macOS-раннера и без `net10.0-macos` (Path B из ADR-0016). Поставка — self-contained папка x64 для
Windows и Linux, `.app`-бандл для macOS и универсальный APK для Android, без Native AOT,
ReadyToRun, trimming и single-file (значения явно зафиксированы в `Directory.Build.props`; у
Android дополнительно отключены `RunAOTCompilation` и `AndroidEnableProfiledAot`).

Версия приложения — единственное поле `<Version>` в `Directory.Build.props`; сейчас это `2.1.0`.
Менять версию нужно только там. Android `versionName` берётся из `<Version>`, `versionCode` в
Релизе — из `github.run_number` (см. [«Релизы»](#релизы)).

### Linux (x64)

```bash
dotnet publish src/WorkRestTimeBalancer.Desktop/WorkRestTimeBalancer.Desktop.csproj \
  -c Release -f net10.0 -r linux-x64 --self-contained true -o dist/release/linux-x64
```

Результат — `dist/release/linux-x64/` с исполняемым файлом `work_rest_time_balancer` и
библиотеками: около 106 МиБ (архив `tar.gz` ~46,4 МБ). Запускается без установленного .NET.
Папка Сборки переносится целиком: рядом с бинарником лежат библиотеки и файлы рантайма.

Для запуска нужны системные библиотеки (в поставку не входят):

- glibc ≥ 2.27 (максимальная требуемая версия символов в бинарниках; Сборка Релиза идёт на
  `ubuntu-22.04` с glibc 2.35);
- X11: `libX11.so.6`, `libXext.so.6`, `libXi.so.6`, `libXrandr.so.2`, `libXcursor.so.1`,
  `libICE.so.6`, `libSM.so.6` — или Wayland: `libwayland-client.so.0`,
  `libwayland-cursor.so.0`, `libwayland-egl.so.1`, `libxkbcommon.so.0`;
- Skia: `libfontconfig.so.1`, `libfreetype.so.6`, `libexpat.so.1`, `libpng16.so.16`, `libz.so.1`,
  `libbz2.so.1.0`;
- базовые: `libstdc++.so.6`, `libgcc_s.so.1`, `libc.so.6`.

На обычных Ubuntu-десктопах это пакеты `libx11-6`, `libxext6`, `libxi6`, `libxrandr2`,
`libxcursor1`, `libice6`, `libsm6`, `libfontconfig1`, `libfreetype6`, `libxkbcommon0`,
`libwayland-client0`, `libwayland-cursor0`, `libwayland-egl1`. Только x86_64; ARM64 и
дистрибутивы с glibc старше 2.27 не поддерживаются.

### Windows (x64, кросс-публикация с Linux)

```bash
dotnet publish src/WorkRestTimeBalancer.Desktop/WorkRestTimeBalancer.Desktop.csproj \
  -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -o dist/release/win-x64
```

Результат — `dist/release/win-x64/` с `work_rest_time_balancer.exe` и библиотеками: около 233 МиБ
(архив `zip` ~81,4 МБ). Ни Windows-хост, ни MSVC не нужны. Целевая ОС — Windows 10 (сборка
10.0.19041) и Windows 11; `.exe` и соседние DLL и файлы рантайма копируются только папкой
целиком.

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

Результат — `dist/release/work_rest_time_balancer-<version>-build.<n>-macos-arm64.zip`, в корне
архива — `WorkRestTimeBalancer.app` (вся self-contained публикация в `Contents/MacOS`, бит
исполняемости сохранён). Для Intel — те же команды с `-r osx-x64` и `--rid osx-x64` (архив
`…-macos-x64.zip`). Ни macOS-раннера, ни Xcode не нужны: Avalonia.Native и Skia приходят из
runtime-паков по RID (Path B из [ADR-0016](./docs/adr/0016-macos-kak-celevaya-platforma.md)).
Бандл unsigned — как Windows без Authenticode. Подробности — в
[`build/macos/README.md`](./build/macos/README.md).

### Android

```bash
dotnet publish src/WorkRestTimeBalancer.Android/WorkRestTimeBalancer.Android.csproj \
  -c Release -f net10.0-android -o dist/release/android
```

Результат — `dist/release/android/com.cugap.work_rest_time_balancer.apk` и
`com.cugap.work_rest_time_balancer-Signed.apk`: универсальный APK для `armeabi-v7a`, `arm64-v8a`
и `x86_64`, около 98 МБ каждый (каталог ~187 МиБ), без trimming и AOT. 32-битный ARM
(`armeabi-v7a`) сохранён, чтобы обновляться с Flutter 1.4.0 на 32-битных устройствах.
`applicationId` — `com.cugap.work_rest_time_balancer`, `minSdk` 24, `targetSdk` 36. Локально без
upload-ключа APK подписывается отладочным ключом (`CN=Android Debug`); Релизный APK в CI
подписывается upload-ключом (см. [«Секреты GitHub и ключ подписи»](#секреты-github-и-ключ-подписи)).

Полное описание окружения и команд — в [`docs/build.md`](./docs/build.md).

## Релизы

**Релиз** — это [Сборка](#сборка), опубликованная в
[GitHub Releases](https://github.com/Cugap/WorkRestTimeBalancer/releases): тег,
автоматические заметки и файлы для Android, Windows, Linux и macOS. Публикует Релизы workflow
[`.github/workflows/check.yml`](./.github/workflows/check.yml) с именем `Check`; папка `dist/` —
это ещё не Релиз. Термины «Релиз» и «Сборка» различаются в [GLOSSARY.md](./GLOSSARY.md).

### Когда создаётся Релиз

- На PR и push в не-`main` ветки workflow выполняет только проверку: `dotnet test` на Linux и
  smoke-проверку `dotnet test` на `windows-latest`. Сборок и Релиза нет.
- Push-триггер ограничен релизно-значимыми путями: `src/**`, `tests/**` и инфраструктура
  решения (`WorkRestTimeBalancer.slnx`, `Directory.Build.props`, `Directory.Packages.props`,
  `global.json`). Релиз создаётся после push в `main` с изменениями в этих путях, когда job
  `check` завершился зелёным. Push, меняющий только `.github/**` (например, `dependabot.yml` или
  сам workflow), `docs/**` или `.scratch/**`, workflow не запускает и Релиз не создаёт;
  изменения workflow и CI проверяются на PR (`pull_request` дополнительно включает `.github/**`)
  или вручную через `workflow_dispatch` (см. ниже).
- После зелёного `check` запрашивается одно подтверждение на гейте `approve`
  (`environment: release`): оно нужно до подписи Android-APK и до публикации. Сборки четырёх
  платформ идут параллельными job'ами на Linux-раннерах: `build-android` (`ubuntu-latest`),
  `build-windows` (`ubuntu-latest`, кросс-публикация `win-x64`), `build-linux` (`ubuntu-22.04`
  ради glibc 2.35) и `build-macos` (`ubuntu-latest`, кросс-публикация `osx-arm64` и `osx-x64`).
  `build-windows`, `build-linux` и `build-macos` стартуют сразу после `check`, а
  `build-android` ждёт подтверждения, потому что подписывает APK upload-ключом. Job `release`
  (`ubuntu-latest`) только скачивает готовые файлы четырёх Сборок, считает `SHA256SUMS.txt` и
  публикует Релиз. `windows-latest` используется только для smoke-проверки `dotnet test` без
  Сборок. Красный `check` Релиз не выпускает. Подробнее о схеме — в
  [ADR-0014](./docs/adr/0014-parallelnaya-sborka-v-ci.md) и [ADR-0016](./docs/adr/0016-macos-kak-celevaya-platforma.md).

Вручную — Actions → Check → Run workflow на ветке `main` (`workflow_dispatch`). Проверка,
подтверждение и сборка четырёх платформ проходят заново, а Релиз получает новый номер сборки.
Ручной запуск нужен, если автоматический не сработал, для перевыпуска или для проверки
изменений в самом workflow; на другой ветке `workflow_dispatch` выполняет только проверки
(`dotnet test` на Linux и smoke на `windows-latest`).

Если подряд приходит несколько push в `main`, выполняющийся Релиз не обрывается: правило
concurrency стоит на job'е `release`, GitHub оставляет только самый свежий ожидающий запуск,
поэтому промежуточный push может остаться без Релиза.

### Версия, номер сборки и тег

- Версия для людей — поле `<Version>` в
  [`Directory.Build.props`](./Directory.Build.props) — меняется вручную в PR, когда это нужно.
  Формат — `x.y.z` (например, `2.0.0`). Это единственный источник версии: от него берутся версии
  .NET-сборок и Android `versionName`.
- Номер сборки — `github.run_number`: он монотонно растёт, не требует хранения состояния и
  становится Android `versionCode` (`ApplicationVersion`).
- Тег и заголовок Релиза — `v<version>+build.<run_number>`, например
  `v2.0.0+build.42` для версии `2.0.0` и 42-го запуска workflow. Build metadata в semver
  отличает повторные релизы одной версии.

Номер сборки обязан только расти: Android не установит APK, у которого `versionCode` меньше уже
установленного. `run_number` гарантирует монотонность, но номера идут с пропусками — он растёт и
на PR-прогонах, которые Релиз не создают.

**Не переименовывайте `.github/workflows/check.yml` и workflow `Check`.** `run_number` привязан к
workflow: после переименования нумерация начнётся заново, `versionCode` откатится, и обновления
перестанут ставиться. Решение и альтернативы — в
[ADR-0009](./docs/adr/0009-avto-reliz-iz-main-i-numeraciya-sborok.md).

Повторный запуск того же workflow (Re-run jobs) обновляет тот же тег и Релиз, а не создаёт
дубликат. Если тег уже существует и указывает на другой коммит, job `release` падает и не двигает
тег: поднимите `<Version>` в `Directory.Build.props` или удалите устаревший тег вручную.

### Файлы в Релизе

Скачивать файлы — со страницы последнего Релиза: GitHub → Releases → Latest → Assets. В Релизе
ровно шесть файлов:

| Файл | Что внутри |
| --- | --- |
| `work_rest_time_balancer-<version>-build.<run_number>-android.apk` | Универсальный APK для всех ABI (`armeabi-v7a`, `arm64-v8a`, `x86_64`), подписанный upload-ключом |
| `work_rest_time_balancer-<version>-build.<run_number>-windows-x64.zip` | Папка `work_rest_time_balancer/` целиком: `work_rest_time_balancer.exe`, DLL и файлы рантайма |
| `work_rest_time_balancer-<version>-build.<run_number>-linux-x64.tar.gz` | Папка `work_rest_time_balancer/` целиком: исполняемый файл `work_rest_time_balancer` и библиотеки; бит исполняемости сохранён |
| `work_rest_time_balancer-<version>-build.<run_number>-macos-arm64.zip` | Папка `WorkRestTimeBalancer.app` целиком для Apple Silicon; бит исполняемости бинарника сохранён |
| `work_rest_time_balancer-<version>-build.<run_number>-macos-x64.zip` | Папка `WorkRestTimeBalancer.app` целиком для Intel; бит исполняемости бинарника сохранён |
| `SHA256SUMS.txt` | SHA-256 всех пяти архивов: `<hash>  <filename>` (нижний регистр, два пробела), порядок — APK, Windows-zip, Linux-архив, macOS-arm64.zip, macOS-x64.zip |

Четыре Сборки собираются параллельными job'ами `build-android` (`ubuntu-latest`),
`build-windows` (`ubuntu-latest`, кросс-публикация `win-x64`), `build-linux` (`ubuntu-22.04`,
glibc 2.35, x86_64) и `build-macos` (`ubuntu-latest`, кросс-публикация `osx-arm64` и `osx-x64`),
а job `release` (`ubuntu-latest`) только скачивает готовые файлы Сборок и
публикует их вместе с `SHA256SUMS.txt`. В корне Windows-zip и Linux-архива лежит папка
`work_rest_time_balancer/`, в корне macOS-архивов — папка `WorkRestTimeBalancer.app`.

Например, для `v2.1.0+build.42`:
`work_rest_time_balancer-2.1.0-build.42-android.apk`,
`work_rest_time_balancer-2.1.0-build.42-windows-x64.zip`,
`work_rest_time_balancer-2.1.0-build.42-linux-x64.tar.gz`,
`work_rest_time_balancer-2.1.0-build.42-macos-arm64.zip` и
`work_rest_time_balancer-2.1.0-build.42-macos-x64.zip`.

Релиз публикуется сразу, не черновиком и не pre-release, и помечается как latest. Заметки
генерирует GitHub (`--generate-notes`): список PR и коммитов с прошлого тега. Первый Релиз не
имеет прошлого тега, поэтому его заметки включают всю историю репозитория — это ожидаемо.

### Проверка контрольных сумм

Скачайте все шесть файлов в одну папку. В Linux, Git Bash или WSL:

```bash
sha256sum -c SHA256SUMS.txt
```

**Ожидаемо:** пять строк `OK` — APK, Windows-zip, Linux-архив, macOS-arm64.zip и macOS-x64.zip.

В PowerShell:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $expected, $name = $_ -split '\s+', 2
    $actual = (Get-FileHash ".\$name" -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "Не совпадает: $name" }
    "OK: $name"
}
```

`Get-FileHash` печатает хеш в верхнем регистре, а `SHA256SUMS.txt` хранит нижний; сравнение в
PowerShell без учёта регистра, поэтому строки сходятся.

### Секреты GitHub и ключ подписи

Job `build-android` требует четыре секрета репозитория:

| Секрет | Что хранит |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | upload-keystore (`.jks`), закодированный в base64 |
| `ANDROID_KEYSTORE_PASSWORD` | пароль keystore |
| `ANDROID_KEY_ALIAS` | alias ключа |
| `ANDROID_KEY_PASSWORD` | пароль ключа |

Перед сборкой job `build-android` проверяет, что все четыре заданы, и при отсутствии хотя бы
одного падает до сборки; секреты заданы на уровне репозитория, поэтому `build-android` читает их
без окружения `release`. Подпись выполняется средствами .NET Android из этих секретов (без Gradle
и `key.properties`); после сборки подпись APK сверяется с сертификатом keystore через
`apksigner`/`keytool`. Debug-подписанный APK в Релиз не попадёт. Job `release` секреты подписи не
использует: он только скачивает готовые файлы Сборок и публикует Релиз. Подтверждение запрашивается
один раз на гейте `approve` (`environment: release`) до подписи APK и публикации — см.
[ADR-0014](./docs/adr/0014-parallelnaya-sborka-v-ci.md).

Keystore создаётся один раз и бэкапится вместе с паролями. Потеря ключа означает, что
установленные копии нельзя обновить — их придётся удалить и поставить заново (с экспортом и
импортом данных). Смена ключа по той же причине требует переустановки у всех. Подробности — в
[ADR-0010](./docs/adr/0010-podpis-android-relizov-upload-klyuchom.md).

### Локальная проверка подписи и версии

APK из Релиза подписан upload-ключом. Подпись можно проверить до установки (`apksigner` лежит в
`build-tools/36.0.0` внутри Android SDK):

```bash
"$ANDROID_HOME/build-tools/36.0.0/apksigner" verify --print-certs \
  work_rest_time_balancer-2.0.0-build.42-android.apk
```

На Windows — `apksigner.bat` из того же каталога. Сертификат в выводе должен совпадать с
upload-ключом, который лежит в секретах GitHub. APK с `minSdk 24` использует APK Signature
Scheme v2+, поэтому `keytool -printcert -jarfile` его не читает — нужен `apksigner`.

Локальная `dotnet publish` без upload-ключа подписывает release-APK отладочным ключом
(`CN=Android Debug`): этого хватает для ручных проверок, но такой APK нельзя публиковать и нельзя
поставить обновлением поверх Релиза — подписи не совпадут. Локальное значение версии и
`versionCode` смотрятся в APK так же, как у любого установленного пакета:

```bash
adb shell dumpsys package com.cugap.work_rest_time_balancer | grep -E "versionName|versionCode"
```

## Установка

### Android

Пакет — `com.cugap.work_rest_time_balancer`, в системных списках приложение называется
`work_rest_time_balancer`. Релиз 2.0.0 ставится обновлением поверх Flutter-версии 1.4.0: тот же
`applicationId`, тот же upload-ключ, а `versionCode` продолжает расти из `run_number` того же
workflow `Check`. Поэтому установленные данные приложения при обновлении не удаляются, но **старое
хранилище новой версией не читается** — данные переносятся экспортом и импортом, см.
[«Перенос данных из Flutter 1.4.0»](#перенос-данных-из-flutter-140). Экспорт в старой версии
лучше сделать **до** установки обновления.

Установка APK из Релиза (разрешите установку из этого источника, если телефон спросит):

```bash
adb install -r work_rest_time_balancer-2.0.0-build.42-android.apk
```

Дальнейшие Релизы ставятся поверх предыдущего с сохранением файлов данных:

```bash
adb install -r work_rest_time_balancer-2.1.0-build.57-android.apk
```

`versionName` — версия из `Directory.Build.props` (2.0.0), она видна в системных сведениях
(Настройки → Приложения → `work_rest_time_balancer` → «О приложении»). `versionCode` равен
номеру сборки; некоторые прошивки (например, realme UI) его не показывают — номер сборки есть в
теге и имени файла Релиза, а успешная установка поверх предыдущего Релиза подтверждает, что
`versionCode` вырос. Точное значение выводит
`adb shell dumpsys package com.cugap.work_rest_time_balancer`.

Локально собранный APK без upload-ключа подписан debug-ключом и не встанет поверх APK из
Релиза (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`). Порядок для перехода между debug- и
release-подписью один раз: экспорт данных в приложении → `adb uninstall
com.cugap.work_rest_time_balancer` → установка APK → импорт данных.

```bash
adb shell am start -n com.cugap.work_rest_time_balancer/.MainActivity
```

Пошаговая проверка разрешений, будильников, уведомлений, экрана блокировки и переустановки — в
[`docs/agents/android-verification.md`](./docs/agents/android-verification.md).

### Windows

Распакуйте zip и запустите `work_rest_time_balancer.exe` из распакованной папки
`work_rest_time_balancer/`. Не переносите `.exe` отдельно: без соседних DLL и файлов рантайма он
не запустится. Версия видна в свойствах `.exe` (вкладка «Подробности»). Установщика и
Authenticode-подписи нет, поэтому SmartScreen может показать предупреждение — это ожидаемо.

При первом запуске приложение само создаёт ярлык `WorkRestTimeBalancer.lnk` в меню «Пуск»
(`%APPDATA%\Microsoft\Windows\Start Menu\Programs`) с AppUserModelID
`Com.Cugap.WorkRestTimeBalancer`: без этой идентичности Windows не доставляет запланированные
toast-уведомления. Данные хранятся в `%APPDATA%\WorkRestTimeBalancer`. Строгий режим и
автозапуск работают в пределах, описанных в [«Ограничения платформ»](#ограничения-платформ);
подробный чек-лист — в
[`docs/agents/windows-verification.md`](./docs/agents/windows-verification.md).

### Linux

Распакуйте архив и запустите бинарник из распакованной папки:

```bash
tar -xzf work_rest_time_balancer-2.0.0-build.42-linux-x64.tar.gz
./work_rest_time_balancer/work_rest_time_balancer
```

Архив сохраняет бит исполняемости главного файла, поэтому `chmod +x` не нужен. Копируйте папку
`work_rest_time_balancer/` целиком: рядом с бинарником лежат библиотеки и файлы рантайма. Нужны
x86_64, glibc ≥ 2.27 и системные библиотеки из раздела [«Сборка → Linux»](#linux-x64); на
Ubuntu-десктопах обычно достаточно перечисленных там пакетов. Данные хранятся в
`$XDG_CONFIG_HOME/WorkRestTimeBalancer` (по умолчанию `~/.config/WorkRestTimeBalancer`).

**Ограничения Linux.**

- **Строгий режим — с границами X11 и Wayland.** Доступен только при работающем хосте
  StatusNotifierItem (в KDE он есть, в GNOME — расширение AppIndicator): без трея переключатель
  «Строгий режим» неактивен с пояснением, а сохранённый или импортированный `strictMode`
  выключается. На X11 удержание полное в пределах возможностей оконного менеджера: окно без
  рамки на объединении всех мониторов, поверх всех, липкое на рабочих областях, возвращается при
  сворачивании и потере фокуса, закрытие перехватывается. На Wayland — лучшее усилие:
  полноэкранно на текущем мониторе и перехват закрытия, без гарантии фокуса и «поверх всех»;
  смена рабочей области может увести окно. Блокировка экрана и сон не преодолеваются. Границы
  решения — в [ADR-0013](./docs/adr/0013-strogiy-rezhim-na-linux.md).
- **Напоминания только пока приложение запущено.** Системного планировщика уведомлений в
  desktop-сессии нет: напоминания — таймеры в процессе. После выхода приложения напоминаний нет;
  это прямо написано в настройках и диагностике. После повторного запуска раскладка строится
  заново из сохранённого дня.
- **Трей требует хоста StatusNotifierItem.** Проверяется D-Bus-имя
  `org.kde.StatusNotifierWatcher` (таймаут 2 с). В KDE он есть, в GNOME нужно расширение
  AppIndicator (в Ubuntu включено). Без хоста трей не поднимается: переключатель «Сворачивать в
  трей» неактивен с пояснением, сохранённые `minimizeToTray` и `strictMode` выключаются при
  старте и сохраняются выключенными, окно закрывается как обычно. «Запускать вместе с системой»
  работает и без трея.
- **Wayland.** Приложение работает нативно через `Avalonia.Wayland` (с fallback), но показ
  скрытого окна из трея, показ по клику на уведомление и удержание строгого режима — лучшее
  усилие; композитор может не дать фокус и не удержать окно поверх других. X11 и Wayland
  поддерживаются в объёме возможностей платформы.
- **Автозапуск.** Включение пишет `work-rest-time-balancer.desktop` в
  `$XDG_CONFIG_HOME/autostart` (`~/.config/autostart`, если переменная не задана). При входе в
  систему окно показывается как обычное видимое.
- **Только `tar.gz`.** Форматов `.deb`, AppImage, Flatpak и snap, а также ARM64 и дистрибутивов
  с glibc старше 2.27 нет.

Пошаговая ручная проверка Linux-Сборки — в
[`docs/agents/linux-verification.md`](./docs/agents/linux-verification.md); общий чек-лист
строгого режима для трёх платформ — в
[`docs/agents/strict-mode-verification.md`](./docs/agents/strict-mode-verification.md).

### macOS

Скачайте `…-macos-arm64.zip` (Apple Silicon) или `…-macos-x64.zip` (Intel) и распакуйте архив:
в его корне — папка `WorkRestTimeBalancer.app`. Перенесите `.app` в `/Applications` (например,
перетаскиванием в Finder) и запустите. Бандл unsigned — как Windows без Authenticode, поэтому
Gatekeeper на первом запуске предупреждает. Согласованный обход: right-click по `.app` → «Открыть»
(только первый запуск) либо снятие карантина в терминале:

```bash
xattr -dr com.apple.quarantine /Applications/WorkRestTimeBalancer.app
```

**Перенесите `.app` в `/Applications` до включения автозапуска.** Quarantined-приложение,
запущенное прямо из «Загрузок», macOS выполняет через App Translocation из read-only случайного
пути, и путь в LaunchAgent запишется неверный. Сначала перенос, потом «Запускать вместе с
системой». Данные хранятся в `~/Library/Application Support/WorkRestTimeBalancer`.

**Ограничения macOS.**

- **Напоминания только пока приложение запущено.** Системного планировщика нет: напоминания —
  таймеры в процессе, показ через `osascript`. После выхода приложения напоминаний нет; это прямо
  написано в настройках и диагностике. После повторного запуска раскладка строится заново из
  сохранённого дня.
- **Клик по уведомлению окно не поднимает.** `osascript`-уведомления только показываются; окно
  открывается из значка в строке меню или повторным запуском приложения (single instance поднимет
  существующее окно).
- **Строгий режим недоступен.** Переключатель «Строгий режим» виден, но неактивен с пояснением;
  сохранённый или импортированный `strictMode` выключается.
- **Закрытие окна не завершает приложение.** Его держат Dock и значок в строке меню; выход —
  Cmd+Q, «Выход» в меню строки меню или «Выход» в трее. Переключатель «Сворачивать в трей» на
  macOS скрыт: закрытое окно всегда прячется, а не закрывает приложение.
- **Автозапуск.** Включение пишет LaunchAgent
  `~/Library/LaunchAgents/com.cugap.work-rest-time-balancer.plist` с путём к бинарнику внутри
  `.app`. При входе в систему окно показывается как обычное видимое.
- **Экран не удерживается включённым.** Как на Linux, экран отдыха не мешает экрану погаснуть.
- **Поставка.** Unsigned `.app` двумя архивами `zip` (`arm64` и `x64`); без подписи Developer ID,
  notarization, `.dmg` и universal-бинарника.

Пошаговая ручная проверка macOS-Сборки — в
[`docs/agents/macos-verification.md`](./docs/agents/macos-verification.md).

## Перенос данных из Flutter 1.4.0

Формат данных сохранён: документ — JSON `formatVersion: 1`, экспортный файл —
`work-rest-backup.json`. В экспорт попадают только настройки и журнал событий; текущий рабочий
день в файл не входит. Импорт заменяет настройки и журнал событий, а идущий рабочий день, отдых
и предложение отдыха не меняет. Повреждённый файл, чужая версия формата или недопустимые
настройки отклоняются с сообщением, текущие данные не меняются.

**Автоматической миграции старого хранилища нет:** Flutter-версия 1.4.0 хранила документ в
`shared_preferences` под ключом `work_rest_document`, новая версия это хранилище не читает.
Перенос выполняется вручную:

1. В установленной Flutter-версии 1.4.0 откройте Настройки → Данные → «Экспорт в файл» и
   сохраните `work-rest-backup.json` в доступное место. Сделайте это **до** удаления или
   обновления старой версии.
2. Установите версию 2.0.0: на Android — обновлением поверх 1.4.0 (тот же `applicationId` и
   upload-ключ, `versionCode` больше); на Windows и Linux — новую Сборку.
3. В версии 2.0.0 откройте Настройки → Данные → «Импорт из файла», выберите
   `work-rest-backup.json` и подтвердите «Заменить». Настройки и журнал заменятся; идущий
   рабочий день сохранится. Если на Linux недоступны трей или строгий режим, приложение честно
   выключит их после импорта с пояснением.

Локальное хранилище новой версии — JSON-файлы в каталоге данных приложения:

| Платформа | Каталог | Файлы |
| --- | --- | --- |
| Windows | `%APPDATA%\WorkRestTimeBalancer` | `work_rest_document.json`, `work_rest_diagnostics.json` |
| Linux | `$XDG_CONFIG_HOME/WorkRestTimeBalancer` или `~/.config/WorkRestTimeBalancer` | `work_rest_document.json`, `work_rest_diagnostics.json` |
| macOS | `~/Library/Application Support/WorkRestTimeBalancer` | `work_rest_document.json`, `work_rest_diagnostics.json` |
| Android | приватный каталог приложения (`Context.FilesDir`, `/data/data/com.cugap.work_rest_time_balancer/files/`) | `work_rest_document.json`, `work_rest_diagnostics.json`, `work_rest_scheduled_reminders.json` |

Документ `work_rest_document.json` содержит `formatVersion: 1`; запись атомарна и последовательна.
Повреждённый или чужой по версии документ не перезаписывается молча: приложение стартует с
чистого состояния в памяти и не сохраняет поверх нечитаемого файла.

## Ограничения платформ

### Windows

- **Уведомления и ярлык.** Системные toast доставляются через WinRT с AppUserModelID
  `Com.Cugap.WorkRestTimeBalancer`; приложение создаёт ярлык `WorkRestTimeBalancer.lnk` в меню
  «Пуск» при запуске. Без ярлыка запланированные toast'ы молча теряются. При нормальном выходе
  приложение снимает запланированные toast'ы и очищает историю — после выхода напоминаний нет.
- **Фокус — лучшее усилие.** При показе окна из трея или по предложению Windows может отказать
  `SetForegroundWindow`: окно остаётся видимым и поднимается поверх обычных окон, а при отказе
  мигает кнопка на панели задач. Клавиатурный фокус может остаться у прежнего приложения;
  низкоуровневых хуков клавиатуры нет. В строгом режиме окно остаётся topmost и возвращается
  наверх при потере активации, но фокус по-прежнему не гарантирован.
- **Строгий режим — удержание, а не блокировка.** Это не пароль и не запрет работы: другие
  приложения не блокируются. Блокировка сеанса (Win+L) и сон не преодолеваются; в это время
  строгий режим не действует. Человек всегда может нажать «Закончить сейчас», выключить режим
  или выбрать «Выход» в трее.
- **Поставка.** Только `zip` и x64, без установщика и Authenticode-подписи; SmartScreen может
  предупредить. Данные — в `%APPDATA%\WorkRestTimeBalancer`.

### Android

- **Строгий режим.** Выключен по умолчанию, 15 секунд фиксированы. В разблокированном фоне
  приложение само не открывается — остаётся heads-up-уведомление; автостарт возможен только при
  живом процессе и не гарантирован. Прошивки вроде realme UI, Xiaomi и других могут замораживать
  фоновые приложения даже с foreground-сервисом: автозапуск после долгого фона не гарантирован.
  Если разрешения на полноэкранные уведомления нет (Android 14+), строгий режим не разбудит
  заблокированный экран — придёт обычное уведомление, нажатие на него откроет приложение. Home,
  Back и сворачивание не блокируются; экран может погаснуть по системному таймауту.
- **Пробуждение экрана.** Экран держится флагом Activity `FLAG_KEEP_SCREEN_ON`, разрешение
  `WAKE_LOCK` не объявляется и не запрашивается. На заблокированном экране Activity включается с
  `showWhenLocked`/`turnScreenOn`; для этого нужен `USE_FULL_SCREEN_INTENT` (на Android 14+
  отдельное разрешение), а уведомлению — `fullScreenIntent=true` и `visibility=public`.
- **Точные напоминания.** Используются будильники `RTC_WAKEUP`: точные
  (`setExactAndAllowWhileIdle`) при выданном `SCHEDULE_EXACT_ALARM`, иначе — неточные
  (`setAndAllowWhileIdle`) с честной надписью в настройках. Разрешения `POST_NOTIFICATIONS`
  (Android 13+), `SCHEDULE_EXACT_ALARM` и `USE_FULL_SCREEN_INTENT` объявлены в манифесте;
  `POST_NOTIFICATIONS` и точные будильники запрашиваются при старте, полноэкранные уведомления —
  кнопкой в настройках или в диалоге нехватки доступов. После перезагрузки и обновления
  приложения будильники восстанавливаются приёмником из сохранённой раскладки.
- **Уведомления и каналы.** Каналы `rest_short` («Короткий отдых»), `rest_long` («Длинный
  отдых»), `rest_meal` («Обед») высокой важности; постоянное тихое уведомление foreground-сервиса
  строгого режима — канал `strict_mode_service` («Строгий режим»). Нажатие на напоминание
  открывает приложение и экран отдыха (в том числе при холодном старте).
- **Хранение и файлы.** Документ, диагностика и раскладка напоминаний лежат в приватном каталоге
  `Context.FilesDir`; файловые диалоги экспорта/импорта открывают системный DocumentsUI через
  Avalonia StorageProvider.

### Linux

Ограничения Linux перечислены выше в разделе [«Установка → Linux»](#linux):
строгий режим с границами X11 и Wayland, напоминания только пока приложение запущено, трей
только при хосте StatusNotifierItem, Wayland как лучшее усилие, XDG-автозапуск и только
`tar.gz`/x86_64/glibc ≥ 2.27.

### macOS

Ограничения macOS перечислены выше в разделе [«Установка → macOS»](#macos): напоминания только
пока приложение запущено (показ через `osascript`, клик по уведомлению окно не поднимает),
строгий режим недоступен, закрытие окна не завершает приложение (выход — Cmd+Q или «Выход»),
автозапуск через LaunchAgent, экран не удерживается включённым и unsigned `.app` двумя архивами
(`arm64`/`x64`).

## Решение проблем

- **`dotnet test` или `dotnet restore` падает на Android-тулчейне.** Решение включает
  Android-голову, поэтому нужны SDK `10.0.405` (из `global.json`), workload `android`
  (`dotnet workload install android`), JDK 17–21 (предпочтительно OpenJDK 21; JDK 25 падает с
  `XA0030`), Android SDK с платформой `android-36` и `build-tools;36.0.0`, а также переменные
  `JAVA_HOME` и `ANDROID_HOME`/`ANDROID_SDK_ROOT`. Недостающие компоненты ставятся
  `sdkmanager --install 'platforms;android-36' 'build-tools;36.0.0'`; лицензии — `sdkmanager
  --licenses`. Для desktop-сборок MSVC, GTK, CMake и ninja не нужны.

- **Linux-бинарник не запускается или падает на загрузке библиотек.** Нужны x86_64, glibc ≥ 2.27
  и системные библиотеки из [«Сборка → Linux»](#linux-x64): на Ubuntu это пакеты `libx11-6`,
  `libxext6`, `libxi6`, `libxrandr2`, `libxcursor1`, `libice6`, `libsm6`, `libfontconfig1`,
  `libfreetype6`, `libxkbcommon0`, `libwayland-client0`, `libwayland-cursor0`,
  `libwayland-egl1`. На старом дистрибутиве с glibc < 2.27 Сборка не запустится — обновите
  систему.

- **Релиз ждёт подтверждения** — после зелёного `check` запуск останавливается на гейте
  `approve` (job «Approve release», окружение `release`); подтвердите запуск в разделе Actions.
  До подтверждения `build-windows` и `build-linux` уже собираются, а `build-android` и `release`
  ждут. Если подтверждение отклонено, Релиза не будет — см.
  [ADR-0014](./docs/adr/0014-parallelnaya-sborka-v-ci.md).

- **В GNOME нет значка в трее и недоступны сворачивание/строгий режим.** Нужен хост
  StatusNotifierItem: расширение AppIndicator (в Ubuntu включено по умолчанию). В стандартном
  GNOME установите расширение и перезайдите в сессию. Без хоста приложение не поднимает трей:
  переключатели «Сворачивать в трей» и «Строгий режим» неактивны с пояснениями, сохранённые
  значения выключаются при старте, окно закрывается штатно. Установить расширение за
  пользователя приложение не может.

- **На Linux не приходят напоминания при закрытом приложении.** Так и задумано: планировщика в
  системе нет, напоминания работают таймерами в процессе. Не закрывайте приложение (при
  включённом сворачивании в трей окно можно скрыть) и проверьте статус в «Настройки →
  Диагностика напоминаний». После выхода приложения раскладка восстанавливается при следующем
  запуске.

- **Клик по уведомлению или показ окна из трея не передаёт фокус на Linux/Wayland.** Окно
  становится видимым, но композитор может оставить фокус у другого окна — это записанное
  ограничение Wayland, а не сбой. На X11 фокус тоже лучшее усилие; при отказе активации виден
  сигнал внимания (urgency hint).

- **Windows: не приходят запланированные toast-уведомления или молчит клик.** Проверьте, что при
  первом запуске приложение создало ярлык
  `%APPDATA%\Microsoft\Windows\Start Menu\Programs\WorkRestTimeBalancer.lnk` (нужна запись в
  меню «Пуск»), что уведомления приложения не отключены в системе и не включён режим «Не
  беспокоить». При нормальном выходе приложение снимает запланированные toast'ы — напоминаний
  после выхода нет; клик по toast работает, пока приложение запущено (в том числе скрыто в трее).
  Подробности — в `work_rest_diagnostics.json` и на экране диагностики.

- **Windows: SmartScreen ругается на `.exe`.** Authenticode-подписи нет (как и в 1.4.0) —
  это ожидаемо; запускайте файл из распакованной папки `work_rest_time_balancer/`.

- **Windows: автозапуск не срабатывает.** Включение пишет в
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` значение `WorkRestTimeBalancer` с путём к
  `.exe` в кавычках. Проверьте его:
  `reg query HKCU\Software\Microsoft\Windows\CurrentVersion\Run /v WorkRestTimeBalancer`. Если
  папку приложения перенесли, запустите его из новой папки — при старте путь в реестре
  обновится; либо выключите и включите «Запускать вместе с системой» заново. Если система не
  разрешила запись, настройка покажет ошибку и останется прежней.

- **Android: не приходят напоминания или они неточные.** Проверьте в приложении «Настройки →
  Диагностика напоминаний» и раздел разрешений настроек: `POST_NOTIFICATIONS`, точные будильники,
  полноэкранные уведомления и оптимизацию батареи; на realme, Xiaomi и других прошивках отдельно
  разрешите автозапуск, фоновую активность и показ уведомлений на экране блокировки. Команды
  `dumpsys` для проверки будильников, уведомлений и разрешений —
  в [`docs/agents/android-verification.md`](./docs/agents/android-verification.md).

- **Android: APK не ставится поверх установленной версии
  (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`).** Подписи разные: локальная debug-сборка подписана
  debug-ключом, а Релиз — upload-ключом. Сделайте экспорт данных, удалите приложение
  (`adb uninstall com.cugap.work_rest_time_balancer`), установите APK из Релиза и импортируйте
  данные. Релизы между собой и поверх Flutter 1.4.0 ставятся обновлением — если только не был
  переименован workflow `Check` или сброшена его нумерация.

- **Android: после обновления с 1.4.0 не видно старых настроек и дня.** Автомиграции из
  `shared_preferences` нет. Если экспорт из 1.4.0 не был сделан до обновления, автоматически
  перенести данные нельзя; при наличии `work-rest-backup.json` импортируйте его через Настройки →
  Данные → «Импорт из файла».

- **Android: логи приложения.** Сообщения приложения пишутся в logcat с тегом
  `WorkRestTimeBalancer`, журнал рантайма .NET — с тегами `DOTNET` и `mono-rt`:

  ```bash
  adb logcat -s WorkRestTimeBalancer
  adb logcat | grep -E "WorkRestTimeBalancer|DOTNET|mono-rt"
  ```

  Экран «Настройки → Диагностика напоминаний» показывает то же состояние без adb, а журнал
  событий переживает перезапуск (`work_rest_diagnostics.json`).

- **Второй запуск приложения не открывает второе окно.** Так работает single instance: второй
  процесс передаёт первому команду показа окна (и открытия экрана отдыха, если пришло
  предложение) и выходит с кодом 0. На Windows, Linux и macOS это ожидаемо.

- **Linux: автозапуск не срабатывает после переноса папки.** Файл
  `~/.config/autostart/work-rest-time-balancer.desktop` хранит абсолютный путь к бинарнику в
  `Exec=`. Запустите приложение из новой папки — при старте файл перезапишется; либо выключите и
  включите «Запускать вместе с системой» заново или поправьте путь вручную.

- **macOS: Gatekeeper не даёт запустить `.app`.** Бандл unsigned — это ожидаемо, как SmartScreen
  на Windows без Authenticode. Right-click по `.app` → «Открыть» либо
  `xattr -dr com.apple.quarantine /Applications/WorkRestTimeBalancer.app`.

- **macOS: не приходят напоминания при закрытом приложении.** Так и задумано: планировщика нет,
  напоминания работают таймерами в процессе и показываются через `osascript`. Не выходите из
  приложения через Cmd+Q (закрытие окна не выход: приложение остаётся в Dock и строке меню) и
  проверьте статус в «Настройки → Диагностика напоминаний». После выхода раскладка восстанавливается
  при следующем запуске.

- **macOS: клик по уведомлению не поднимает окно.** `osascript`-уведомления не кликабельны — это
  записанное ограничение. Окно поднимается из значка в строке меню («Открыть приложение») или
  повторным запуском приложения.

- **macOS: автозапуск не срабатывает после переноса `.app`.** LaunchAgent
  `~/Library/LaunchAgents/com.cugap.work-rest-time-balancer.plist` хранит абсолютный путь к
  бинарнику внутри `.app`. Запустите приложение из нового места — при старте путь приведётся к
  текущему процессу; либо выключите и включите «Запускать вместе с системой» заново. Если `.app`
  был запущен из «Загрузок» через App Translocation, сначала перенесите его в `/Applications`.

## Лицензия

Проект распространяется под открытой лицензией MIT — см. [LICENSE](./LICENSE).
