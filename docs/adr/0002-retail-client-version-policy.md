# 0002. Track the latest retail client version and upgrade copies cleanly

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

Because SoloStone patches the Hearthstone client in-process ([ADR 0001](0001-in-process-patching-over-local-server.md)),
retail Hearthstone updates can rename or change internal method signatures that the plugin relies on. At the same time:

- Players obtain Hearthstone strictly through official Battle.net, which only installs the latest retail build.
- Existing SoloStone players have a frozen offline copy of an earlier retail build, with saves stored separately.
- SoloStone must never distribute Blizzard files, binary downgrade patches, or unofficial Battle.net downloaders.

## Problem

When retail Hearthstone ships a breaking update (for example, `37.0` → `37.2`), how should SoloStone keep both new
Battle.net players and existing players working without accumulating an unmaintainable compatibility matrix or breaking
its official-Battle.net-only boundary?

## Possible Solutions

### 1. Track one latest retail client per release line + guided copy upgrade
Update SoloStone's bindings to the latest retail client when a breaking patch lands, and provide a guided one-button
copy refresh with optional rollback backup in the launcher (#404).
- **Pros:** Official Battle.net installs keep working for new players; zero Blizzard bytes or downloaders distributed;
  only one active client target to test and maintain; existing players stay safe on their frozen copy until they choose
  to upgrade.
- **Cons:** Brief wait for new players after a breaking retail patch; existing players refresh their ~14 GB offline copy
  when crossing a breaking boundary.

### 2. Pin one major client version behind retail (or one frozen build)
Keep SoloStone pinned to an older major client version (or one historical build), relying on either an external CDN
downloader or a bundled downloader/downgrade patcher.
- **Pros:** Fewer binding updates (roughly once per major expansion instead of per breaking minor patch).
- **Cons:** Battle.net only serves the latest client, so every new player is locked out of official Battle.net installs.
  Pointing users to an external CDN script degrades onboarding and breaks if old manifests are pruned; bundling a
  downloader or binary downgrade patcher violates SoloStone's *"not a way to get Hearthstone"* and zero-Blizzard-bytes
  boundaries. Content lag (staying behind the newest expansion) does not require lagging the client binary.

### 3. Maintain permanent multi-version shims in one plugin binary
Support multiple historical client builds simultaneously inside one plugin release.
- **Pros:** Existing players can update SoloStone without refreshing their offline copy.
- **Cons:** Complexity and test burden grow rapidly across successive patches (`37.0`, `37.2`, `37.4`, `38.0`, and
  beyond), weakening automated verification and runtime guarantees.

### 4. Permanent side-by-side installs
Keep multiple SoloStone + client installations side by side permanently.
- **Pros:** Older SoloStone + client pairs stay independently playable.
- **Cons:** SoloStone uses a single forward-only save tree, single shortcut/uninstall registration, and single settings
  identity; permanent multi-install management adds heavy launcher complexity and 28+ GB disk usage for an uncommon need.

## Decision

SoloStone chooses **Option 1**:

1. **Target one latest retail client version per release line.** Short-lived transitional bridges may be considered case
   by case, but the baseline policy is one target retail client per release line.
2. **Never bundle a client downloader or downgrade patcher.** SoloStone copies exclusively from the player's own
   Battle.net installation and never downloads Hearthstone files from Blizzard's CDN or third-party mirrors.
3. **Provide a guided one-button client copy upgrade with optional rollback in the launcher** (#404):
   - Existing players who skip an update keep playing on their frozen offline copy untouched.
   - Players who upgrade update Hearthstone in Battle.net, quit Battle.net, and let the launcher refresh their offline
     copy while keeping saves intact.
   - When disk space allows, the previous client copy is kept as a rollback backup (automatic rollback on failed first
     launch, manual rollback until **Delete backup copy** or the next upgrade). When disk space is tight, the launcher
     stops and asks the player to either free space or proceed without rollback.

## Impact

- **Positive:**
  - Stays strictly inside SoloStone's boundaries: no Blizzard bytes distributed, no Battle.net bypass, no unofficial CDN
    downloader.
  - Keeps plugin bindings and testing focused on one active retail client at a time.
  - Preserves easy official Battle.net setup for new players and safe rollback upgrades for existing players.
  - Does not trap the project if a future client ever introduces a hostile change (e.g., stripping legacy assets): a
    deliberate freeze can still be decided then via a superseding ADR.
- **Trade-off (accepted):**
  - Brief wait for new players after a breaking retail patch until SoloStone ships its matching release.
  - Existing players upgrading across a breaking boundary refresh their ~14 GB local copy.
