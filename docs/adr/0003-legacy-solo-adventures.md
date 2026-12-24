# 0003. Support reimagined legacy solo adventures behind clean seams

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

Hearthstone's solo adventures include both free modes (such as Dungeon Run, Monster Hunt, Rumble Run, and the Lich King
missions) and older legacy adventures (such as Curse of Naxxramas, The Dalaran Heist, and Tombs of Terror). The last
paid retail solo adventure, *Galakrond's Awakening*, shipped in January 2020.

In retail Hearthstone, boss decks, encounter scripts, treasure pools, and opponent AI live on Blizzard's servers, so
any offline implementation must reconstruct them as approximations. At the same time, those cards, boss powers,
treasures, and run mechanics form a rich pool of reusable building blocks for original community modes (such as Endless
Dungeon) and future custom campaigns.

## Problem

Should SoloStone include older legacy retail solo adventures alongside free modes—and if so, how should they be framed
and structured so they do not leak into ladder/Arena pools, tangle up core code, or corrupt saves if switched off?

## Possible Solutions

### 1. Support legacy retail solo adventures behind clean, switchable seams
Allow legacy retail solo content (lagging behind any future paid solo release), frame them honestly as *reimagined solo
adventures*, wire reusable mechanics into the engine, and enforce three isolation seams before merging new campaigns.
- **Pros:** Keeps adventure contributors inside one upstream codebase instead of pushing them toward rival forks while
  no Mod API exists; builds a shared library of boss powers, treasures, and mechanics for custom modes; ensures every
  campaign can be switched off cleanly without breaking saves or replays.
- **Cons:** Requires a small upfront framework seam (including migrating Dungeon Run) and stricter per-PR isolation and
  toggle tests.

### 2. Exclude older legacy solo adventures from core permanently
Only ship free retail PvE modes and original modes in core; leave older legacy adventures to external third-party mods
or forks.
- **Pros:** Narrower initial maintenance surface and a simpler content boundary.
- **Cons:** While no public Mod API exists, contributors cannot ship adventures as clean external mods and are pushed to
  maintain separate forks across retail client updates; reusable boss powers, treasures, and mechanics stay fragmented
  outside the shared engine.

### 3. Merge hard-wired adventure PRs directly into core without shared seams
Accept contributor adventure PRs directly without a shared adventure interface or per-campaign switch.
- **Pros:** Fastest initial merge for ready-made contributor work.
- **Cons:** Risks leaking adventure cards into normal Discover/random pools, creates cross-campaign dependencies, leaves
  Dungeon Run on a separate legacy path, and makes disabling an adventure unsafe for saves and replays.

## Decision

SoloStone chooses **Option 1**:

1. **Support legacy retail solo adventures, with a lag rule for any future paid release.** SoloStone allows legacy
   retail solo content (both free modes and older legacy adventures). If retail ever launches a new paid solo adventure,
   SoloStone skips it until a subsequent paid solo adventure releases—matching the project's Standard expansion lag rule
   (staying at least one expansion behind the latest retail release).
2. **Frame them honestly as *reimagined solo adventures*.** Because boss decks, encounter rules, and AI are
   reconstructed approximations rather than exact retail scripts, adventures are presented as *reimagined solo
   adventures* and are never pitched as retail substitutes or giveaways.
3. **Treat adventure mechanics as reusable building blocks.** Shared cards, treasures, boss powers, and run mechanics
   may be wired cleanly into the engine as groundwork for original modes and future custom content. Documentation
   describes them as reusable engine building blocks rather than promising a finished public Mod API before one ships.
4. **Enforce three architectural seams before merging new adventures:**
   - **Campaign switch, not card removal:** Adventure cards, treasures, and mechanics stay registered with permanent IDs
     so existing saves and replays never break when an adventure is switched off. One per-adventure switch gates menu
     entry, starting or resuming runs, progress writes, and reward claims. One shared pool-eligibility check keeps
     adventure cards out of Standard, Wild, and Arena Discover and random pools.
   - **Pause saves, never delete:** Turning an adventure off hides and pauses in-progress runs and pending claims, keeps
     already-earned rewards intact, and remains safe across future save migrations. Turning it back on resumes cleanly.
     Every adventure PR tests the full `on → off → on` save cycle.
   - **One neutral framework, no cross-adventure imports:** Shared roguelike and campaign plumbing (drafting, treasures,
     anomalies, `AdventureScene` routing) lives in one neutral framework layer that no individual campaign owns. Each
     adventure owns only its bosses, decks, encounters, and reward tables. Existing Dungeon Run moves onto this same
     interface so SoloStone maintains one adventure system.
5. **Gate delivery one adventure per PR.** Land adventures one at a time, with automated tests for progression, rewards,
   and save/resume, after target retail client compatibility ([ADR 0002](0002-retail-client-version-policy.md)) and the
   shared adventure seams are in place.

## Impact

- **Positive:**
  - Keeps adventure contributors working inside one upstream codebase instead of fragmenting into rival forks.
  - Builds a shared library of boss powers, treasures, and run mechanics for original modes and future modding.
  - Guarantees every individual adventure can be switched off cleanly without breaking saves, replays, or other modes.
  - Sets honest player expectations around reconstructed boss decks and AI.
- **Trade-off (accepted):**
  - Requires a small upfront framework PR (and migrating existing Dungeon Run onto it) before merging new adventures.
  - Contributors with large multi-adventure PRs must split and land one adventure at a time with explicit toggle and
    save tests.
