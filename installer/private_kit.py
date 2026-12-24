#!/usr/bin/env python3
"""Assemble or inspect the owner's existing offline snapshot on a private disk.

This is deliberately separate from the LAN release and does not upload anything.
The public release has no dependency on a game installation or private archive.
"""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
MINIMUM = {'Hearthstone_Data/app.info', 'Hearthstone_Data/globalgamemanagers',
           'Hearthstone_Data/resources.assets', 'Data/Win/asset_manifest.unity3d',
           'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'}
CHUNK = 4 * 1024 * 1024
ENTRY = 'SoloStone-Private.exe'
RUNTIME = 'SoloStone-Sandbox-win-x64.zip'
PLAY = 'SoloStone-Play.exe'
RUNNER = {ENTRY, ENTRY + '.config'}
LAUNCHER = {'SoloStone.exe', 'SoloStone.exe.config', 'BouncyCastle.Cryptography.dll',
            'System.Buffers.dll', 'System.Collections.Immutable.dll', 'System.Memory.dll',
            'System.Numerics.Vectors.dll', 'System.Reflection.Metadata.dll',
            'System.Runtime.CompilerServices.Unsafe.dll'}
COMMANDS = {'00-Start.cmd': '--run', '01-Prepare.cmd': '--prepare',
            '02-E2E.cmd': '--smoke', '03-Verify.cmd': '--verify',
            '04-Progress.cmd': '--progress', '05-Unlocked-E2E.cmd': '--smoke-unlocked',
            '06-Linked.cmd': '--linked'}


def check(ok, message):
    if not ok:
        raise ValueError(message)


def file_hash(stream, sink=None):
    h = hashlib.sha256()
    for buf in iter(lambda: stream.read(CHUNK), b''):
        h.update(buf)
        if sink is not None:
            sink.write(buf)
    return h.hexdigest()


def digest(path):
    ordinary(path)
    with path.open('rb') as stream:
        return file_hash(stream)


def ordinary(path):
    attrs = path.lstat()
    check(stat.S_ISREG(attrs.st_mode) and not path.is_symlink() and
          not getattr(attrs, 'st_file_attributes', 0) & 1024, 'Expected an ordinary input file')


def private_location(path):
    absolute = path.absolute()
    check(not str(absolute).startswith(('\\\\', '//')), 'Private archives require a local filesystem')
    where = path.resolve()
    check(not where.is_relative_to(ROOT) and not ROOT.is_relative_to(where),
          'Use a private storage location outside the checkout')
    for element in [absolute, *absolute.parents]:
        check(not element.is_symlink() and not getattr(element, 'is_junction', lambda: False)() and
              not (element.exists() and getattr(element.lstat(), 'st_file_attributes', 0) & 1024),
              'A private kit path contains a link')
    return where


def safe_name(name):
    parts = name.split('/')
    check(0 < len(name) <= 230 and not any(s in name for s in '\\:*?"|<>') and
          all(p and p not in ('.', '..') and p.rstrip(' .') == p and
              not re.fullmatch(r'CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9]', p.split('.')[0].upper()) for p in parts) and
          not any(ord(c) < 32 for c in name), 'Unsafe archive member')
    return str(PurePosixPath(name))


def entries(z):
    names = set()
    for info in z.infolist():
        key = safe_name(info.filename)
        check(not info.is_dir() and not stat.S_ISLNK(info.external_attr >> 16) and
              not (info.external_attr & 1024) and info.file_size <= 8 * 1024**3 and
              key.casefold() not in names, 'Unexpected member type or duplicate name')
        names.add(key.casefold())
    check(len(names) <= 50512 and sum(row.file_size for row in z.infolist()) <= 65 * 1024**3, 'Too large')
    return set(z.namelist())


def game_index(z):
    check(z.getinfo('manifest.json').file_size <= 16 * 1024**2, 'Game index too large')
    meta = json.loads(z.read('manifest.json'))
    check(meta['schema'] == 1 and 4 <= len(meta['files']) <= 50000 and
          re.fullmatch(r'[0-9]+(?:\.[0-9]+){3}', meta['client']), 'Unsupported personal snapshot')
    rows = {}
    for f in meta['files']:
        path = safe_name(f['path'])
        check(path not in rows and re.fullmatch('[a-fA-F0-9]{64}', f['sha256']) and
              z.getinfo('game/' + path).file_size == f['length'], 'Game manifest mismatch')
        rows[path] = f['sha256'].lower()
    check(MINIMUM <= set(rows), 'Missing required game runtime files')
    data = json.loads((ROOT / 'installer/tested-client.json').read_text(encoding='utf-8-sig'))
    pins = [data] + data.get('alsoTested', [])
    check(any(meta['client'] == str(row['version']) + '.' + str(row['build']) and len(row['files']) >= 4 and
              all(rows.get(name) == value.lower() for name, value in row['files'].items()) for row in pins),
          'Game build does not match tested-client.json')
    return meta, rows


