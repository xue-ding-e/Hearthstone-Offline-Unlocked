#!/usr/bin/env bash
set -euo pipefail

prepare() {
  local missing=()
  command -v python3 >/dev/null || missing+=(python3)
  command -v git >/dev/null || missing+=(git)
  if [[ "$(id -u)" == 0 && "$1" == full ]] && ! command -v setpriv >/dev/null; then missing+=(setpriv); fi
  if [[ "$1" == full ]] && ! command -v mono >/dev/null; then missing+=(mono-runtime); fi
  if (( ${#missing[@]} )); then
    printf 'Missing tools in the offline build environment: %s\n' "${missing[*]}" >&2
    return 2
  fi
  dotnet --version
  python3 --version
  echo "CPU $(nproc)"
  for f in /sys/fs/cgroup/cpu.max /sys/fs/cgroup/memory.max; do
    if [[ -r "$f" ]]; then echo "$f $(cat "$f")"; fi
  done
}

case "${1:-}" in
  prepare) prepare full ;;
  test)
    # The suite checks an unreadable profile directory. A privileged container must obey its permissions too.
    case "${2:-}" in
      1/3|2/3|3/3) shard=(--shard "$2") ;;
      all) shard=() ;;
      *) echo "Expected a CI shard or all" >&2; exit 2 ;;
    esac
    budget=${SOLOSTONE_TEST_TIMEOUT_SECONDS:-7200}
    [[ "$budget" =~ ^[1-9][0-9]{0,5}$ ]] || { echo "Invalid test timeout" >&2; exit 2; }
    artifacts=$(mktemp -d)
    args=(python3 tests/run.py --ci "${shard[@]}" -j "${SOLOSTONE_TEST_JOBS:-2}" --artifacts "$artifacts")
    if [[ "$(id -u)" == 0 ]]; then
      args=(setpriv --bounding-set=-dac_override,-dac_read_search --no-new-privs "${args[@]}")
    fi
    # The runner captures each suite to a file. Long engine proofs can be quiet for several minutes.
    # Report elapsed time and real progress without exposing the private contents of any log.
    "${args[@]}" &
    worker=$!
    trap 'kill "$worker" 2>/dev/null || true' EXIT
    while kill -0 "$worker" 2>/dev/null; do
      if (( SECONDS >= budget )); then
        echo "Shard $2 exceeded its ${budget}s budget" >&2
        exit 124
      fi
      if (( SECONDS >= ${next_report:-60} )); then
        printf 'Shard %s elapsed=%ss log_bytes=%s\n' "$2" "$SECONDS" "$(du -sb "$artifacts/logs" | cut -f1)"
        next_report=$((SECONDS + 60))
      fi
      sleep 2
    done
    trap - EXIT
    result=0
    wait "$worker" || result=$?
    for log in "$artifacts/logs/shop.log" "$artifacts/logs/progression.log"; do
      if [[ -f "$log" ]]; then grep -E '^PERF (OK|WARN|FAIL) ' "$log" || true; fi
    done
    exit "$result"
    ;;
  scan)
    prepare source
    # Match only the reviewed, script-free artwork. Any edit needs an independent review.
    printf '%s  %s\n' 19ed02aed65974b892c26fded1164425635becdfdcbbf856aa43ca0759ef79f3 docs/community/branding/hou-cover.svg | sha256sum --check --strict -
    python3 tools/release_scan.py --source . --skip-git --allow-no-private-config --strict \
      --trust-public-rules --public-rules tools/release_scan.public.json
    ;;
  operator) dotnet run -c Release -p:NuGetAudit=false --project server/tests/SoloStone.Platform.Tests ;;
  matches) dotnet run -c Release -p:NuGetAudit=false --project server/tests/SoloStone.Server.Integration.Tests -- --matrix 192 ;;
  publish)
    dest=$(mktemp -d)
    dotnet publish -c Release --self-contained false -o "$dest" -p:NuGetAudit=false server/src/SoloStone.Platform
    "$dest/SoloStone.Platform" --help
    if find "$dest" -type f | grep -Ei '(Assembly-CSharp|BepInEx|Blizzard\.|UnityEngine|classic-v2\.xml|\.jsonl$|\.pem$|\.key$)'; then
      echo 'Unexpected client, private data or key in platform output.' >&2
      exit 1
    fi
    ;;
  *) echo 'Expected prepare, test, scan, operator, matches or publish.' >&2; exit 2 ;;
esac
