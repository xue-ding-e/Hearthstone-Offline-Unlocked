# 0001. Modify the client in-process instead of implementing a local network server

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

SoloStone lets a player run Hearthstone offline on their own PC against local computer opponents, using their own
legally obtained client. The project has hard boundaries: no servers, no online mode, no matchmaking, no monetization,
and no redistribution of Blizzard files.

## Problem

How should SoloStone run Hearthstone offline without live servers while keeping the strictly single-player, no-server
boundary unmistakable in code and keeping maintenance realistic for a small hobby project?

## Possible Solutions

### 1. In-process client patching
Load a mod plugin inside a separate, firewall-isolated copy of the client (via BepInEx and Harmony), intercept game
calls in memory, and run the local rules engine, AI opponents, and save storage inside the same process.
- **Pros:** Zero server code or networking stack; high friction against repurposing into unauthorized multiplayer;
  direct control over offline saves, AI opponents, custom single-player modes, and hiding retail online UI.
- **Cons:** Retail updates periodically change internal method signatures, requiring plugin binding updates.

### 2. Local network protocol server (emulator)
Run a separate local server process that implements the client's network protocol and redirect client traffic to
`localhost`.
- **Pros:** Network protocols can sometimes change more slowly across patches than internal client method signatures.
- **Cons:** Mirrors standalone server-emulator architecture and lowers the barrier for third parties to adapt the
  project into an unauthorized multiplayer server; requires reverse-engineering and maintaining the full login,
  collection, shop, presence, and match protocols; still requires client patches to hide retail online UI and add
  offline-only features.

## Decision

SoloStone uses **in-process client patching** (Option 1), with no server process, no networking stack, and mandatory
outbound firewall blocking on the client copy.

- **Single-player intent is encoded in the architecture.** Zero server code, zero network protocol layer, and enforced
  outbound firewall isolation make it unmistakable—in code as well as in documentation—that SoloStone is strictly an
  offline single-player mod, not a server emulator.
- **High friction against unauthorized multiplayer hosting.** Turning SoloStone into a hosted multiplayer service would
  require decoupling game logic from the client process and building a full networking stack from scratch (transport,
  auth, matchmaking, hidden-information security, reconnects, and sync).
- **Avoids maintaining a wire-protocol emulator** while still giving full control over offline UX and custom
  single-player modes.

## Impact

- **Positive:**
  - Strictly offline by construction—no server to host, expose, or repurpose for multiplayer.
  - Clear, verifiable separation from the player's retail Hearthstone install and account.
  - Direct support for offline-only UX, saves, and custom single-player modes.
- **Trade-off (accepted):**
  - Retail Hearthstone updates periodically rename or change internal method signatures, so SoloStone must update its
    plugin bindings and ship a matching release when moving to a new retail client.
  - Mitigated by automated static binding and startup checks (`tests/native-bindings`) that pinpoint broken signatures
    quickly before runtime.
