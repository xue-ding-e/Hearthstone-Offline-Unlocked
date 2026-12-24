#!/usr/bin/env bash
set -euo pipefail
tag=${SOLOSTONE_RELEASE_TAG:-${CNB_BRANCH:-}}
if [[ "${1:-}" = tag && ! "$tag" =~ ^platform-v[0-9]+\.[0-9]+\.[0-9]+(-[A-Za-z0-9]+([.-][A-Za-z0-9]+)*)?$ ]]; then
  echo "Expected a platform-v tag" >&2
  exit 1
fi
if ! command -v pwsh >/dev/null; then
  echo "The offline job must provide PowerShell 7.4 or later on PATH." >&2
  exit 2
fi
opts=()
if [[ "${1:-}" = tag || "${1:-}" = check ]]; then
  opts=(-SandboxBundle "${SOLOSTONE_SANDBOX_BUNDLE:-$PWD/SoloStone-Sandbox-win-x64.zip}")
fi
pwsh -NoProfile -NonInteractive -File .ci/build-release.ps1 "${opts[@]}"
