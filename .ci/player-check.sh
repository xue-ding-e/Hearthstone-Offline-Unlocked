#!/usr/bin/env bash
set -euo pipefail
umask 077
work=$(mktemp -d)
host="$work/operator/SoloStone.Server.Host.dll"
player="$work/player/SoloStone.Player.dll"
dotnet publish -c Release --self-contained false -p:NuGetAudit=false -o "$work/operator" server/src/SoloStone.Server.Host
dotnet publish -c Release --self-contained false -p:NuGetAudit=false -o "$work/player" server/samples/SoloStone.Player
for file in "$work/player"/*.dll; do
  case "$(basename "$file")" in
    SoloStone.Player.dll|SoloStone.Server.Protocol.dll) ;;
    *) echo "Unexpected player dependency: $(basename "$file")" >&2; exit 1 ;;
  esac
done
dotnet "$host" --bind 127.0.0.1 --port 0 --data "$work/journals" >"$work/start.log" &
operator=$!
cleanup() {
  if [[ -n "${creator:-}" ]]; then kill "$creator" 2>/dev/null || true; fi
  kill "$operator" 2>/dev/null || true
  wait "$operator" 2>/dev/null || true
  if [[ -d "$work" && -f "$host" && -f "$player" ]]; then rm -rf -- "$work"; fi
}
trap cleanup EXIT
for _ in {1..450}; do
  if grep -q '^READY ' "$work/start.log"; then break; fi
  kill -0 "$operator"
  sleep 0.1
done
endpoint=$(awk '/^READY / {print $2;exit}' "$work/start.log")
[[ "$endpoint" =~ ^127\.0\.0\.1:[0-9]+$ ]]
dotnet "$player" --probe "$endpoint"
lane=$(tr -d '-' </proc/sys/kernel/random/uuid)
dotnet "$player" --seat A "$endpoint" "$lane" 3 "$work/results" standard_casual &
creator=$!
dotnet "$player" --seat B "$endpoint" "$lane" 3 "$work/results" standard_casual
wait "$creator"
creator=
diff -qr "$work/results/A" "$work/results/B"
[[ $(wc -l <"$work/results/A/results.txt") == 3 ]]
for file in "$work/results/A"/*.jsonl; do
  dotnet "$host" --verify "$work/journals/$(basename "$file")" --receipts "$file" >/dev/null
done
echo "PASS standalone players, 3 loopback matches, identical public receipts and verified private replays"
