#!/usr/bin/env bash
# One clean, disposable checkout per job. The host owns the Git trigger and the release destination.
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")/.."
root=$(pwd -P)
fail() { printf '%s\n' "$*" >&2; exit 2; }
need() { command -v "$1" >/dev/null || fail "Offline image is missing $1"; }
action=${1:-help}
if [[ $action == help || $action == --help ]]; then
    cat <<'USAGE'
bash .ci/lan.sh doctor                  Check all tools, the local package cache and pinned ZIP
bash .ci/lan.sh scan                    Check the source tree
bash .ci/lan.sh test [1/3|2/3|3/3]      Run the original suites, default all
bash .ci/lan.sh accept                  Check the platform, 192 matches and standalone players
bash .ci/lan.sh private-tools           Build the personal kit tools without game files
bash .ci/lan.sh ci                      Scan, test all suites and run platform acceptance
bash .ci/lan.sh check                   Scan, build and verify a candidate in server/publish/release
bash .ci/lan.sh tag platform-vX.Y.Z      Check a version tag, then build and verify its candidate
bash .ci/lan.sh release platform-vX.Y.Z  Run full CI and build the same tree before handoff
bash .ci/lan.sh public platform-vX.Y.Z   Run full CI with a neutral offline endpoint and no LAN downloader
bash .ci/lan.sh tester platform-vX.Y.Z   Build a named HTTPS/WSS test package on the offline worker
bash .ci/lan.sh verify [DIRECTORY]       Inspect an existing release without running it
USAGE
    exit 0
fi
need python3
python3 -c 'import sys; sys.exit(0 if sys.version_info >= (3, 10) else 1)' || fail 'Python 3.10+ required'
export PYTHONDONTWRITEBYTECODE=1
out="$root/server/publish/release"
# The public profile cannot inherit a workstation or private deployment address.
if [[ $action == public ]]; then
    export SOLOSTONE_PUBLIC_RELEASE=1 SOLOSTONE_LAN_ENDPOINT=127.0.0.1:17890
    unset SOLOSTONE_DOWNLOAD_PORT HOU_TESTER_HOST
    action=release
elif [[ $action == tester ]]; then
    [[ ${HOU_TESTER_HOST:-} =~ ^[a-z0-9][a-z0-9.-]{1,251}[a-z0-9]$ ]] || fail 'Set a single DNS name in HOU_TESTER_HOST'
    export SOLOSTONE_PUBLIC_RELEASE=1 SOLOSTONE_LAN_ENDPOINT=127.0.0.1:17890
    unset SOLOSTONE_DOWNLOAD_PORT
    action=tag
elif [[ $action != verify ]]; then
    unset SOLOSTONE_PUBLIC_RELEASE HOU_TESTER_HOST
