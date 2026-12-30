# Versioning

Wisp uses `MAJOR.MINOR.PATCH`, set in `src/Wisp/manifest.json`, and the same number heads the
CHANGELOG entry. It's a 0.x module, so there is no 1.0 yet. 1.0.0 is the first public release
in Blish's module catalogue; 0.x versions can go there as prereleases (from 0.20).

## Rules

- **PATCH (0.12.x):** bug fixes, copy and docs changes, layout tweaks, small polish. Nothing the player has to learn.
- **MINOR (0.x.0):** something new or different the player can see: a new setting, window, feature, or a changed
  default or behavior. Resets PATCH to 0.
- **MAJOR (x.0.0):** reserved. 1.0.0 is the first public Blish catalogue release; after that, a break that discards saved
  settings or data.
- One PR, one bump, and never reuse a number. The exception is a build handed over for testing before its PR merges:
  each one gets its own number (0.16.0, then 0.16.1), never a suffix like `-test1`, so the version in Blish and in the
  log always says which build is running.
- A saved-settings migration (for example Hunt mode becoming Pack items) is at least a MINOR.

## History

0.1 to 0.11 followed these rules roughly (a feature bumped MINOR). From 0.12.0 on, the UI polish builds went out as
PATCH bumps, which is fine, but three later builds were features and should have been MINORs: 0.12.25 (Pack items),
0.12.27 (Nexus camera feed) and 0.12.23 (new quest clears the story pin). We don't renumber released builds. The next
feature build is **0.13.0**, and the scheme above applies from there.

0.24.1 also has features and a changed default, so by these rules it should have been 0.25.0. It keeps the number its design
was written under (`PROFILES-PAGE-DESIGN.md`).
