# 03: README и трекер: факты вместо расхождений

**What to build:** Привести к фактам расхождения, найденные ревью:

- `README.md:374` — в Settings → Apps приложение называется
  `work_rest_time_balancer`, а не «Work Rest Time Balancer»
  (`app/android/app/src/main/AndroidManifest.xml:17`,
  `docs/agents/android-verification.md:4-5`).
- `README.md:400` — «Первым шагом job проверяет…» заменить на «Перед сборкой
  job проверяет…»: checkout — шаг 1, проверка секретов — шаг 2.
- `.scratch/github-releases/spec.md:170` — тикет 04 давно `done`, а не
  `ready-for-human`.
- `.scratch/github-releases/issues/02-podpis-android-release.md` — чекбокс про
  установку debug-подписанного release APK поверх debug-сборки не выполнялся
  (это сказано в Comments); отметить фактическое состояние, а не имитировать
  проверку.
- `.scratch/github-releases/issues/05-readme-i-proverka-reliza.md` — чекбокс про
  видимость `versionName` и `versionCode` в системных сведениях: realme UI не
  показывает `versionCode`, это признано в Comments. Переформулировать под
  фактическую проверку (`versionName` виден; рост `versionCode` подтверждён
  установкой поверх).

**Why:** README уводит пользователя к несуществующей записи в настройках;
трекер выдаёт непроверенное за проверенное. Ревью нашло это как
несогласованности документации.

**Status:** done

- [x] README называет фактический label приложения.
- [x] README не утверждает, что проверка секретов — шаг 1.
- [x] В спеке релизов нет устаревшего `ready-for-human` у тикета 04.
- [x] В тикетах 02 и 05 чекбоксы соответствуют Comments; недоделанная проверка
      не отмечена как выполненная.
- [x] `.\check.ps1` проходит (изменения только в markdown).

## Comments

- Закрытые спеки и тикеты MVP (`.scratch/mvp/`) не переписываются: это история.
- 2026-12-09: факты сверены с `AndroidManifest.xml:17` (label
  `work_rest_time_balancer`), `docs/agents/android-verification.md:4-5`,
  `check.yml` (шаг 1 — checkout, шаг 2 — проверка секретов) и Comments тикетов
  02 и 05.
- `.\check.ps1` прошёл (`core: OK`, `app: OK`) в этом worktree на ветке тикета
  с изолированным `PUB_CACHE`: общий pub-кэш машины содержит пустые каталоги
  пакетов (`flutter_local_notifications_windows-3.1.1`,
  `windows_file_picker-2.0.1`, `shared_preferences_windows-2.4.1`,
  `path_provider_windows-2.3.0`, `jni-1.1.2`), из-за чего `flutter analyze`
  падает без свежего кэша. Первый `pub get` со свежим кэшем упал на symlink
  support (Developer Mode выключен), повторный запуск прошёл.
