# WorkRestTimeBalancer

Приложение для баланса работы и отдыха в течение рабочего дня для Android, Windows и Linux.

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

# запуск на Linux
flutter run -d linux
```

На Linux для запуска и сборки нужен toolchain Flutter для десктопа: GTK 3,
`clang`, `cmake`, `ninja` и `pkg-config` (полный список — в разделе
[«Требования»](#требования)). Проверьте окружение командой `flutter doctor -v`:
у пункта Linux toolchain должна стоять галочка. Скрипты `check.ps1` и `build.ps1`
на Linux запускаются через PowerShell 7: `pwsh ./check.ps1` и
`pwsh ./build.ps1 ...`.

## Сборка

Собираются три платформы: Android, Windows и Linux. iOS выведен из MVP (см.
[docs/adr/0006-bez-ios-v-mvp.md](./docs/adr/0006-bez-ios-v-mvp.md)), а Linux
добавлен третьей целевой платформой (см.
[docs/adr/0012-linux-kak-celevaya-platforma.md](./docs/adr/0012-linux-kak-celevaya-platforma.md)).
Готовые сборки всех трёх платформ складываются в одну папку `dist\` в корне
репозитория.

### Одной командой

Из корня репозитория:

```powershell
.\build.ps1                               # release: Android + Windows на Windows, Linux на Linux
.\build.ps1 -Mode debug                   # debug-сборки выбранных платформ
.\build.ps1 -Target android               # только Android
.\build.ps1 -Target windows               # только Windows
.\build.ps1 -Target linux                 # только Linux (на Linux-хосте)
.\build.ps1 -Target android -SplitPerAbi  # отдельные APK под ABI (release)
.\build.ps1 -BuildName 1.0.0 -BuildNumber 999  # версия без правки pubspec
```

На Windows `-Target all` (и значение по умолчанию) собирает Android и Windows,
на Linux — только Linux. `-Target linux` собирается только на Linux-хосте:
Flutter не кросс-компилирует Linux с Windows, и на не-Linux хосте скрипт
завершается понятной ошибкой до вызова Flutter. На Linux команды запускаются
через PowerShell 7:

```bash
pwsh ./build.ps1 -Target linux
pwsh ./build.ps1 -Target linux -Mode debug
pwsh ./build.ps1 -BuildName 1.0.0 -BuildNumber 999
```

Скрипт делает `flutter pub get`, собирает выбранные платформы и перезаписывает
`dist\android`, `dist\windows` и `dist\linux`. Для Android он всегда добавляет
`-P kotlin.incremental=false` — обход известного падения Gradle на инкрементальном
Kotlin-кеше (см. «Решение проблем»).

`-BuildName` и `-BuildNumber` передаются в `flutter build apk` и
`flutter build windows` и переопределяют `version` из `app/pubspec.yaml`: на
Android это `versionName` и `versionCode`, на Windows — версия файла (номер
сборки идёт в четвёртую часть). Для Linux те же параметры передаются в
`flutter build linux` как `--build-name` и `--build-number`. Без этих параметров
берётся `version` из pubspec. Ту же схему использует CI — см.
[«Релизы»](#релизы).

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
  linux\
    work_rest_time_balancer\
      work_rest_time_balancer
      data\
      lib\
```

Windows- и Linux-сборку копируйте целиком: `.exe` не работает без соседних
`data\` и DLL, а Linux-бинарник — без соседних `data/` и `lib/`. Папка `dist\` в
репозиторий не попадает.

### Требования

| Что | Версия и зачем |
| --- | --- |
| Flutter | 3.47+ (приносит Dart 3.13); `flutter --version` |
| Android SDK | платформа `android-37` — её требует `compileSdk 37` из-за `flutter_local_notifications`; build-tools 36+; принятые лицензии |
| JDK | 17+; Flutter берёт JBR из Android Studio, пока путь не задан через `flutter config --jdk-dir`. `java` из PATH не используется |
| Visual Studio | workload «Desktop development with C++» и Windows 10 SDK — только для сборки под Windows |
| Windows | включённый режим разработчика — иначе `flutter pub get` не создаст symlink-ссылки плагинов (см. «Решение проблем») |
| Linux-сборка | Ubuntu 22.04 (glibc 2.35) как база Сборки, только x86_64; пакеты `clang`, `cmake`, `ninja-build`, `pkg-config`, `libgtk-3-dev`, `libx11-dev`, `libxi-dev`, `liblzma-dev`, `libstdc++-12-dev` |
| PowerShell 7 | `pwsh` — для `build.ps1` и `check.ps1` на Linux |

Одного взгляда на окружение достаточно:

```powershell
flutter doctor -v
```

У Android toolchain, Visual Studio и Linux toolchain должны стоять галочки для
тех платформ, на которых вы работаете.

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

Пошаговая проверка строгого режима на Windows, Android и Linux — в
[`docs/agents/strict-mode-verification.md`](./docs/agents/strict-mode-verification.md):
удержание окна, заблокированный экран и ограничения платформ; Linux-часть — в
разделе «Строгий режим»
[`docs/agents/linux-verification.md`](./docs/agents/linux-verification.md).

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

Проверка строгого режима на Windows, Android и Linux — в
[`docs/agents/strict-mode-verification.md`](./docs/agents/strict-mode-verification.md):
удержание окна из трея, все мониторы, «Закончить сейчас» и ограничения
платформ.

### Linux

```bash
# из корня репозитория: собрать и положить bundle в dist/linux/work_rest_time_balancer
pwsh ./build.ps1 -Target linux

