# WorkRestTimeBalancer

Приложение для баланса работы и отдыха в течение рабочего дня (Android, Windows).

## Структура

- `core/` — чистое Dart-ядро (`work_rest_core`): рабочий день и правила ритма. Без импортов Flutter, тестируется без UI.
- `app/` — Flutter-оболочка: экраны, уведомления, хранение, системные интеграции. Состояние и время считает только ядро.

Подробности — в [AGENTS.md](./AGENTS.md), [GLOSSARY.md](./GLOSSARY.md), [`docs/adr/`](./docs/adr) и спецификации MVP в `.scratch/mvp/spec.md`.

## Разработка

Единственная команда проверки — из корня репозитория:

```powershell
.\check.ps1
```

Скрипт ставит зависимости и запускает анализ и тесты обоих пакетов. При зелёном
прогоне он печатает только `core: OK` и `app: OK`; при первом падении показывает
пакет, упавшую команду и её вывод и завершается с ненулевым кодом.

Отдельные шаги — если нужно разобраться в одном пакете:

```powershell
# ядро: тесты и анализ
cd core
dart pub get
dart test
dart analyze

# приложение: тесты и анализ
cd app
flutter pub get
flutter test
flutter analyze

# запуск на Windows
flutter run -d windows
```

## Сборка

Собираются две платформы: Android и Windows. iOS выведен из MVP (см.
[docs/adr/0006-bez-ios-v-mvp.md](./docs/adr/0006-bez-ios-v-mvp.md)).
Готовые сборки обеих платформ складываются в одну папку `dist\` в корне
репозитория.

### Одной командой

Из корня репозитория:

```powershell
.\build.ps1                               # release: Android + Windows
.\build.ps1 -Mode debug                   # debug-сборки обеих платформ
.\build.ps1 -Target android               # только Android
.\build.ps1 -Target windows               # только Windows
.\build.ps1 -Target android -SplitPerAbi  # отдельные APK под ABI (release)
.\build.ps1 -BuildName 1.0.0 -BuildNumber 999  # версия без правки pubspec
```

Скрипт делает `flutter pub get`, собирает выбранные платформы и перезаписывает
`dist\android` и `dist\windows`. Для Android он всегда добавляет
`-P kotlin.incremental=false` — обход известного падения Gradle на инкрементальном
Kotlin-кеше (см. «Решение проблем»).

`-BuildName` и `-BuildNumber` передаются в `flutter build apk` и
`flutter build windows` и переопределяют `version` из `app/pubspec.yaml`: на
Android это `versionName` и `versionCode`, на Windows — версия файла (номер
сборки идёт в четвёртую часть). Без этих параметров берётся `version` из
pubspec. Ту же схему использует CI — см. [«Релизы»](#релизы).

Результат:

```text
dist\
  android\
    work_rest_time_balancer-release.apk
  windows\
    work_rest_time_balancer\
      work_rest_time_balancer.exe
      data\
      *.dll
```

Windows-сборку копируйте целиком: `.exe` не работает без соседних `data\` и DLL.
Папка `dist\` в репозиторий не попадает.

### Требования

| Что | Версия и зачем |
| --- | --- |
| Flutter | 3.47+ (приносит Dart 3.13); `flutter --version` |
| Android SDK | платформа `android-37` — её требует `compileSdk 37` из-за `flutter_local_notifications`; build-tools 36+; принятые лицензии |
| JDK | 17+; Flutter берёт JBR из Android Studio, пока путь не задан через `flutter config --jdk-dir`. `java` из PATH не используется |
| Visual Studio | workload «Desktop development with C++» и Windows 10 SDK — только для сборки под Windows |
| Windows | включённый режим разработчика — иначе `flutter pub get` не создаст symlink-ссылки плагинов (см. «Решение проблем») |

Одного взгляда на окружение достаточно:

```powershell
flutter doctor -v
```

У Android toolchain и Visual Studio должны стоять галочки.

### Android

```powershell
# из корня репозитория: собрать и положить APK в dist\android
.\build.ps1 -Target android -Mode debug

# либо вручную из app\
cd app
flutter pub get

# отладочная сборка (все ABI, debug-ключ)
flutter build apk --debug

