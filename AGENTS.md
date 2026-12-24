# Working in the SoloStone repository

For people and coding agents alike. Be direct and brief.

## Build and test

- This development branch uses isolated LAN workers. See [docs/LAN-CI.md](docs/LAN-CI.md). Keep local game data,
  personal files and credentials outside the worker. The hosted workflow examples are inactive.
- Build and test with one command: `python3 tests/run.py`. CI runs the same suites with `--ci`. It needs the .NET SDK that `global.json` names and Python 3.10 or newer, and no Hearthstone file (the `fx-harmony` suite also needs `mono` on `PATH`).
- `python3 tests/run.py --client <your Hearthstone folder>` also runs the `client`-tier suites and checks that need your own client; a suite that cannot run is skipped with a printed reason and counted, and CI treats a skip as a failure (see [docs/TESTING.md](docs/TESTING.md)).
- [docs/TESTING.md](docs/TESTING.md) says what each suite covers and which to run for which change.
  [docs/BUILDING.md](docs/BUILDING.md) builds the plugin, the launcher and the installer.
- Run the suites that cover what you changed before you open a pull request. Do not re-record a golden file to make a
  test pass; read [docs/TESTING.md](docs/TESTING.md) first.
- A change to what a played card sends to the client must also pass admission rule R7 in the `native-match` suite and
  a live check with a real mouse drag, because the client predicts a dragged play and silently ignores part of its
  history. See [Client drop prediction](docs/TESTING.md#client-drop-prediction).
- When a card asks a question many cards ask, such as which minions effects can see or which minion is left-most,
  use the engine's shared helper (for which minions effects can see, `BoardZone.Interactable` and its
  `Any`/`Count`/`First`/`LastInteractable` forms), not a loop of its own. If there is no helper and the same check
  is already written out in several cards, add one helper and move them onto it, and fix a bug in such a check
  there, not card by card. Copies drift: before #216, skipping Untouchable minions was written into some cards and
  missing from others.
- **Single-player saves:** Profile and save validation is only for catching corruption, schema bugs, and impossible client crashes — do not add anti-cheat or anti-tampering checks against players editing their own local saves.

## Branches, commits and pull requests

- Work on a named branch (`feature/<name>` or `fix/<name>`), never on `main`. Naming and commit style: [docs/GIT.md](docs/GIT.md).
- Open a pull request. A maintainer reviews it, CI (`tests`, `scan`) must be green, and it is squash-merged.
  Run the scan before you push: `python3 tools/release_scan.py --source . --skip-git --allow-no-private-config --strict --trust-public-rules --public-rules tools/release_scan.public.json`.
- Contributions to `plugin/` and `installer/` come with the permission in `LICENSE-ADDITIONAL-PERMISSION.md`; see [.github/CONTRIBUTING.md](.github/CONTRIBUTING.md).
- Commit under your own name and an email you are happy to have public. Never rewrite published history, force-push,
  or skip the checks (`--no-verify`).

## Hard rules

- **No Blizzard files.** Commit no client file, library, art, sound, decompiled code, screenshot of game art, or anything
  extracted from a client. Your own client's libraries stay in the ignored `references/` folder.
- **No money, of any kind.** Nothing here takes payment or earns income, and no feature is paid.
- **Local multiplayer fork.** This fork can build and test the experimental match host, client and
  room protocol in `server/`. Keep the default single-player installation offline. Multiplayer is
  opt-in on loopback or a trusted private LAN. Keep game files, personal settings and private match
  journals out of Git. Keep multiplayer changes on the fork, separate from upstream contributions.
- Do not commit credentials, keys, tokens, account data, or personal paths and machine names.
- `private/`, `references/`, `evidence/` and the locally built data in `.gitignore` are never committed.
- Card data lives in `facts/`, one file per meta. Do not add data that came from a client.

## Where things are

`engine/` (rules, modified SabberStone, AGPL), `plugin/` (runs inside the game), `installer/` (launcher and setup),
`facts/` and `data/` (card facts, opponents, pools, shop, packs, progression), `tests/` and `sim/` (the public suites).
