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

**Status:** ready-for-human

- [x] Создан keystore, например:

      ```powershell
      & "C:\Program Files\Android\Android Studio\jbr\bin\keytool.exe" -genkeypair `
        -v -keystore $env:USERPROFILE\wrb-upload.jks -keyalg RSA -keysize 2048 `
        -validity 10000 -alias upload
      ```

- [ ] Пароли store и key сохранены в менеджере секретов; alias записан
      (`upload`).
- [ ] `wrb-upload.jks` лежит в надёжном месте и имеет минимум два бэкапа в
      разных местах. Потеря ключа означает, что установленные копии нельзя
      обновить — только удалить и поставить заново.
- [ ] В GitHub → Settings → Secrets and variables → Actions добавлены четыре
      секрета; `ANDROID_KEYSTORE_BASE64` — одна строка без переводов строк:

      ```powershell
      [Convert]::ToBase64String([IO.File]::ReadAllBytes("$env:USERPROFILE\wrb-upload.jks"))
      ```

- [ ] Base64-строка из секрета при декодировании даёт файл с тем же SHA-256, что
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
- Осталось: сохранить пароли в менеджере секретов и записать alias (`upload`),
  сделать минимум два бэкапа keystore, добавить четыре GitHub Secrets,
  (опционально) завести локальный `app/android/key.properties`.
