# Publishing

How Wisp gets from `main` into Blish HUD's module repository, and what players see when it does. Checked against
Blish's own docs on 2026-12-22; the links are at the end. If this page and theirs disagree, theirs wins.

## How it works

Module authors publish through SSRD (<https://ssrd.blishhud.com>), Blish's dashboard. SSRD builds the module itself
from this repo's source, opens a pull request in [`blish-hud/bhud-pkgs`](https://github.com/blish-hud/bhud-pkgs), and a
Blish maintainer reviews it. Blish says a review takes from a few minutes to a week. Once it's merged, the release is
in the in-game module repository. The `.bhm` we test with is never uploaded.

There are two places to publish to:

- **Prerelease**: only players who turned on "Preview releases" in Blish's settings see it.
- **Public**: everyone sees it.

A published prerelease can be moved to public with **Promote to Public**. It's the same package, not a new build, so
the version number stays the same.

Prerelease is also the way to hand a fix to whoever reported a bug, so they can confirm it before everyone gets it.

## Once, before the first release

1. Sign in to SSRD. It needs a contributor account, which Freesnöw gives out on the Blish HUD Discord.
2. In SSRD, **Modules > Add Module**, paste `https://github.com/evannadeau/gw2-blish-wisp.git`, **Submit**, then
   **Register** on Wisp. SSRD picks up new pushes by itself, usually within about 10 minutes.
3. **Manage Profile** (top right): display name, avatar and links.
4. The module's **Profile** page:

   | Field | What it needs |
   | --- | --- |
   | Module Summary | Plain text, 200 characters at most. Also what Google shows. |
   | Module Hero | Square PNG, 192x192 to 256x256. The icons in `src/Wisp/ref` are too small (64x64 at most). |
   | Issues | `https://github.com/evannadeau/gw2-blish-wisp/issues/new?template=bug_report.yml` |
   | Suggestions | `https://github.com/evannadeau/gw2-blish-wisp/issues/new?template=idea.yml` |
   | Profile Page | Markdown, with screenshots, GIFs or a YouTube video. |
   | Show Publicly | Lists Wisp on <https://blishhud.com/modules>. |
   | Show in Rotation | Puts Wisp in the home page rotation. Needs the summary, the hero, a profile page (or a Mukluk showcase video) and one visible public release. |

**The namespace, `schmevn.wisp`, can never change after the first release.** Blish declines a release that changes it.

## Every release

1. **Version.** Bump `src/Wisp/manifest.json` and add the `CHANGELOG.md` entry in the same PR (`VERSIONING.md`). SSRD
   won't publish a version number that has already been released. The first prerelease is 0.19.10,
   and 1.0.0 is kept for the first public release.
2. **Build from a fresh clone**, because that's what SSRD does:
   `dotnet build src/Wisp/Wisp.csproj -c Release`. Load that `.bhm` in Blish and test it.
3. **Data.** If the release needs new data, `gw2-blish-wisp-data` is pushed first.
4. **Publish.** On the module's **Releases** page, check that the button shows the right version, then
   **Publish Build** and pick prerelease or public. The status goes to **PR Pending**.
5. **Release notes.** Select **Release Notes** on that release and write them now, before the PR is merged, because
   the merge is what posts them (next section).
6. **Watch the PR** in `bhud-pkgs`. A bot checks the URL, namespace, version and checksum, and lists the API
   permissions we ask for. Answer the reviewer there.
7. **After the merge**, the status is **Published**. Install Wisp from the in-game repository once, as a player would.

Found a bug while the PR is still pending? Push the fix to `main` and use **Rebuild Release**: same version, same PR.
After it's published, a fix needs a new version.

## What players see in Discord

Blish announces each release by itself in the release-feed channel of its Discord, and on blishhud.com, using our
release notes. Editing the notes later updates the Discord post. So the release notes are the announcement:

- Write them for a player who has never heard of Wisp (first release) or who has it installed (every one after).
- First release: one sentence on what Wisp is, three to six bullets on what it does, what it needs (API key
  permissions, Pathing and marker packs), then the credits to Quarry and Achievement Tracker.
- Later releases: only what changed for the player, from the `CHANGELOG.md` entry, without file names or internals.
- Markdown works. Use **Preview** before saving.

Questions come to the Blish Discord's [#help](https://discord.gg/qJdUhdG) channel, which the README points to.

## After a release

- **Error reports** in SSRD show crashes and logged errors, but only from players who run Blish's Error Submission
  Module. A quiet page doesn't prove there are no crashes. A report can be opened as a GitHub issue from there.
- **Something is badly broken:** publish a fix first if it can be quick. **Toggle Release Listing** hides a release
  from new installs. **Spoil Release** also disables it for everyone who has it, and only a Blish admin can undo
  that, so it's for crashes that take Blish down.

## Wisp against Blish's guidelines (2026-12-22, 0.15.0)

| Guideline | Wisp |
| --- | --- |
| Namespace starts with the author's handle, and is free | Yes. No `schmevn` in `bhud-pkgs`. |
| Depends on a released Blish version | Yes, `>=1.0.0`. |
| `contributors` in the manifest | Yes. |
| Builds from this repo alone | Yes, a fresh clone builds with 0 errors. |
| The `.pdb` is in the package | Yes. |
| API permissions explained, and optional where they can be | Yes, all three. |
| Player is told when a download or file write is blocked | Yes for the achievement data, the marker-pack index and saved progress. |
| Problems on the player's side aren't logged as errors | Yes for the data download. |
| On-screen drawing hides on the map and at character select | Yes, the guide wisps. |
| Settings are reachable from the module page | Yes, the Settings button. |
| The corner icon can be turned off | Yes, "Show corner icon". |
| No right-click menus | **No.** The corner icon and the lists have them; Blish recommends left-click menus. Left click on the corner icon opens the main window. |

**The first four rows are hard rules:** the namespace never changes, a public release never depends on a prerelease
Blish, Blish's repository needs `contributors`, and everything the build needs is in this repo or on NuGet. The other
rows are Blish's recommendations.

Known gaps, none of them blocking: a failed save of the player's progress for a reason other than access (a full disk,
a locked file) and an unreadable achievement data cache are logged as errors, and a blocked write of the story cache
or the Story Journal list only logs a warning, without telling the player.

## Sources

- [SSRD: registering](https://blishhud.com/docs/modules/ssrd/registering-modules),
  [releases](https://blishhud.com/docs/modules/ssrd/manage-releases),
  [profile](https://blishhud.com/docs/modules/ssrd/manage-profile),
  [error reports](https://blishhud.com/docs/modules/ssrd/error-reports)
- [Module citizen guides](https://blishhud.com/docs/modules/module-citizen/overview)
- [Manifest format](https://blishhud.com/docs/modules/overview/update-your-manifest)
