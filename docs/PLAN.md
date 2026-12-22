# Plan

> **Reading this in the public repo?** `docs/DECISIONS.md` (the decision log) and `docs/COMPLETED.md`
> (the completed-phase archive) are cited throughout. They live in my private working repo, along with
> the other archive-only docs. The citations stay as they are: they point at a record that exists, just
> not here.

The work is phased, and phases are grouped into batches. Each batch ends with a build I load-test in
Blish before the next one starts. Each phase's Status line is updated as work lands, and it records what
is true, not what's hoped for.

No batch is active. Every phase through Batch J (Phases 0–61) is done, confirmed in-game and moved to
`docs/COMPLETED.md`, where you can search by phase number or batch name. Milestones and the publish gate are in `docs/ROADMAP.md`; the release steps are in `docs/PUBLISHING.md`. This file was cut back
to status only on 2026-09-21. The batch summaries it used to repeat are in ROADMAP and COMPLETED.

## Released

Wisp's releases are in `CHANGELOG.md`, versioned per `docs/VERSIONING.md`. The 2.0.0 to 2.0.7 entries
there are the Quarry releases Wisp started from (README, History); their phases are in COMPLETED.md.

## What's next

Bugs and ideas are in this repo's GitHub issues and `docs/BACKLOG.md`. Anything picked up becomes a
phase here. The next milestone is 2.1, fresh data and polish (ROADMAP, settled 2026-09-24); RC4 is now
2.2.

## Backlog

The backlog moved to `docs/BACKLOG.md` (2026-09-06) so ideas can pile up without cluttering this file.
An idea lives there until it's scheduled. Then it becomes a phase here and is deleted from the backlog.
Rejected ideas go to that file's Closed section with a reason. The out-of-scope list is there too.
