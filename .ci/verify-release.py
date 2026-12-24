"""Verify the local handoff without extracting or executing any packaged program."""
import argparse
import hashlib
import json
import mmap
import os
from pathlib import Path
import re
import stat
import tarfile
from zipfile import BadZipFile, ZipFile


ROOT = Path(__file__).resolve().parents[1]
PIN = json.loads((ROOT / '.ci/offline-runtime.json').read_text(encoding='utf-8'))
PLAYER = 'SoloStone-Players-win-x64.zip'
SANDBOX = 'SoloStone-Sandbox-win-x64.zip'
WINDOWS = 'SoloStone-Platform-win-x64.zip'
LINUX = 'SoloStone-Platform-linux-x64.tar.gz'
PAIRS = {'SoloStone-Player-Setup.exe': PLAYER, 'SoloStone-Sandbox-Setup.exe': SANDBOX}
BINARY = set(PAIRS) | set(PAIRS.values()) | {WINDOWS, LINUX}
GUIDES = {'SERVER-OPERATIONS.md', 'TESTER-START.md', 'OFFLINE-VERSIONS.md'}
SUMS = 'SHA256SUMS.txt'


def require(test, message):
    if not test:
        raise ValueError(message)


def digest(stream):
    checksum = hashlib.sha256()
    for chunk in iter(lambda: stream.read(1024 * 1024), b''):
        checksum.update(chunk)
    return checksum.hexdigest()


def file_hash(path):
    require(path.is_file() and not path.is_symlink(), f'Not an ordinary file: {path.name}')
    with path.open('rb') as stream:
        return digest(stream)


def check_entry(name, seen, size):
    require(name and not name.startswith('/') and '\\' not in name and ':' not in name and
            all(part not in ('', '.', '..') for part in name.split('/')), 'Unsafe archive path')
    key = name.casefold()
    require(key not in seen and 0 <= size <= 512 * 1024**2, 'Duplicate or oversized archive entry')
    seen.add(key)
    require(not re.search(r'(^|/)(assembly-csharp|unityengine|blizzard\.|hearthstone|classic-v2\.xml|'
                          r'operator\.|\.env|\.git|private/|references/|saves/|matches/|solostone\.nativeplatform|'
                          r'solostone-private\.|kit\.json$|game/|work/|ready-[a-f0-9]{16}/)|\.vault\.zip(?:\.|$)'
                          r'|\.(jsonl|key|pem|pfx|pdb|ssclient)$', key), 'Unpublishable archive entry')


def zip_contents(archive):
    seen = set()
    rows = archive.infolist()
    require(0 < len(rows) <= 4096 and sum(row.file_size for row in rows) <= 1024**3,
            'Unexpected ZIP size')
    for row in rows:
        require(not row.is_dir() and not stat.S_ISLNK(row.external_attr >> 16) and
                not row.external_attr & 0x400, 'Directory or link in program ZIP')
        check_entry(row.filename, seen, row.file_size)
    return set(archive.namelist())


def check_runtime(archive, final):
    names = zip_contents(archive)
    expected = PIN.get('engine', PIN) if final else PIN
    meta = json.loads(archive.read('app/release.json'))
    manifest = json.loads(archive.read('app/payload.json'))
    require(meta['version'] == expected['version'] and
            meta['sourceRevision'] == manifest['sourceRevision'] == expected['source_revision'],
            'Incorrect offline runtime revision')
    payload = manifest['files']
    require({name[len('app/payload/'):] for name in names if name.startswith('app/payload/')} == set(payload),
            'Offline payload list differs from the manifest')
    engine = payload['BepInEx/plugins/SabberStoneCore.dll'].lower()
    plugin = payload['BepInEx/plugins/SoloStone.Plugin.dll'].lower()
    require(engine == manifest['engineSha256'].lower() and plugin == manifest['pluginSha256'].lower(),
            'Inconsistent offline assembly checksums')
    if 'rules_sha256' in PIN:
        require(engine == PIN['rules_sha256'] and plugin == PIN['plugin_sha256'] and
                hashlib.sha256(archive.read('app/SoloStone.exe')).hexdigest() == PIN['launcher_sha256'],
                'Unexpected launcher, plugin or engine build')
    if final and 'engine' in PIN:
        require(engine == expected['sha256'].lower(), 'Unapproved rules engine')
    for name, value in payload.items():
        with archive.open('app/payload/' + name) as stream:
            require(digest(stream) == value.lower(), 'Damaged offline payload')
    require({'app/SoloStone.exe', 'app/SOURCE.txt', 'app/LICENSE', 'app/NOTICE'} <= names,
            'Missing offline launcher or source notices')
    return names


