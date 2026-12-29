## Verification

Run `dotnet test` from the repository root. It is the single verification
command: it builds the solution (analyzers and `TreatWarningsAsErrors=true` are
enforced through the build) and runs both xUnit test suites, `Core.Tests` and
`App.Tests` (the latter uses Avalonia.Headless.XUnit and needs no display, X11
or Wayland). The same command works on Linux and Windows; no PowerShell wrapper
is used.

Prerequisites: .NET SDK `10.0.405` (pinned in `global.json`) and the Android
toolchain (`dotnet workload install android`, JDK 17–21, recommended 21, Android
SDK platform `android-36` and `build-tools;36.0.0`, `JAVA_HOME` and
`ANDROID_HOME`/`ANDROID_SDK_ROOT`), because the solution includes the Android
head. Desktop builds need no MSVC, GTK, CMake or ninja. Details and a local
environment example: `docs/build.md`.

## Agent skills

### Issue tracker

Issues and specs live as markdown files under `.scratch/`. See `docs/agents/issue-tracker.md`.

### Triage labels

Use the default labels: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, and `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

This is a single-context repo. See `docs/agents/domain.md`.