fi
case "$action" in
    verify)
        (( $# <= 2 )) || fail 'Expected one optional output directory'
        exec python3 .ci/verify-release.py "${2:-$out}" ;;
    tag|release)
        export SOLOSTONE_RELEASE_TAG=${2:-${SOLOSTONE_RELEASE_TAG:-}}
        if [[ $action == release && -z ${SOLOSTONE_LAN_ENDPOINT:-} ]]; then
            fail 'Set SOLOSTONE_LAN_ENDPOINT to the actual private IPv4 match address and port before release'
        fi
        (( $# <= 2 )) && [[ $SOLOSTONE_RELEASE_TAG =~ ^platform-v[0-9]+\.[0-9]+\.[0-9]+(-[A-Za-z0-9]+([.-][A-Za-z0-9]+)*)?$ ]] ||
            fail 'Expected a platform-v version tag, for example platform-v0.9.0-preview.1' ;;
    test)
        (( $# <= 2 )) || fail 'Expected a single shard'
        case "${2:-all}" in all|1/3|2/3|3/3) ;; *) fail 'Invalid shard' ;; esac ;;
    doctor|scan|ci|accept|check|private-tools) (( $# == 1 )) || fail 'Unexpected arguments' ;;
    *) fail 'Unknown action. Run bash .ci/lan.sh --help' ;;
esac

# Offline restores only. The builder should also disable external networking.
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1
# Jobs may run as the same user while seeing different mounts. A compiler server
# started by another job cannot see this job's generated editorconfig and sources.
export DOTNET_CLI_USE_MSBUILD_SERVER=0 MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false NuGetAudit=false
export SOLOSTONE_TEST_JOBS=${SOLOSTONE_TEST_JOBS:-2}
[[ $SOLOSTONE_TEST_JOBS =~ ^[1-9][0-9]?$ ]] || fail 'Invalid SOLOSTONE_TEST_JOBS'
need dotnet
need git
sdk=$(python3 -c 'import json;print(json.load(open("global.json"))["sdk"]["version"])')
[[ $(dotnet --version) == "$sdk" ]] || fail "Expected .NET SDK $sdk from global.json"
if [[ $action == scan ]]; then exec bash .ci/cloud.sh scan; fi

tmp=$(mktemp -d)
trap 'rm -f -- "$tmp/NuGet.Config"; rmdir -- "$tmp/empty" "$tmp" 2>/dev/null || true' EXIT
mkdir -m700 "$tmp/empty"
export NUGET_PACKAGES=${NUGET_PACKAGES:-${HOME:?}/.nuget/packages}
feed=${SOLOSTONE_NUGET_FEED:-$tmp/empty}
for path in "$NUGET_PACKAGES" "$feed"; do
    [[ "$path" == /* && "$path" != //* && "$path" != *';'* ]] || fail 'Expected absolute local package paths'
done
[[ -d "$feed" ]] || fail 'The offline NuGet source is missing'
if [[ "$feed" == "$tmp/empty" ]]; then
    [[ -d "$NUGET_PACKAGES" && -n $(find "$NUGET_PACKAGES" -name '*.nupkg' -print -quit) ]] ||
        fail 'Missing pre-populated NUGET_PACKAGES or SOLOSTONE_NUGET_FEED'
fi
export RestoreConfigFile="$tmp/NuGet.Config" RestoreSources="$feed"
python3 - "$RestoreConfigFile" "$feed" <<'PY'
import sys
from xml.etree.ElementTree import Element, ElementTree, SubElement
config = Element('configuration')
sources = SubElement(config, 'packageSources')
SubElement(sources, 'clear')
SubElement(sources, 'add', key='local', value=sys.argv[2])
ElementTree(config).write(sys.argv[1], encoding='utf-8', xml_declaration=True)
PY

case $action in
    ci|doctor|test|release)
        if [[ $action != test || ${2:-all} == all || ${2:-} == 2/3 ]]; then need mono; fi
        if [[ $(id -u) == 0 ]]; then need setpriv; fi ;;
esac
case $action in
    doctor|check|tag|release)
        need pwsh
        export SOLOSTONE_SANDBOX_BUNDLE=${SOLOSTONE_SANDBOX_BUNDLE:-$root/SoloStone-Sandbox-win-x64.zip}
        [[ "$SOLOSTONE_SANDBOX_BUNDLE" == /* && "$SOLOSTONE_SANDBOX_BUNDLE" != //* ]] ||
            fail 'SOLOSTONE_SANDBOX_BUNDLE must be a local absolute path'
        python3 .ci/verify-release.py --input "$SOLOSTONE_SANDBOX_BUNDLE"
        if [[ "$action" != doctor && ( -L "$out" || ( -e "$out" && ! -d "$out" ) ) ]]; then
            fail 'Invalid package destination'
        fi
        if [[ "$action" != doctor && -d "$out" && -n $(ls -A "$out") ]]; then
            fail 'Release destination is occupied. Use a fresh checkout.'
        fi ;;
esac

accept() {
    bash .ci/cloud.sh operator
    dotnet run -c Release --project server/tests/SoloStone.PlayerGateway.Tests
    dotnet run -c Release --project server/tests/SoloStone.Server.Protocol.Tests
    dotnet run -c Release --project server/tests/SoloStone.Server.Rules.Tests
    bash .ci/cloud.sh matches
    bash .ci/player-check.sh
    bash .ci/cloud.sh publish
}
case "$action" in
    doctor)
        pwsh -NoProfile -NonInteractive -Command 'if ($PSVersionTable.PSVersion -lt [version]"7.4") { exit 1 }'
        printf 'Offline prerequisites found. SDK %s. Build and test to prove package completeness.\n' "$sdk"
        exit 0 ;;
    test) bash .ci/cloud.sh test "${2:-all}"; exit 0 ;;
    accept) accept; exit 0 ;;
    private-tools) need pwsh; need mono; bash .ci/private-tools.sh; exit 0 ;;
    ci|release)
        bash .ci/cloud.sh scan
        bash .ci/cloud.sh test all
        accept
        if [[ $action == ci ]]; then exit 0; fi ;;
    tag|check) bash .ci/cloud.sh scan ;;
esac
mode=check
if [[ $action != check ]]; then mode=tag; fi
bash .ci/bundle.sh "$mode"
python3 .ci/verify-release.py "$out"
if [[ -n ${HOU_TESTER_HOST:-} ]]; then
    gateway="$root/server/publish/gateway"
    [[ ! -L $gateway && ! -e $gateway ]] || fail 'Use a fresh gateway destination'
    dotnet run -c Release --project server/tests/SoloStone.PlayerGateway.Tests
    dotnet publish server/src/SoloStone.PlayerGateway -c Release -r linux-x64 --self-contained true \
        -p:DebugType=none -p:DebugSymbols=false -o "$gateway"
    [[ -x $gateway/SoloStone.PlayerGateway ]] || fail 'Missing gateway executable'
    printf 'Gateway for the private host only: %s\n' "$gateway"
fi
printf 'Validated candidate for local handoff: %s\n' "$out"
