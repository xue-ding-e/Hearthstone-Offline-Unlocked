# Architecture Decision Records (ADRs)

This folder records SoloStone's major architectural and project-boundary decisions: what problem forced a choice, what
options were evaluated, what we chose, and what trade-offs we accept.

It complements the project's high-level design documentation (tracked in #402) so maintainers do not repeatedly re-litigate
settled questions and contributors can understand the project's constraints before proposing changes.

## Index

| # | Decision | Status | Date |
|---|---|---|---|
| [0001](0001-in-process-patching-over-local-server.md) | Modify the client in-process instead of implementing a local network server | Accepted | 2026-12-05 |
| [0002](0002-retail-client-version-policy.md) | Track the latest retail client version and upgrade copies cleanly | Accepted | 2026-12-05 |
| [0003](0003-legacy-solo-adventures.md) | Support reimagined legacy solo adventures behind clean seams | Accepted | 2026-12-05 |

## Rules

- **Use ADRs for hard-to-reverse decisions only:** architecture, offline/safety boundaries, client versioning, save-format
  guarantees, and content-scope policy. Small implementation details do not need an ADR.
- **Keep each ADR short and direct** (aim for one page).
- **Treat accepted ADRs as immutable.** If a decision changes later, add a new ADR and mark the old one
  `Superseded by NNNN` instead of rewriting history.
- **Keep ADRs public-safe:** no Blizzard files, decompiled code, client internals dumps, credentials, or personal paths.

## Template

```markdown
# NNNN. Short imperative title

- **Status:** Proposed | Accepted | Superseded by NNNN
- **Date:** YYYY-MM-DD

## Context

Background facts and project constraints.

## Problem

The specific tension or question that forces a decision.

## Possible Solutions

The viable options evaluated, with their main pros and cons.

## Decision

What SoloStone chooses to do and why.

## Impact

What gets easier, what gets harder, and what trade-offs we accept.
```