# готовый файл: app\build\app\outputs\flutter-apk\app-debug.apk
# (build.ps1 копирует его в dist\android\work_rest_time_balancer-debug.apk)
```

Если Gradle падает на инкрементальной компиляции Kotlin (`Could not close
incremental caches ... kotlin`), соберите с выключенным инкрементом — проверенный
на этой машине обход:

```powershell
flutter build apk --debug -P kotlin.incremental=false
```

Путь к Android SDK Flutter записывает в `app/android/local.properties` при первой
сборке (`sdk.dir=...`, рядом `flutter.sdk=...`); файл машинно-зависимый и в
репозиторий не попадает.

**Установка на устройство.** Отладочный APK содержит все ABI и весит под 200 МБ;
на телефон удобнее ставить собранный файл напрямую:

```powershell
flutter devices                          # список устройств и их id
flutter install -d <device-id>           # установка собранного APK

# либо через adb; -d добавляется, если на телефоне стоит сборка новее
adb devices
adb install -r dist\android\work_rest_time_balancer-debug.apk

# запуск установленного приложения
adb shell am start -n com.cugap.work_rest_time_balancer/.MainActivity
```

**Эмулятор.**

```powershell
flutter emulators                        # список эмуляторов
flutter emulators --launch <name>        # запуск
flutter run -d emulator-5554             # запуск с горячей перезагрузкой
```

**Release и подпись.** [app/android/app/build.gradle.kts](./app/android/app/build.gradle.kts)
сам читает `app/android/key.properties`, если файл существует, и подписывает
release-APK ключом из него. Без файла release-сборка откатывается на debug-ключ:
этого хватает для `flutter run --release` и ручных проверок, но такие APK нельзя
публиковать — подпись не совпадёт с CI и не встанет обновлением.

Чтобы локальная сборка совпадала по подписи с CI, создайте upload-ключ (один раз)
и укажите его в `key.properties`:

```powershell
# keytool лежит рядом с JDK из Android Studio
& "C:\Program Files\Android\Android Studio\jbr\bin\keytool.exe" -genkeypair `
  -v -keystore $env:USERPROFILE\wrb-upload.jks -keyalg RSA -keysize 2048 `
  -validity 10000 -alias upload
```

Файл `app/android/key.properties` (он, как и `*.jks`, уже в
`app/android/.gitignore` — секреты в репозиторий не попадут):

```properties
storePassword=<пароль>
keyPassword=<пароль>
keyAlias=upload
storeFile=C:/Users/<вы>/wrb-upload.jks
```

`storeFile` — абсолютный путь с прямыми слэшами (так его пишет CI). Относительный
путь Gradle разрешает от `app/android/app/`, поэтому указывайте только абсолютный.
Сохраняйте файл без BOM: Java `Properties` иначе испортит первый ключ. Если
`key.properties` указывает на тот же ключ, что лежит в
секретах GitHub, подпись локального release-APK совпадёт с CI; проверить её
можно через `apksigner` — см. [«Релизы»](#релизы).

```powershell
flutter build apk --release                            # один APK на все ABI
flutter build apk --release --split-per-abi             # отдельные APK под arm64/armeabi/x86_64
flutter build appbundle --release                       # .aab для Google Play
```

**Разрешения.** Напоминания требуют `POST_NOTIFICATIONS` (спрашивается при
запуске), `SCHEDULE_EXACT_ALARM` и на Android 14+ `USE_FULL_SCREEN_INTENT`;
сборка объявляет их в `app/android/app/src/main/AndroidManifest.xml`. Если
разрешение на точные будильники не выдано, приложение честно работает с
неточными и пишет об этом в настройках.

Пошаговая проверка напоминаний на реальном устройстве — в
[`docs/agents/android-verification.md`](./docs/agents/android-verification.md):
установка, разрешения, `dumpsys`, экран блокировки и переустановка.

Пошаговая проверка строгого режима на Windows и Android — в
[`docs/agents/strict-mode-verification.md`](./docs/agents/strict-mode-verification.md):
удержание окна, заблокированный экран и ограничения платформ.

### Windows

```powershell
# из корня репозитория: собрать и положить в dist\windows\work_rest_time_balancer
.\build.ps1 -Target windows

