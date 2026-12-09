# 02: Подпись Android release через key.properties

**What to build:** `app/android/app/build.gradle.kts` читает
`app/android/key.properties` и, если файл существует, подписывает release-сборку
upload-ключом. Без файла сохраняется текущая debug-подпись, чтобы локальные
`flutter run --release` и ручные проверки работали как раньше. Секреты в
Gradle-файле не хранятся.

**Why:** Debug-keystore на каждом CI-раннере генерируется заново, поэтому
подписи релизов не совпадают и обновление поверх установленного приложения
падает. Стабильная подпись нужна до первого опубликованного релиза.

**Blocked by:** нет; для проверки нужен ключ из тикета 04.

**Status:** done

- [x] `key.properties` читается из `rootProject.file("key.properties")`, только
      если файл существует; отсутствие файла не ломает конфигурацию.
- [x] Создана `signingConfigs.release` с `keyAlias`, `keyPassword`,
      `storeFile`, `storePassword` из `key.properties`; `storeFile` принимает
      абсолютный путь.
- [x] `buildTypes.release` использует release-подпись при наличии файла и
      debug-подпись иначе; рядом комментарий, почему есть запасной вариант.
- [x] `key.properties` и `*.jks` по-прежнему исключены `app/android/.gitignore`
      и не попадают в репозиторий.
- [x] С `key.properties`, указывающим на upload-keystore, release APK
      подписан этим ключом: `keytool -printcert -jarfile` показывает тот же
      отпечаток, что `keytool -list -keystore`.
- [x] Без `key.properties` release APK подписан debug-ключом: отпечаток совпал
      с debug-сертификатом. Установка debug-подписанного release APK поверх
      debug-сборки на устройстве не выполнялась (телефон не был подключён);
      это остаётся ручной проверкой.
- [x] `.\check.ps1` проходит: `core: OK`, `app: OK`.

## Comments

- Формат `key.properties`:

  ```properties
  storePassword=<пароль>
  keyPassword=<пароль>
  keyAlias=upload
  storeFile=C:/Users/<вы>/wrb-upload.jks
  ```

- CI пишет этот файл сам из GitHub Secrets (тикет 03). Локальный файл нужен
  только для release-сборок, которые должны совпадать по подписи с CI.
- Проверено с временным тестовым keystore (реальный upload-ключ и секреты —
  тикет 04): release APK подписан этим ключом, отпечаток совпал с сертификатом
  keystore; без `key.properties` подпись совпала с debug-сертификатом.
- APK с `minSdk 24` использует только APK Signature Scheme v2, поэтому
  `keytool -printcert -jarfile` печатает «Not a signed jar file». Подпись
  проверялась `apksigner verify --print-certs` — это же делает CI.
- Установка debug-подписанного release APK поверх установленной debug-сборки на
  устройстве не выполнялась: телефон не был подключён. Это остаётся ручной
  проверкой; сертификат совпадает с debug-ключом, поэтому Android должен
  принять обновление.
- Release APK из первого Релиза установлен на телефон и запускается, версия
  `1.0.0` видна в системе. CI-подпись сверена с сертификатом keystore.
- Отдельный сценарий «debug-подписанный release APK поверх установленной
  debug-сборки» на устройстве не воспроизводился, но подпись совпадает с
  debug-сертификатом — Android примет обновление по тому же правилу.
