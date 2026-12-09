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

**Status:** ready-for-agent

- [ ] README называет фактический label приложения.
- [ ] README не утверждает, что проверка секретов — шаг 1.
- [ ] В спеке релизов нет устаревшего `ready-for-human` у тикета 04.
- [ ] В тикетах 02 и 05 чекбоксы соответствуют Comments; недоделанная проверка
      не отмечена как выполненная.
- [ ] `.\check.ps1` проходит (изменения только в markdown).

## Comments

- Закрытые спеки и тикеты MVP (`.scratch/mvp/`) не переписываются: это история.
