# Git conventions

How commits, pull requests and branches are named and cleaned up in this repo.
Applies to everyone, human or agent. The PR title becomes the squash commit on `main`,
so it is held to the same format as a commit message.

## Commit and PR title

`type(scope): summary`

- **type**: `feat`, `fix`, `docs`, `refactor`, `test`, `chore`, `ci`, `revert`.
- **scope** (optional): the area, for example `target-list`, `inspector`, `guide`, `settings`, `data`.
- **summary**: imperative, lower case, no trailing period, under 72 characters. Say what changes
  for the user, not how it was built.
- **Breaking change**: add `!` after the scope, and explain in the body.
- **Do not** put the module version in the title and do not start a title with "Wisp".
  The version lives in `manifest.json` and `CHANGELOG.md`.

Examples:

- `feat(target-list): add single-line row layout`
- `fix(inspector): keep the Clear button clickable`
- `docs: add git conventions`

## Pull request body

Four sections, in this order:

1. **Why**: the problem or request, in plain words.
2. **What changes**: the user-visible changes, then the notable code changes.
3. **Testing**: what was run and what was not (in-game checks are listed as not run unless they were).
4. **Notes**: risks, follow-ups, anything a reviewer should look at first.

One change per PR. A release PR also bumps the version in `manifest.json` and adds a `CHANGELOG.md` entry.

## Branches

`<type>/<short-description>`, lower case, hyphens: `feat/target-list-rows`, `fix/inspector-clear`.
The type is one of the commit types above.

- Branch from an up-to-date `main`. Never commit to `main`. Never force-push.
- Short lived: one branch per PR, opened when the work starts, merged or closed within days.
- Squash merge only. GitHub deletes the remote branch on merge (repo setting).
- After a merge, delete the local branch and remove its worktree the same day.
  Worktrees live next to the repo and are removed with `git worktree remove <path>`.
- Throwaway spikes use `chore/` and are deleted when the question is answered. They are never merged.
- Anything unmerged and not worth finishing is deleted, not parked. Ideas go in `docs/BACKLOG.md`.