def verify(path):
    private_location(path)
    receipt = Path(str(path) + '.sha256')
    ordinary(receipt)
    check(receipt.stat().st_size <= 128 and receipt.read_text(encoding='ascii').strip().lower() == digest(path),
          'Private archive checksum does not match')
    with zipfile.ZipFile(path) as z:
        names = entries(z)
        meta, game = game_index(z)
        check(z.getinfo('kit.json').file_size < 16 * 1024**2, 'Kit index too large')
        info = json.loads(z.read('kit.json'))
        check(info['schema'] == 1 and info['build'] == meta['client'] and
              re.fullmatch('[0-9a-f]{40}', info['privateRevision']) and
              re.fullmatch('[0-9a-f]{64}', info['originalDigest']) and
              1 < len(info['tools']) < 512, 'Invalid build or tool index')
        tools = {}
        for row in info['tools']:
            name = safe_name(row['path'])
            allowed = RUNNER | set(COMMANDS) | {PLAY, 'manifest.json', 'README.txt'}
            check((name.startswith('app/') or name in allowed) and name not in tools and
                  row['length'] == z.getinfo(name).file_size and re.fullmatch('[0-9a-f]{64}', row['sha256']),
                  'Invalid tool list')
            tools[name] = row['sha256']
        check(RUNNER | {'00-Start.cmd', '01-Prepare.cmd', '02-E2E.cmd', '03-Verify.cmd'} | {PLAY, 'manifest.json', 'app/SoloStone.exe', 'app/release.json',
              'app/payload.json', 'README.txt'} <= set(tools), 'Private package has missing tools')
        expected = {'game/' + p: h for p, h in game.items()}
        check(not set(expected).intersection(tools), 'Duplicate runtime path')
        expected.update(tools)
        check(names == set(expected) | {'kit.json'}, 'Unlisted file found')
        check(json.loads(z.read('app/release.json'))['version'] == info['runtime'], 'Runtime version mismatch')
        for name, value in expected.items():
            with z.open(name) as reader:
                check(file_hash(reader) == value.lower(), 'Stored file digest mismatch')
        print(f"PRIVATE_ARCHIVE_OK client={info['build']} runtime={info['runtime']} game_files={len(game)} "
              f"tools={len(tools)} bytes={path.stat().st_size}")


