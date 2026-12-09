# 01: Параметры версии в build.ps1

**What to build:** `build.ps1` получает необязательные параметры `-BuildName` и
`-BuildNumber`. Когда они заданы, скрипт передаёт их в `flutter build apk` и
`flutter build windows`; без параметров команды сборки остаются прежними.
Параметры нужны CI, чтобы подставить версию из `app/pubspec.yaml` и номер сборки
`github.run_number`, не меняя pubspec.

**Why:** Сейчас версия и номер сборки берутся только из `app/pubspec.yaml`, и CI
не может выставить монотонный `versionCode` для каждого релиза. Ручная правка
pubspec ботом создавала бы лишние коммиты и расходилась бы с локальной сборкой.

**Blocked by:** нет.

**Status:** done

- [x] В `param()` добавлены необязательные `[string]$BuildName` и
      `[string]$BuildNumber`; справка и примеры обновлены.
- [x] Если параметр задан, к аргументам `flutter build apk` и
      `flutter build windows` добавляются `--build-name` и `--build-number`
      соответственно; к `flutter pub get` они не добавляются.
- [x] Без параметров командные строки сборки не меняются.
- [x] `.\build.ps1 -Target android -BuildName 1.0.0 -BuildNumber 999` собирает
      APK, у которого `versionName` = 1.0.0 и `versionCode` = 999 (проверить
      `aapt dump badging` / `apkanalyzer` из Android SDK).
- [x] `.\build.ps1 -Target windows -BuildName 1.0.0 -BuildNumber 999` собирает
      exe, у которого файловая версия оканчивается на 1.0.0.999 (свойства файла
      → «Подробно»).
- [x] `dist/android` и `dist/windows` сохраняют прежние имена файлов.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- Версия из `app/pubspec.yaml` остаётся ручной; суффикс `+1` в pubspec нужен
  локальным сборкам и CI не используется.
- Для split-per-ABI Flutter сам добавляет множитель ABI к `versionCode`; это
  поведение не меняется, но в релизе используется универсальный APK.
- Проверено: `aapt dump badging` показал `versionName='1.0.0'` и
  `versionCode='999'`; Windows-exe получил файловую версию `1.0.0.999`; без
  параметров командные строки остались прежними; `.\check.ps1` — `core: OK`,
  `app: OK`.
- Аргументы версии вынесены в общий `$versionArguments`, чтобы не дублировать
  блоки для APK и Windows.
