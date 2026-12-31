# Contributing

Wisp takes contributions as issues. Pull requests are by agreement: open an issue first, and if the
change fits I'll say so there before you write it.

## What to open

- **Found a bug?** Report it from Wisp itself, on the Settings tab under Support (0.30.2 or later), or use the [bug report template](.github/ISSUE_TEMPLATE/bug_report.yml).
- **Data looks wrong** (wrong objective, wrong location, or the API ticks the wrong one)? Use the
  [data error template](.github/ISSUE_TEMPLATE/data_error.yml). Most of Wisp's data comes from the
  Guild Wars 2 Wiki, and the template helps separate wiki errors from Wisp bugs. A wiki error is best
  fixed on the wiki.
- **Have an idea or a question?** Open an
  [issue titled "Idea: ..."](https://github.com/evannadeau/gw2-blish-wisp/issues/new?title=Idea%3A+&labels=idea).

## If a pull request is agreed

Keep it small, one change each. Match the existing style: `this.`-prefixed members, services behind
interfaces, wired through the DI container. If a change touches data handling (`AchievementService`, bit
alignment, persistence), explain your reasoning in the PR description. The wiki and the API list some
achievements' objectives in different orders, and bit alignment and a small override table correct for
it. `persistanceStorage.json` keeps its misspelling so existing installs still load.

Commit, PR and branch naming, and branch cleanup: see [docs/GIT-CONVENTIONS.md](docs/GIT-CONVENTIONS.md).
