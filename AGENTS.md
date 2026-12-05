## Verification

Run `.\check.ps1` from the repository root. It is the single verification
command: it installs dependencies and runs analysis and tests for `core` and
`app`. On success it prints only `core: OK` and `app: OK`; on the first failure
it prints the package, the failed command and that step's output, then exits
nonzero.

## Agent skills

### Issue tracker

Issues and specs live as markdown files under `.scratch/`. See `docs/agents/issue-tracker.md`.

### Triage labels

Use the default labels: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, and `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

This is a single-context repo. See `docs/agents/domain.md`.
