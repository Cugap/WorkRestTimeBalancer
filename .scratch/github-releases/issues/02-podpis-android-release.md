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

**Status:** ready-for-agent

- [ ] `key.properties` читается из `rootProject.file("key.properties")`, только
      если файл существует; отсутствие файла не ломает конфигурацию.
- [ ] Создана `signingConfigs.release` с `keyAlias`, `keyPassword`,
      `storeFile`, `storePassword` из `key.properties`; `storeFile` принимает
      абсолютный путь.
- [ ] `buildTypes.release` использует release-подпись при наличии файла и
      debug-подпись иначе; рядом комментарий, почему есть запасной вариант.
- [ ] `key.properties` и `*.jks` по-прежнему исключены `app/android/.gitignore`
      и не попадают в репозиторий.
- [ ] С `key.properties`, указывающим на upload-keystore, release APK
      подписан этим ключом: `keytool -printcert -jarfile` показывает тот же
      отпечаток, что `keytool -list -keystore`.
- [ ] Без `key.properties` release APK подписан debug-ключом и ставится поверх
      уже установленной debug-сборки.
- [ ] `.\check.ps1` проходит: `core: OK`, `app: OK`.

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