def input_check(path):
    require(file_hash(path) == PIN['sha256'].lower(),
            'The pinned input must be the original runtime ZIP, not the repacked player release')
    with ZipFile(path) as archive:
        check_runtime(archive, False)
    print('PASS offline input ' + PIN['tag'])


def check_zip(path):
    with ZipFile(path) as archive:
        if path.name == SANDBOX:
            names = check_runtime(archive, True)
            prefix, main = 'app/', 'SoloStone.exe'
        else:
            names = zip_contents(archive)
            prefix, main = (('player/', 'SoloStone.MatchLab.exe') if path.name == PLAYER
                            else ('platform/', 'SoloStone.Platform.exe'))
        allowed = {'TESTER-START.md', 'MATCH-LAB.md', 'OFFLINE-VERSIONS.md'}
        if path.name == WINDOWS:
            allowed.add('SERVER-OPERATIONS.md')
        for name in allowed:
            require(archive.read(name) == (ROOT / 'docs' / name).read_bytes(), 'Stale bundled guide')
        commands = {PLAYER: {'02-Player.cmd', '03-Local-Pair.cmd', '04-Create.cmd', '05-Join.cmd'},
                    WINDOWS: {'01-Platform.cmd'}, SANDBOX: {'10-Prepare-Game.cmd', '11-Play-Solo.cmd', '12-Play-Unlocked.cmd'}}[path.name]
        require({name for name in names if not name.startswith(prefix)} == allowed | commands and
                {prefix + main, prefix + 'LICENSE', prefix + 'NOTICE'} <= names, 'Wrong program role')
        if path.name == PLAYER:
            require(not any(re.search(r'SoloStone\.(Platform|Server\.Host)|BepInEx|0Harmony', name, re.I)
                            for name in names), 'Operator or game content in the player ZIP')
        require(archive.testzip() is None, 'ZIP integrity failure')


def check_tar(path):
    executables = {'platform/SoloStone.Platform', 'platform/SoloStone.Server.Host'}
    seen = set()
    total = 0
    docs = GUIDES | {'MATCH-LAB.md'}
    found = set()
    with tarfile.open(path, mode='r:gz') as archive:
        for item in archive:
            total += item.size
            check_entry(item.name, seen, item.size)
            require(item.isfile() and len(seen) <= 4096 and total <= 1024**3 and
                    (item.name.startswith('platform/') or item.name in docs), 'Unexpected Linux archive member')
            if item.name in executables:
                require(item.mode & 0o100, 'Linux executable bit missing')
            if item.name in docs:
                with archive.extractfile(item) as reader:
                    require(reader.read() == (ROOT / 'docs' / item.name).read_bytes(), 'Stale Linux guide')
            found.add(item.name)
    require(executables | docs | {'platform/LICENSE', 'platform/NOTICE'} <= found, 'Incomplete Linux release')


