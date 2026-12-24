#!/usr/bin/env bash
# Called by lan.sh with the same SDK, offline package source and compiler isolation.
# No game input, player release or network is required for this job.
set -euo pipefail
umask 077
out="$PWD/server/private/kit-tools"
for folder in "$PWD/server" "$PWD/server/private" "$out"; do
    if [[ -L "$folder" ]]; then echo "Linked kit output refused." >&2; exit 2; fi
done
if [[ -e "$out" ]]; then echo "Expected a clean kit tools destination." >&2; exit 2; fi
mkdir -p "$PWD/server/private"
stage=$(mktemp -d "$PWD/server/private/.kit-build.XXXXXXXX")
artifacts=$(mktemp -d)
trap 'rm -rf -- "$artifacts" "$stage"' EXIT
for project in Launcher PrivateKit; do
    folder=runner
    if [[ $project == Launcher ]]; then folder=launcher; fi
    dotnet build "installer/SoloStone.$project" -c Release --output "$stage/$folder" \
        -p:NuGetAudit=false -p:DebugType=none -p:DebugSymbols=false -p:Deterministic=true \
        "-p:PathMap=$PWD=/_/" --artifacts-path "$artifacts/$project" -clp:ErrorsOnly -v:q
done
mono "$stage/runner/SoloStone-Private.exe" --help
PYTHONPATH="$PWD/installer" python3 - "$stage" <<'PY'
from pathlib import Path
import sys
from private_kit import LAUNCHER, RUNNER, check, ordinary
stage = Path(sys.argv[1])
for folder, names in [('runner', RUNNER), ('launcher', LAUNCHER)]:
    actual = list((stage / folder).iterdir())
    check({f.name for f in actual} == names, 'Private tools set mismatch')
    for f in actual:
        ordinary(f)
print('PASS private tools, 11 non-game files')
PY
python3 installer/SoloStone.PrivateKit.Tests/test_private_kit.py "$stage"
mv -T -- "$stage" "$out"
echo "Private tools ready in server/private/kit-tools"
