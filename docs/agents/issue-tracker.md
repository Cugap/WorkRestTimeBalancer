# Issue tracker: Local Markdown

Issues and specs for this repo live as markdown files in `.scratch/`.

## Conventions

- One feature per directory: `.scratch/<feature-slug>/`
- The spec is `.scratch/<feature-slug>/spec.md`
- Implementation issues are one file per ticket at `.scratch/<feature-slug>/issues/<NN>-<slug>.md`, numbered from `01`, never a single combined tickets file
- Status is recorded as a bold line `**Status:** <role>` near the top of the spec and of every ticket file (see `triage-labels.md` for the role strings)
- Comments and conversation history append to the bottom of the file under a `## Comments` heading

## Status

The canonical status line is exactly `**Status:** <role>`: bold `Status`, a colon, a space, then a role string. Tickets and specs use the same syntax.

Ticket example, as in `.scratch/agent-environment/issues/03-format-trekera.md`:

```md
**Status:** ready-for-agent
```

Finished ticket example, as in `.scratch/mvp/issues/01-karkas-i-rabochiy-den.md`:

```md
**Status:** done
```

The spec status follows its ticket set: the spec is `**Status:** ready-for-agent` while at least one ticket in that feature is open, and `**Status:** done` once every ticket is closed (`wontfix` counts as closed). Example, as in `.scratch/mvp/spec.md`:

```md
**Status:** done
```

The triage roles (`ready-for-agent` etc.) only describe whether work can start, so a ticket finished as done must not keep them.

## When a skill says "publish to the issue tracker"

Create a new file under `.scratch/<feature-slug>/` (creating the directory if needed).

## When a skill says "fetch the relevant ticket"

Read the file at the referenced path. The user will normally pass the path or the issue number directly.

## Wayfinding operations

Used by `/wayfinder`. The **map** is a file with one **child** file per ticket.

- **Map**: `.scratch/<effort>/map.md` (the Notes / Decisions-so-far / Fog body).
- **Child ticket**: `.scratch/<effort>/issues/NN-<slug>.md`, numbered from `01`, with the question in the body. A `Type:` line records the ticket type (`research`/`prototype`/`grilling`/`task`); a `**Status:**` line records `claimed`/`resolved`.
- **Blocking**: a `Blocked by: NN, NN` line near the top. A ticket is unblocked when every file it lists is `resolved`.
- **Frontier**: scan `.scratch/<effort>/issues/` for files that are open, unblocked, and unclaimed; first by number wins.
- **Claim**: set `**Status:** claimed` and save before any work.
- **Resolve**: append the answer under an `## Answer` heading, set `**Status:** resolved`, then append a context pointer (gist + link) to the map's Decisions-so-far in `map.md`.