# либо вручную из app\
cd app
flutter pub get

flutter build windows --debug            # app\build\windows\x64\runner\Debug\work_rest_time_balancer.exe
flutter build windows --release          # app\build\windows\x64\runner\Release\work_rest_time_balancer.exe

flutter run -d windows                   # запуск с горячей перезагрузкой
```

`.exe` не переносится в одиночку: рядом лежат `data\` и DLL из того же каталога —
копируйте папку целиком.

Запланированные уведомления на Windows доставляются только приложению с
идентичностью в системе. Для ручной проверки напоминаний создайте ярлык
`work_rest_time_balancer.exe` в меню «Пуск»: без ярлыка немедленные toast'ы
появляются, а запланированные молча теряются (подробности — тикет 12).

Проверка строгого режима на Windows — в
[`docs/agents/strict-mode-verification.md`](./docs/agents/strict-mode-verification.md):
удержание окна из трея, все мониторы, «Закончить сейчас» и ограничения.

## Релизы

**Релиз** — это [Сборка](#сборка), опубликованная в
[GitHub Releases](https://github.com/Cugap/WorkRestTimeBalancer/releases): тег,
автоматические заметки и файлы для Android и Windows. Публикует Релизы workflow
[`.github/workflows/check.yml`](./.github/workflows/check.yml); папка `dist\` —
это ещё не Релиз. Термины «Релиз» и «Сборка» различаются в
[GLOSSARY.md](./GLOSSARY.md).

### Когда создаётся Релиз

Релиз создаётся автоматически после push в `main`, если в push есть изменения в
`app/**` или `core/**` и job `check` завершился зелёным. Job `release`
(`windows-latest`) собирает обе платформы, проверяет подпись APK и публикует
Релиз. Красный `check.ps1` Релиз не выпускает.

Вручную — Actions → Check → Run workflow на ветке `main` (`workflow_dispatch`).
Проверка и сборка проходят заново, а Релиз получает новый номер сборки. Ручной
запуск нужен, если автоматический не сработал, для перевыпуска или для проверки
изменений в самом workflow; на другой ветке `workflow_dispatch` выполняет только
`check`.

Push, меняющий только `docs/**`, `.scratch/**`, `.github/**`, `build.ps1` или
`check.ps1`, workflow не запускает и Релиз не создаёт: триггер ограничен путями
`app/**` и `core/**`. PR и push в не-`main` ветки проходят только job `check` —
Сборки и Релиза для них нет.

Если подряд приходит несколько push в `main`, выполняющийся Релиз не
обрывается: GitHub оставляет только самый свежий ожидающий запуск, поэтому
промежуточный push может остаться без Релиза.

### Версия, номер сборки и тег

- Версия для людей — поле `version` в
  [`app/pubspec.yaml`](./app/pubspec.yaml) — меняется вручную в PR, когда это
  нужно. CI требует `x.y.z` до `+` (например, `1.2.3`); всё после `+`
  (например, `+1`) игнорируется. Другие формы — `1.0`, `1.0.0-rc.1` — CI
  отвергает с понятной ошибкой.
- Номер сборки — `github.run_number`: он монотонно растёт, не требует хранения
  состояния и становится Android `versionCode`.
- Тег и заголовок Релиза — `v<version>+build.<run_number>`, например
  `v1.0.0+build.42` для версии `1.0.0` и 42-го запуска workflow. Build metadata
  в semver отличает повторные релизы одной версии.

Номер сборки обязан только расти: Android не установит APK, у которого
`versionCode` меньше уже установленного. `run_number` гарантирует монотонность,
но номера идут с пропусками — он растёт и на PR-прогонах, которые Релиз не
создают.

**Не переименовывайте `.github/workflows/check.yml`.** `run_number` привязан к
workflow: после переименования нумерация начнётся заново, `versionCode`
откатится, и обновления перестанут ставиться. Решение и альтернативы — в
[ADR-0009](./docs/adr/0009-avto-reliz-iz-main-i-numeraciya-sborok.md).

Повторный запуск того же workflow (Re-run jobs) обновляет тот же тег и Релиз, а
не создаёт дубликат. Если тег уже существует и указывает на другой коммит, job
`release` падает и не двигает тег: поднимите версию в `pubspec.yaml` или удалите
устаревший тег вручную.

### Файлы в Релизе

Скачивать файлы — со страницы последнего Релиза: GitHub → Releases → Latest →
Assets. В Релизе ровно три файла:

| Файл | Что внутри |
| --- | --- |
| `work_rest_time_balancer-<version>-build.<run_number>-android.apk` | Универсальный APK для всех ABI, подписанный upload-ключом |
| `work_rest_time_balancer-<version>-build.<run_number>-windows-x64.zip` | Папка `work_rest_time_balancer/` целиком: `.exe`, `data/`, DLL |
| `SHA256SUMS.txt` | SHA-256 обоих файлов в формате `<hash>  <filename>` |

Например, для `v1.0.0+build.42`:
`work_rest_time_balancer-1.0.0-build.42-android.apk` и
`work_rest_time_balancer-1.0.0-build.42-windows-x64.zip`.

Релиз публикуется сразу, не черновиком и не pre-release, и помечается как
latest. Заметки генерирует GitHub (`--generate-notes`): список PR и коммитов с
прошлого тега. Первый Релиз не имеет прошлого тега, поэтому его заметки включают
всю историю репозитория — это ожидаемо.

### Проверка контрольных сумм

Скачайте все три файла в одну папку. В PowerShell:

```powershell
Get-FileHash .\work_rest_time_balancer-1.0.0-build.42-android.apk -Algorithm SHA256
Get-FileHash .\work_rest_time_balancer-1.0.0-build.42-windows-x64.zip -Algorithm SHA256
```

`Get-FileHash` печатает хеш в верхнем регистре, а `SHA256SUMS.txt` хранит нижний;
сравнивайте без учёта регистра. Проверить весь файл сумм разом:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $expected, $name = $_ -split '\s+', 2
    $actual = (Get-FileHash ".\$name" -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "Не совпадает: $name" }
    "OK: $name"
}
```

Если удобнее Git Bash или WSL, подойдёт `sha256sum -c`: формат файла
`<hash>  <filename>` для него стандартный.

```bash
sha256sum -c SHA256SUMS.txt
```

### Установка

#### Android

Первый Релиз ставится только поверх пустого места: debug-Сборка подписана другим
ключом, и Android откажется обновлять её (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`).
Порядок один раз:

1. В установленной debug-Сборке откройте Настройки → Данные → «Экспорт в файл»
   и сохраните файл вне приложения.
2. Удалите debug-Сборку — с телефона (долгое нажатие на иконку → «Удалить») или
   командой `adb uninstall com.cugap.work_rest_time_balancer`.
3. Установите APK из Релиза:
   `adb install .\work_rest_time_balancer-1.0.0-build.42-android.apk`
   (разрешите установку из этого источника, если телефон спросит).
4. Запустите приложение и импортируйте данные: Настройки → Данные →
   «Импорт из файла».

Дальнейшие Релизы ставятся поверх предыдущего с сохранением данных:

```powershell
adb install -r .\work_rest_time_balancer-1.0.1-build.57-android.apk
```

`flutter install -d <device-id>` устанавливает собранный локально APK тем же
способом. `versionName` берётся из `pubspec.yaml` и виден в системных сведениях
(Настройки → Приложения → work_rest_time_balancer → «О приложении»). `versionCode`
равен номеру сборки, но некоторые прошивки (например, realme UI) его не
показывают: номер сборки есть в теге и имени файла Релиза, а успешная установка
поверх предыдущего Релиза подтверждает, что `versionCode` вырос. Если adb
доступен, точное значение выводит
`adb shell dumpsys package com.cugap.work_rest_time_balancer`.

#### Windows

Распакуйте zip и запустите `work_rest_time_balancer.exe` из распакованной папки
`work_rest_time_balancer\`. Не переносите `.exe` отдельно: без соседних `data\`
и DLL он не запустится. Версия из Релиза видна в свойствах `.exe` (вкладка
«Подробности»). Authenticode-подписи у `.exe` нет, поэтому SmartScreen может
показать предупреждение — это ожидаемо.

### Секреты GitHub и ключ подписи

Job `release` требует четыре секрета репозитория:

| Секрет | Что хранит |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | upload-keystore (`.jks`), закодированный в base64 |
| `ANDROID_KEYSTORE_PASSWORD` | пароль keystore |
| `ANDROID_KEY_ALIAS` | alias ключа |
| `ANDROID_KEY_PASSWORD` | пароль ключа |

Перед сборкой job проверяет, что все четыре заданы, и при отсутствии хотя бы
одного падает до сборки. Debug-подписанный APK в Релиз не попадёт. Настройка
keystore и секретов — разовая ручная операция из
[тикета 04](./.scratch/github-releases/issues/04-keystore-i-github-secrets.md);
пароли не хранятся в репозитории.

Keystore создаётся один раз и бэкапится вместе с паролями. Потеря ключа означает,
что установленные копии нельзя обновить — их придётся удалить и поставить заново
(с экспортом и импортом данных). Смена ключа по той же причине требует
переустановки у всех. Подробности — в
[ADR-0010](./docs/adr/0010-podpis-android-relizov-upload-klyuchom.md).

### Локальная проверка

Сборка с `app/android/key.properties` подписывается тем же upload-ключом, что и
CI (если файл указывает на тот же ключ), поэтому подпись можно сверить до
публикации:

```powershell
.\build.ps1 -Target android
# apksigner лежит в <Android SDK>\build-tools\36.0.0\
& "$env:ANDROID_HOME\build-tools\36.0.0\apksigner.bat" verify --print-certs `
  .\dist\android\work_rest_time_balancer-release.apk
```

Если `ANDROID_HOME` не задан, подставьте путь к SDK из `flutter config --list`
или `app/android/local.properties`. APK с `minSdk 24` использует только APK
Signature Scheme v2+, поэтому `keytool -printcert -jarfile` его не читает —
нужен `apksigner` из build-tools.

Проверить параметры версии, не меняя `pubspec.yaml`:

```powershell
.\build.ps1 -BuildName 1.0.0 -BuildNumber 999
```

У Android-APK будет `versionName 1.0.0` и `versionCode 999`, у Windows-`.exe` —
файловая версия с `999` в четвёртой части. Без `-BuildName`/`-BuildNumber`
берутся значения из `pubspec.yaml`. Ту же схему использует CI: версия из
pubspec, номер сборки — `github.run_number`.

Спецификация процесса — в
[`.scratch/github-releases/spec.md`](./.scratch/github-releases/spec.md).

## Решение проблем

- **`flutter pub get` падает на symlink-ссылках** (`Building with plugins
  requires the Windows Developer Mode to be enabled`). Первый путь — включить
  режим разработчика: Параметры → Система → Для разработчиков. Второй — создать
  junction-ы вручную там, где Flutter ждёт symlink:

  ```powershell
  $deps = Get-Content -Raw app\.flutter-plugins-dependencies | ConvertFrom-Json
  $links = 'app\windows\flutter\ephemeral\.plugin_symlinks'
  New-Item -ItemType Directory -Force -Path $links | Out-Null
  foreach ($plugin in $deps.plugins.windows) {
      $link = Join-Path $links $plugin.name
      if (-not (Test-Path $link)) { cmd /c mklink /J "$link" "$($plugin.path)" }
  }
  ```

- **`Could not close incremental caches ... kotlin`** — добавить
  `-P kotlin.incremental=false` к команде `flutter build apk`.
- **`flutter doctor` ругается на незакрытые лицензии** —
  `flutter doctor --android-licenses`, принять все.
- **Gradle берёт не ту Java или не видит Android SDK** — посмотреть, что
  настроено, и задать явно:

  ```powershell
  flutter config --list                         # строки android-sdk и jdk-dir
  flutter config --android-sdk D:\tools\androidSDK
  flutter config --jdk-dir "C:\Program Files\Android\Android Studio\jbr"
  flutter doctor -v
  ```

  `JAVA_HOME` на JDK 8 сборку не улучшит: для Android нужен JDK 17+.
- **Сборка под Windows падает на MSVC или Windows SDK** — в Visual Studio
  Installer не хватает workload «Desktop development with C++» либо Windows 10
  SDK; `flutter doctor -v` покажет, что именно не видно.
