# 04: Upload-keystore и GitHub Secrets

**What to build:** Одноразовая ручная настройка стабильной подписи Android:
создать upload-keystore, сохранить пароли в менеджере секретов, положить ключ в
надёжный бэкап и добавить четыре GitHub Secrets, которые читает job `release`:
`ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`,
`ANDROID_KEY_PASSWORD`. Дополнительно можно завести локальный
`app/android/key.properties`, чтобы локальные release-сборки совпадали по
подписи с CI.

**Why:** Без стабильного ключа каждый релиз подписан по-разному, и Android не
даёт обновить приложение поверх установленного. Секреты не должны храниться в
репозитории или проходить через переписку.

**Blocked by:** нет; нужен до сквозной проверки тикета 03.

**Status:** done

- [x] Создан keystore, например:

      ```powershell
      & "C:\Program Files\Android\Android Studio\jbr\bin\keytool.exe" -genkeypair `
        -v -keystore $env:USERPROFILE\wrb-upload.jks -keyalg RSA -keysize 2048 `
        -validity 10000 -alias upload
      ```

- [x] Пароли store и key сохранены в менеджере секретов; alias записан
      (`upload`).
- [x] `wrb-upload.jks` лежит в надёжном месте и имеет минимум два бэкапа в
      разных местах. Потеря ключа означает, что установленные копии нельзя
      обновить — только удалить и поставить заново.
- [x] В GitHub → Settings → Secrets and variables → Actions добавлены четыре
      секрета; `ANDROID_KEYSTORE_BASE64` — одна строка без переводов строк:

      ```powershell
      [Convert]::ToBase64String([IO.File]::ReadAllBytes("$env:USERPROFILE\wrb-upload.jks"))
      ```

- [x] Base64-строка из секрета при декодировании даёт файл с тем же SHA-256, что
      исходный keystore.
- [ ] (Опционально) В `app/android/key.properties` записаны пароли и
      `storeFile=C:/Users/<вы>/wrb-upload.jks`; локальная release-сборка
      подписана тем же ключом, что CI.
- [x] Секреты не попали в репозиторий, логи, скриншоты, issues или чат;
      `key.properties` и `*.jks` остаются вне git.
- [x] Зафиксировано, что первая установка release APK на телефон требует
      экспорта данных и удаления debug-сборки: подписи разные.

## Comments

- `gh` в PATH не установлен; секреты можно добавить через веб-интерфейс GitHub,
  а `gh` поставить отдельно, если удобнее.
- При выполнении можно использовать визард: он проводит по шагам и не просит
  вставлять пароли в переписку.
- Код и workflow готовы; ключ и секреты при реализации фичи не создавались — это
  остаётся ручным шагом. Пока секретов нет, job `release` падает до сборки с
  сообщением о недостающих секретах (так и задумано), поэтому первый
  `workflow_dispatch` возможен только после этого тикета.
- Keystore найден: `C:\Users\rusia\wrb-upload.jks`, формат PKCS#12 (так создаёт
  keytool из JDK 17+), 2712 байт, SHA-256
  `f2a9d8b80512ef782b86945b6ebc698b600946de0d817928cde124381179a9e9`.
  Alias и пароли не проверялись: они не должны проходить через переписку.
- Base64 для `ANDROID_KEYSTORE_BASE64` скопирован в буфер обмена через
  `Set-Clipboard`; значение в чат и логи не выводилось. После добавления секрета
  можно сверить SHA-256 декодированного файла с указанным выше.
- `git ls-files` не содержит `key.properties`, `*.jks` или `*.keystore`;
  `app/android/.gitignore` по-прежнему их исключает.
- Осталось: подтвердить, что пароли сохранены в менеджере секретов, и сделать
  минимум два бэкапа keystore; локальный `app/android/key.properties`
  опционален. Четыре GitHub Secrets добавлены.
- Четыре секрета добавлены через `gh secret set` (gh 2.106.1, аккаунт `Cugap`):
  `ANDROID_KEYSTORE_BASE64` и `ANDROID_KEY_ALIAS=upload` — программно из файла,
  пароли введены владельцем скрытым вводом. `gh secret list` подтверждает все
  четыре имени.
- Base64, отправленный в секрет, при декодировании даёт те же байты: SHA-256
  совпал с keystore (`f2a9…a9e9`). GitHub не отдаёт значения секретов, поэтому
  окончательное подтверждение — проверка подписи APK в job `release`.
- Второго пароля при создании не было: keytool из JDK 17+ для PKCS#12 использует
  пароль keystore и для ключа. Поэтому в `ANDROID_KEYSTORE_PASSWORD` и
  `ANDROID_KEY_PASSWORD` записан один и тот же пароль.
- Пароли сохранены в менеджере, alias `upload` записан, у keystore есть минимум
  два бэкапа — подтверждено владельцем.
- Первый Релиз `v1.0.0+build.12` собран и подписан этим ключом; job `release`
  прошёл проверку подписи, значит keystore, alias и оба пароля верны.
- При настройке через `gh secret set` из PowerShell нельзя передавать base64
  через pipe: `$OutputEncoding` добавляет UTF-8 BOM, и job падает с «not valid
  base64». Секреты перезаписаны через `--body`; при повторной настройке
  использовать `--body` или файл без BOM.
- Опциональный локальный `app/android/key.properties` не создавался:
  CI-подпись проверена реальным Релизом, локальная копия не обязательна.