def check_release(folder):
    require(folder.is_dir() and not folder.is_symlink(), 'Expected a real release directory')
    combined = 'SoloStone-Play.exe'
    endpoint = os.environ.get('SOLOSTONE_LAN_ENDPOINT')
    has_combined = (folder / combined).exists()
    require(not endpoint or has_combined, 'LAN distribution is missing SoloStone-Play.exe')
    binaries = BINARY | ({combined} if has_combined else set())
    starter = 'SoloStone-Start.exe'
    has_starter = (folder / starter).exists()
    tag = os.environ.get('SOLOSTONE_RELEASE_TAG')
    public = os.environ.get('SOLOSTONE_PUBLIC_RELEASE') == '1'
    if public:
        require(endpoint == '127.0.0.1:17890' and has_combined and not has_starter,
                'Expected neutral public programs without a LAN downloader')
    else:
        require(not (endpoint and tag) or has_starter, 'LAN release is missing the automatic downloader')
    if has_starter:
        require(has_combined, 'Missing versioned package for the automatic downloader')
        binaries.add(starter)
    require({p.name for p in folder.iterdir()} == binaries | GUIDES | {SUMS}, 'Unexpected release contents')
    require(all(p.is_file() and not p.is_symlink() for p in folder.iterdir()), 'Unexpected release file type')
    for guide in GUIDES:
        require(file_hash(folder / guide) == file_hash(ROOT / 'docs' / guide), 'Stale release guide')
    lines = (folder / SUMS).read_text(encoding='ascii').splitlines()
    require(len(lines) == len(binaries) and set(lines) == {file_hash(folder / n) + '  ' + n for n in binaries},
            'Expected a SHA-256 entry for each release binary')
    for name in (PLAYER, SANDBOX, WINDOWS):
        check_zip(folder / name)
    check_tar(folder / LINUX)
    for setup, bundle in PAIRS.items():
        with (folder / setup).open('rb') as reader:
            require(reader.read(2) == b'MZ', 'Invalid setup program')
            with mmap.mmap(reader.fileno(), 0, access=mmap.ACCESS_READ) as image:
                require(image.find((folder / bundle).read_bytes()) >= 0, 'Wrong ZIP in installer')
    if has_combined:
        with (folder / combined).open('rb') as reader:
            require(reader.read(2) == b'MZ', 'Invalid launcher')
            with mmap.mmap(reader.fileno(), 0, access=mmap.ACCESS_READ) as image:
                tester = os.environ.get('HOU_TESTER_HOST')
                # AssemblyMetadataAttribute prolog and length-prefixed string arguments.
                marker = b'\x01\x00\x08TestSite'
                if tester:
                    host = tester.encode('ascii')
                    length = bytes([len(host)]) if len(host) < 128 else bytes([0x80, len(host)])
                    require(public and image.find(marker + length + host + b'\x00\x00') >= 0,
                            'Tester gateway host was not embedded')
                else:
                    require(image.find(marker) < 0, 'Tester gateway metadata in regular player build')
                for bundle in (PLAYER, SANDBOX):
                    require(image.find((folder / bundle).read_bytes()) >= 0, 'Wrong ZIP in the one-click launcher')
                if endpoint:
                    raw = endpoint.encode('ascii')
                    require(image.find(len(raw).to_bytes(4, 'little') + raw) >= 0, 'Different bundled LAN address')
        print('PASS one-click launcher includes both complete runtimes')
    if has_starter:
        raw = (folder / starter).read_bytes()
        require(raw.startswith(b'MZ') and len(raw) < 4 * 1024**2, 'Invalid download starter')
        suffix = f'|{(folder / combined).stat().st_size}|{file_hash(folder / combined)}'.encode('ascii')
        require(suffix in raw, 'Bootstrapper has not pinned this exact package')
        if endpoint and tag:
            origin = endpoint.split(':')[0] + ':' + (os.environ.get("SOLOSTONE_DOWNLOAD_PORT") or "17891")
            require(f'{origin}|{tag}'.encode('ascii') + suffix in raw, 'Wrong release server or version')
        print('PASS automatic downloader, immutable package length and checksum')
    print(f'PASS {len(binaries)+4} release files, {len(binaries)} checksums, installer payloads, role boundaries, current guides and Linux executable modes')


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--input', action='store_true', help='verify only the prebuilt offline input ZIP')
    ap.add_argument('path', type=Path)
    args = ap.parse_args()
    try:
        if args.input:
            input_check(args.path)
        else:
            check_release(args.path)
    except (ValueError, OSError, KeyError, TypeError, BadZipFile, tarfile.TarError, EOFError) as exc:
        ap.exit(1, f'Release verification failed: {exc}\n')


if __name__ == '__main__':
    main()