def package(snapshot, release, tools, target, revision, *, reuse=None):
    private_location(snapshot)
    target = private_location(target)
    check(not target.exists(), 'The destination must be a new version directory')
    check(re.fullmatch('[0-9a-f]{40}', revision), 'Pass the exact private tools commit')
    check(snapshot.suffix == '.ssclient', 'Use a verified .ssclient archive')
    ordinary(snapshot)
    sidecar = Path(str(snapshot) + '.sha256')
    ordinary(sidecar)
    check(sidecar.stat().st_size < 128, 'Invalid input digest')
    original = sidecar.read_text(encoding='ascii').strip().lower()
    check(re.fullmatch('[0-9a-f]{64}', original), 'Invalid personal archive receipt')
    with zipfile.ZipFile(snapshot) as z:
        meta, game = game_index(z)
        check(entries(z) == {'game/' + k for k in game} | {'manifest.json'}, 'Expected only game files')
        manifest = z.read('manifest.json')
    build = meta['client']
    if reuse is not None:
        reuse = private_location(reuse)
        check(target.parent == reuse / 'editions' and (reuse / 'game').is_dir(), 'Expected the shared edition layout')
        ordinary(reuse / 'manifest.json')
        check((reuse / 'manifest.json').read_bytes() == manifest, 'Source manifest mismatch')
        target.parent.mkdir(mode=0o700, exist_ok=True)
    required = snapshot.stat().st_size if reuse is None else 0
    check(shutil.disk_usage(target.parent).free > required + 1024**3, 'Not enough private disk space')
    lines = (release / 'SHA256SUMS.txt').read_text(encoding='ascii').splitlines()
    for name in (RUNTIME, PLAY):
        check(digest(release / name) + '  ' + name in lines, 'Release does not match checksums')
    with zipfile.ZipFile(release / RUNTIME) as z:
        app = {name: z.read(name) for name in entries(z) if name.startswith('app/')}
    payload = json.loads(app['app/payload.json'])
    runtime = json.loads(app['app/release.json'])
    cfg = json.loads((ROOT / '.ci/offline-runtime.json').read_text(encoding='utf-8-sig'))
    pin = cfg.get('engine', cfg)
    if 'plugin_sha256' in cfg:
        check(payload['files']['BepInEx/plugins/SoloStone.Plugin.dll'].lower() == cfg['plugin_sha256']
              and hashlib.sha256(app['app/SoloStone.exe']).hexdigest() == cfg['launcher_sha256'],
              'Mismatched direct play components')
    check(runtime['version'] == pin['version'] and runtime['sourceRevision'] ==
          payload['sourceRevision'] == pin['source_revision'] and
          payload['files']['BepInEx/plugins/SabberStoneCore.dll'].lower() == pin.get('rules_sha256', pin['sha256']),
          'Incompatible launcher payload')
    check({name for name in app if name.startswith('app/payload/')} ==
          {'app/payload/' + p for p in payload['files']}, 'Unlisted payload file')
    for rel, sha in payload['files'].items():
        check(hashlib.sha256(app['app/payload/' + rel]).hexdigest() == sha.lower(), 'Corrupted program file')
    for sub, expected in (('launcher', LAUNCHER), ('runner', RUNNER)):
        folder = tools / sub
        check({p.name for p in folder.iterdir()} == expected, 'Unexpected private tools build')
        for path in folder.iterdir():
            ordinary(path)
            key = ('app/' if sub == 'launcher' else '') + path.name
            if sub == 'launcher' and path.name not in ('SoloStone.exe', 'SoloStone.exe.config'):
                check(app[key] == path.read_bytes(), 'Launcher dependency versions do not match')
            app[key] = path.read_bytes()
    app[PLAY] = (release / PLAY).read_bytes()
    check({name for name in app if name.startswith('app/') and not name.startswith(('app/LICENSES/', 'app/payload/'))}
          == {'app/' + p for p in LAUNCHER | {'LICENSE', 'LICENSE-ADDITIONAL-PERMISSION.md', 'NOTICE', 'NOTICE.txt',
                                               'payload.json', 'release.json', 'SOURCE.txt'}},
          'Unexpected application files')
    app['app/SOURCE.txt'] += ('\nPrivate kit launcher and test driver source commit: ' + revision + '\n').encode('ascii')
    for cmd, flag in COMMANDS.items():
        app[cmd] = ('@echo off\r\nsetlocal\r\n"%~dp0SoloStone-Private.exe" ' + flag +
                    '\r\nset "rc=%errorlevel%"\r\n' +
                    ('if not "%rc%"=="0" pause\r\n' if flag == '--run' else '') +
                    'exit /b %rc%\r\n').encode('ascii')
    app['README.txt'] = (ROOT / 'installer/SoloStone.PrivateKit/README.zh-CN.md').read_text(encoding='utf-8').encode('utf-8-sig')
    metadata = {'schema': 1, 'build': build, 'runtime': runtime['version'], 'privateRevision': revision,
                'originalDigest': original, 'tools': []}
    filename = 'SoloStone-Private-' + build + '-' + revision[:10] + '.vault.zip'
    stage = Path(tempfile.mkdtemp(prefix='private-e2e-stage-', dir=target.parent))
    try:
        if reuse is not None:
            # A separate work copy will be set up by the runner. All original bytes are checked before setup.
            check(digest(snapshot) == original, 'Invalid original archive')
            for name, value in sorted({**app, 'manifest.json': manifest}.items()):
                dest = stage / safe_name(name)
                dest.parent.mkdir(parents=True, exist_ok=True)
                with dest.open('xb') as output:
                    output.write(value)
                metadata['tools'].append({'path': name, 'length': len(value), 'sha256': digest(dest)})
            (stage / 'kit.json').write_text(json.dumps(metadata, separators=(',', ':'), sort_keys=True), encoding='utf-8')
            stage.rename(target)
            print('PRIVATE_EDITION_READY build=' + build + ' revision=' + revision)
            return
        path = stage / filename
        with snapshot.open('rb') as source, path.open('xb') as output:
            check(file_hash(source, output) == original, 'Source digest mismatch')
        print('Verified original archive while copying. Appending the isolated launcher.', flush=True)
        with zipfile.ZipFile(path, 'a', compression=zipfile.ZIP_STORED, allowZip64=True) as z:
            for name, value in sorted({**app, 'manifest.json': manifest}.items()):
                if name != 'manifest.json':
                    z.writestr(safe_name(name), value)
                metadata['tools'].append({'path': name, 'length': len(value), 'sha256': hashlib.sha256(value).hexdigest()})
            z.writestr('kit.json', json.dumps(metadata, separators=(',', ':'), sort_keys=True).encode('utf-8'))
        (stage / (filename + '.sha256')).write_text(digest(path) + '\n', encoding='ascii')
        (stage / ENTRY).write_bytes(app[ENTRY])
        (stage / (ENTRY + '.config')).write_bytes(app[ENTRY + '.config'])
        (stage / 'README.txt').write_bytes(app['README.txt'])
        verify(path)
        check(not target.exists(), 'Target appeared while building')
        stage.rename(target)
        print('PRIVATE_KIT_READY ' + filename)
    finally:
        if stage.exists() and stage.parent == target.parent and not stage.is_symlink():
            shutil.rmtree(stage)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    modes = ap.add_subparsers(dest='action', required=True)
    make = modes.add_parser('assemble', help='Build under a new private directory, outside the source tree')
    for name in ('snapshot', 'release', 'tools', 'out'):
        make.add_argument('--' + name, required=True, type=Path)
    make.add_argument('--revision', required=True)
    make.add_argument('--reuse', type=Path, help='Existing ready directory. Use --out READY/editions/NEW for a program-only install.')
    inspect = modes.add_parser('verify')
    inspect.add_argument('path', type=Path)
    args = ap.parse_args()
    if args.action == 'verify':
        verify(args.path)
    else:
        package(args.snapshot, args.release, args.tools, args.out, args.revision, reuse=args.reuse)


if __name__ == '__main__':
    main()