# либо вручную из app/
cd app
flutter pub get

flutter build linux --debug    # app/build/linux/x64/debug/bundle/work_rest_time_balancer
flutter build linux --release  # app/build/linux/x64/release/bundle/work_rest_time_balancer

flutter run -d linux           # запуск с горячей перезагрузкой
```

Linux-сборка собирается только на Linux-хосте; `-Target linux` на Windows
завершается ошибкой до вызова Flutter. `build.ps1` копирует bundle в
`dist/linux/work_rest_time_balancer/` и выставляет главному файлу бит
исполняемости. Копируйте папку целиком: бинарник не работает без соседних
`data/` и `lib/`.

Зависимости сборки на Ubuntu 22.04:

```bash
sudo apt-get update
sudo apt-get install -y clang cmake ninja-build pkg-config libgtk-3-dev \
  libx11-dev libxi-dev liblzma-dev libstdc++-12-dev
```

База Сборки — Ubuntu 22.04 (glibc 2.35), архитектура x86_64: дистрибутивы со
старой glibc и ARM64 в первой версии не поддерживаются. На Linux `build.ps1`
требует PowerShell 7 (`pwsh`); как и на других платформах, `build.ps1` умеет
`-BuildName` и `-BuildNumber`.

Ограничения Linux, установка из Релиза и ручная проверка описаны ниже — в
разделе «Установка → Linux» и
[`docs/agents/linux-verification.md`](./docs/agents/linux-verification.md).
Строгий режим на Linux, его границы X11 и Wayland и решение — в
[ADR-0013](./docs/adr/0013-strogiy-rezhim-na-linux.md) и разделе «Строгий
режим» чек-листа.

## Релизы

**Релиз** — это [Сборка](#сборка), опубликованная в
[GitHub Releases](https://github.com/Cugap/WorkRestTimeBalancer/releases): тег,
автоматические заметки и файлы для Android, Windows и Linux. Публикует Релизы
workflow [`.github/workflows/check.yml`](./.github/workflows/check.yml); папка
`dist\` — это ещё не Релиз. Термины «Релиз» и «Сборка» различаются в
[GLOSSARY.md](./GLOSSARY.md).

### Когда создаётся Релиз

Релиз создаётся автоматически после push в `main`, если в push есть изменения в
`app/**` или `core/**` и job `check` завершился зелёным. После зелёного `check`
запрашивается одно подтверждение на гейте `approve` (`environment: release`): оно
нужно до подписи Android-APK и до публикации. Сборки трёх платформ идут
параллельными job'ами: `build-android` (`ubuntu-latest`), `build-windows`
(`windows-latest`) и `build-linux` (`ubuntu-22.04`). `build-windows` и
`build-linux` стартуют сразу после `check`, а `build-android` ждёт
подтверждения, потому что подписывает APK upload-ключом. Каждый build-job
проверяет и загружает готовый ассет artifact-ом, после чего job `release`
(`windows-latest`) только скачивает три artifact-а, считает `SHA256SUMS.txt` и
публикует Релиз с тремя Сборками. Красный `check.ps1` Релиз не выпускает.
Подробнее о схеме — в
[ADR-0014](./docs/adr/0014-parallelnaya-sborka-v-ci.md).

Вручную — Actions → Check → Run workflow на ветке `main` (`workflow_dispatch`).
Проверка, подтверждение и сборка трёх платформ проходят заново, а Релиз получает
новый номер сборки. Ручной запуск нужен, если автоматический не сработал, для
перевыпуска или для проверки изменений в самом workflow; на другой ветке
`workflow_dispatch` выполняет только `check`.

Push, меняющий только `docs/**`, `.scratch/**`, `.github/**`, `build.ps1` или
`check.ps1`, workflow не запускает и Релиз не создаёт: триггер ограничен путями
`app/**` и `core/**`. PR и push в не-`main` ветки проходят только job `check` —
Сборки и Релиза для них нет.

Если подряд приходит несколько push в `main`, выполняющийся Релиз не
обрывается: правило concurrency стоит на job'е `release`, GitHub оставляет
только самый свежий ожидающий запуск, поэтому промежуточный push может остаться
без Релиза.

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
Assets. В Релизе ровно четыре файла:

| Файл | Что внутри |
| --- | --- |
| `work_rest_time_balancer-<version>-build.<run_number>-android.apk` | Универсальный APK для всех ABI, подписанный upload-ключом |
| `work_rest_time_balancer-<version>-build.<run_number>-windows-x64.zip` | Папка `work_rest_time_balancer/` целиком: `.exe`, `data/`, DLL |
| `work_rest_time_balancer-<version>-build.<run_number>-linux-x64.tar.gz` | Папка `work_rest_time_balancer/` целиком: исполняемый файл, `data/`, `lib/`; бит исполняемости сохранён |
| `SHA256SUMS.txt` | SHA-256 всех трёх архивов в формате `<hash>  <filename>` |

Три Сборки собираются параллельными job'ами `build-android` (`ubuntu-latest`),
`build-windows` (`windows-latest`) и `build-linux` (`ubuntu-22.04`), а job
`release` только скачивает готовые artifact-ы и публикует их вместе с
`SHA256SUMS.txt`. Linux-архив собирается в job `build-linux` (`ubuntu-22.04`,
база glibc 2.35, x86_64); в корне архива лежит папка
`work_rest_time_balancer/`.

Например, для `v1.0.0+build.42`:
`work_rest_time_balancer-1.0.0-build.42-android.apk`,
`work_rest_time_balancer-1.0.0-build.42-windows-x64.zip` и
`work_rest_time_balancer-1.0.0-build.42-linux-x64.tar.gz`.

Релиз публикуется сразу, не черновиком и не pre-release, и помечается как
latest. Заметки генерирует GitHub (`--generate-notes`): список PR и коммитов с
прошлого тега. Первый Релиз не имеет прошлого тега, поэтому его заметки включают
всю историю репозитория — это ожидаемо.

### Проверка контрольных сумм

Скачайте все четыре файла в одну папку. В PowerShell:

```powershell
Get-FileHash .\work_rest_time_balancer-1.0.0-build.42-android.apk -Algorithm SHA256
Get-FileHash .\work_rest_time_balancer-1.0.0-build.42-windows-x64.zip -Algorithm SHA256
Get-FileHash .\work_rest_time_balancer-1.0.0-build.42-linux-x64.tar.gz -Algorithm SHA256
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

#### Linux

Распакуйте архив и запустите бинарник из распакованной папки:

```bash
tar -xzf work_rest_time_balancer-1.0.0-build.42-linux-x64.tar.gz
./work_rest_time_balancer/work_rest_time_balancer
```

Архив сохраняет бит исполняемости главного файла, поэтому `chmod +x` не нужен.
Запускайте бинарник из папки `work_rest_time_balancer/`: рядом лежат `data/` и
`lib/`, поэтому копируйте папку целиком, если переносите её в другое место.
Нужны x86_64 и glibc 2.35+ (Ubuntu 22.04 или новее).

**Ограничения Linux.**

- **Строгий режим — с границами X11 и Wayland.** Доступен только при
  работающем хосте StatusNotifierItem (в KDE он есть, в GNOME — расширение
  AppIndicator): без трея переключатель «Строгий режим» неактивен с пояснением,
  а сохранённый или импортированный `strictMode` выключается. На X11 удержание
  полное в пределах возможностей оконного менеджера: окно без рамки на всех
  мониторах, поверх всех, липкое на рабочих областях, возвращается при
  сворачивании и потере фокуса, закрытие перехватывается. На Wayland — лучшее
  усилие: полноэкранно на текущем мониторе и перехват закрытия, без гарантии
  фокуса и «поверх всех»; смена рабочей области может увести окно. Блокировка
  экрана и сон не преодолеваются.
  Границы решения — в
  [ADR-0013](./docs/adr/0013-strogiy-rezhim-na-linux.md).
- **Напоминания только пока приложение запущено.** После выхода приложения
  напоминаний нет; это прямо написано в настройках.
- **Трей требует хоста StatusNotifierItem.** В KDE он есть, в GNOME нужно
  расширение AppIndicator (в Ubuntu включено). Без хоста трей не поднимается:
  переключатель «Сворачивать в трей» неактивен с пояснением, а окно закрывается
  как обычно — спрятать его навсегда невозможно; строгий режим также недоступен
  (см. выше). «Запускать вместе с системой» работает и без трея.
- **Wayland.** Приложение работает, но показ скрытого окна из трея, показ по
  клику на уведомление и удержание строгого режима — лучшее усилие
  (`gtk_window_present`, полноэкранный режим); композитор может не дать фокус и
  не удержать окно поверх других. X11 и Wayland поддерживаются в объёме
  возможностей платформы.
- **Автозапуск.** Включение пишет `work-rest-time-balancer.desktop` в
  `$XDG_CONFIG_HOME/autostart` (`~/.config/autostart`, если переменная не
  задана). При входе в систему окно показывается как обычное видимое.
- **Только `tar.gz`.** Форматов `.deb`, AppImage, Flatpak и snap, а также ARM64 и
  дистрибутивов со старой glibc в первой версии нет.

Пошаговая ручная проверка Linux-Сборки — в
[`docs/agents/linux-verification.md`](./docs/agents/linux-verification.md).
Строгий режим на Linux проверяется по разделу «Строгий режим» того же
чек-листа; общий чек-лист строгого режима для трёх платформ — в
[`docs/agents/strict-mode-verification.md`](./docs/agents/strict-mode-verification.md).

### Секреты GitHub и ключ подписи

Job `build-android` требует четыре секрета репозитория:

| Секрет | Что хранит |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | upload-keystore (`.jks`), закодированный в base64 |
| `ANDROID_KEYSTORE_PASSWORD` | пароль keystore |
| `ANDROID_KEY_ALIAS` | alias ключа |
| `ANDROID_KEY_PASSWORD` | пароль ключа |

Перед сборкой job `build-android` проверяет, что все четыре заданы, и при
отсутствии хотя бы одного падает до сборки; секреты заданы на уровне
репозитория, поэтому `build-android` читает их без окружения `release`.
Debug-подписанный APK в Релиз не попадёт. Job `release` секреты подписи не
использует: он только скачивает готовые artifact-ы и публикует Релиз.
Подтверждение запрашивается один раз на гейте `approve` (`environment: release`)
до подписи APK и публикации — см.
[ADR-0014](./docs/adr/0014-parallelnaya-sborka-v-ci.md). Настройка keystore и
секретов — разовая ручная операция из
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
файловая версия с `999` в четвёртой части, а Linux-Сборка получит те же
`--build-name` и `--build-number`. Без `-BuildName`/`-BuildNumber` берутся
значения из `pubspec.yaml`. Ту же схему использует CI: версия из pubspec, номер
сборки — `github.run_number`.

Спецификация процесса — в
[`.scratch/github-releases/spec.md`](./.scratch/github-releases/spec.md).

## Решение проблем

- **Релиз ждёт подтверждения** — после зелёного `check` запуск останавливается
  на гейте `approve` (job «Approve release», окружение `release`); подтвердите
  запуск в разделе Actions. До подтверждения `build-windows` и `build-linux` уже
  собираются, а `build-android` и `release` ждут. Если подтверждение отклонено,
  Релиза не будет — см. [ADR-0014](./docs/adr/0014-parallelnaya-sborka-v-ci.md).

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
- **На Linux `flutter doctor` не видит Linux toolchain или сборка падает на
  GTK/pkg-config** — установите нативные зависимости:

  ```bash
  sudo apt-get update
  sudo apt-get install -y clang cmake ninja-build pkg-config libgtk-3-dev \
    libx11-dev libxi-dev liblzma-dev libstdc++-12-dev
  ```

  Если `pkg-config` не находит `gtk+-3.0`, `x11` или `xi`, не хватает
  `libgtk-3-dev`, `libx11-dev` или `libxi-dev` соответственно. На не-Linux хосте
  `-Target linux` тоже завершится ошибкой: Linux собирается только на Linux.
- **В GNOME нет значка в трее** — нужен хост StatusNotifierItem: расширение
  AppIndicator (в Ubuntu включено по умолчанию). В стандартном GNOME установите
  расширение и перезайдите в сессию. Без хоста приложение не поднимает трей:
  переключатели «Сворачивать в трей» и «Строгий режим» неактивны с
  пояснениями, а окно закрывается штатно; установить расширение за
  пользователя приложение не может.
- **`build.ps1` или `check.ps1` не запускаются на Linux** — нужен PowerShell 7
  (`pwsh`), установленный по инструкции Microsoft для вашего дистрибутива.
  Запускайте `pwsh ./check.ps1` и `pwsh ./build.ps1 -Target linux` (или просто
  `pwsh ./build.ps1`: на Linux `-Target all` собирает Linux).
- **Linux-бинарник не запускается на старом дистрибутиве** — Сборка собрана на
  Ubuntu 22.04 и требует glibc 2.35+, только x86_64. На более старых системах и
  ARM64 запускайте сборку из исходников или обновите дистрибутив.

## Лицензия

Проект распространяется под открытой лицензией MIT — см. [LICENSE](./LICENSE).
