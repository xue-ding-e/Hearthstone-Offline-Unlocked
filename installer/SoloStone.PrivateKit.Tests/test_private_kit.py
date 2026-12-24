#!/usr/bin/env python3
"""Cross-platform package and Mono integration tests. All game inputs are small synthetic files."""
import json
import runpy
import shutil
import subprocess
import sys
import tempfile
import zipfile
from hashlib import sha256
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import private_kit as kit


def reject(fn):
    try:
        fn()
    except (ValueError, FileExistsError):
        return
    raise AssertionError('Unexpected acceptance')


def call(argv, cwd, ok=True, message=None):
    p = subprocess.run(argv, cwd=cwd, timeout=150, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, text=True, errors='replace')
    if ((p.returncode == 0) != ok or (message and message not in p.stdout)):
        raise AssertionError((argv[0], argv[-1], p.returncode, message, p.stdout[-1500:]))


def json_bytes(value):
    return json.dumps(value, separators=(',', ':')).encode('ascii')


def put(path, data):
    path.parent.mkdir(exist_ok=True, parents=True)
    path.write_bytes(data)


def make_inputs(scratch, source, tools):
    fake = scratch / 'fixture'
    raw = scratch / 'artifacts'
    fake_build = '0.0.0'
    fake_id = fake_build + '.1'
    files = {'Hearthstone.exe', 'UnityPlayer.dll', 'Hearthstone_Data/Managed/Assembly-CSharp.dll',
             'Hearthstone_Data/Managed/blizzard.bgsclient.dll'}
    rows = []
    inputs = scratch / 'sample.ssclient'
    with zipfile.ZipFile(inputs, 'w', allowZip64=True) as z:
        for path in sorted(kit.MINIMUM | files):
            buf = ('example asset ' + path).encode('ascii')
            rows.append({'path': path, 'length': len(buf), 'sha256': sha256(buf).hexdigest()})
            with z.open('game/' + path, 'w', force_zip64=True) as f:
                f.write(buf)
        z.writestr('manifest.json', json_bytes({'schema': 1, 'client': fake_id, 'files': rows}))
    put(Path(str(inputs) + '.sha256'), kit.digest(inputs).encode('ascii'))
    pins = {'schema': 1, 'version': fake_build, 'build': '1',
            'files': {f['path']: f['sha256'] for f in rows if f['path'] in files}}
    put(fake / 'installer/tested-client.json', json_bytes(pins))
    for rel in ['SoloStone.ClientSetup/asInvoker.manifest', 'SoloStone.ClientSetup/BundleInstall.cs',
                'SoloStone.ClientArchive/ClientArchive.cs', 'assets/launcher.ico',
                'SoloStone.PrivateKit/Program.cs', 'SoloStone.PrivateKit/ExtractKit.cs',
                'SoloStone.PrivateKit/README.zh-CN.md', 'SoloStone.PrivateKit/SoloStone.PrivateKit.csproj']:
        put(fake / 'installer' / rel, (source / 'installer' / rel).read_bytes())

    # The disposable project has its own resource. Never replace or extend the production allowlist.
    synthetic_tools = scratch / 'fixture-tools'
    shutil.copytree(tools / 'launcher', synthetic_tools / 'launcher')
    call(['dotnet', 'build', str(fake / 'installer/SoloStone.PrivateKit'), '-c', 'Release', '-o',
          str(synthetic_tools / 'runner'), '-p:NuGetAudit=false', '-p:DebugSymbols=false', '-p:DebugType=none',
          '--artifacts-path', str(scratch / 'obj'), '-v:q'], source)
    assert kit.digest(synthetic_tools / 'runner' / kit.ENTRY) != kit.digest(tools / 'runner' / kit.ENTRY)
    # A tiny fake platform release using real common dependencies, without a player, endpoint or original client.
    raw.mkdir()
    payload_name = 'BepInEx/plugins/SabberStoneCore.dll'
    payload = b'fixture, not an assembly'
    pin = {'source_revision': '1' * 40, 'version': 'example', 'sha256': sha256(payload).hexdigest()}
    put(fake / '.ci/offline-runtime.json', json_bytes({'engine': pin}))
    engine = {'version': pin['version'], 'sourceRevision': pin['source_revision']}
    with zipfile.ZipFile(raw / kit.RUNTIME, 'w') as z:
        for name in kit.LAUNCHER:
            z.write(tools / 'launcher' / name, 'app/' + name)
        for name in ['LICENSE', 'LICENSE-ADDITIONAL-PERMISSION.md', 'NOTICE', 'NOTICE.txt', 'SOURCE.txt']:
            z.writestr('app/' + name, 'Fixture')
        z.writestr('app/release.json', json_bytes(engine))
        z.writestr('app/payload/' + payload_name, payload)
        z.writestr('app/payload.json', json_bytes(dict(engine, files={payload_name: pin['sha256']})))
    put(raw / kit.PLAY, b'fixture')
    put(raw / 'SHA256SUMS.txt', ''.join(kit.digest(raw / n) + '  ' + n + '\n'
                                        for n in (kit.PLAY, kit.RUNTIME)).encode('ascii'))
    return fake, raw, synthetic_tools, inputs


def tests(scratch, source, tools):
    check_entry = runpy.run_path(str(source / '.ci/verify-release.py'))['check_entry']
    for name in ['app/SoloStone-Private.exe', 'player/kit.json', 'player/old.vault.zip',
                 'player/foo.vault.zip.sha256', 'game/data.bin', 'work/SoloStoneMods/test.txt']:
        reject(lambda: check_entry(name, set(), 7))
    fake, release, test_tools, inputs = make_inputs(scratch, source, tools)
    kit.ROOT = fake
    dst = scratch / 'offline kit'
    for name in ['../a', 'a//b', '/var', 'a\\b', 'aux.exe', 'bad. ', 'bad.txt:secret', 'LPT2/a', 'a*']:
        reject(lambda: kit.safe_name(name))
    reject(lambda: kit.package(inputs, release, test_tools, fake / 'leak', '2' * 40))
    original = kit.digest(inputs)
    kit.package(inputs, release, test_tools, dst, '2' * 40)
    assert kit.digest(inputs) == original
    reject(lambda: kit.package(inputs, release, test_tools, dst, '2' * 40))
    package = next(dst.glob('*.vault.zip'))
    token = kit.digest(package)
    ready = dst / ('ready-' + token[:16])
    helper = ['mono', str(dst / kit.ENTRY)]
    call(helper + ['--smoke'], dst, False, 'PRIVATE_KIT_FAILED')
    call(helper + ['--invalid'], dst, False)
    assert not ready.exists()
    receipt = Path(str(package) + '.sha256')
    receipt.write_text('0' * 64)
    reject(lambda: kit.verify(package))
    call(helper + ['--extract'], dst, False, 'PRIVATE_KIT_FAILED')
    assert not list(dst.glob('ready-*'))
    receipt.write_text(token)
    call(helper + ['--extract'], dst, True, 'PRIVATE_EXTRACT_OK fresh=true')
    call(helper + ['--extract'], dst, True, 'PRIVATE_EXTRACT_OK fresh=false')
    call(helper + ['--verify'], dst, True, 'PRIVATE_SOURCE_OK client=0.0.0.1 files=9')
    pipeline = ['pwsh', '-NoProfile', '-NonInteractive', '-File', str(source / '.ci/private-e2e.ps1')]
    call(pipeline + ['-Kit', str(dst), '-Mode', 'Verify'], source, True, 'PASS private Verify')
    call(pipeline + ['-Kit', str(dst), '-Mode', 'Smoke'], source, False, 'require Windows')
    call(pipeline + ['-Kit', str(source / 'installer')], source, False, 'in checkout refused')
    edition = ready / 'editions' / 'next'
    kit.package(inputs, release, test_tools, edition, '3' * 40, reuse=ready)
    assert not (edition / 'game').exists() and not (edition / 'work').exists()
    call(['mono', str(edition / kit.ENTRY), '--verify'], edition, True, 'PRIVATE_SOURCE_OK')
    call(pipeline + ['-Kit', str(edition), '-Mode', 'Verify'], source, True, 'PASS private Verify')
    reject(lambda: kit.package(inputs, release, test_tools, scratch / 'wrong', '4' * 40, reuse=ready))
    # The production binary must refuse the same synthetic version when tested directly.
    prod = scratch / 'production'
    shutil.copytree(ready, prod)
    mode = prod / kit.ENTRY
    shutil.copy2(tools / 'runner' / kit.ENTRY, mode)
    meta = json.loads((prod / 'kit.json').read_bytes())
    for row in meta['tools']:
        if row['path'] == kit.ENTRY:
            row.update(length=mode.stat().st_size, sha256=kit.digest(mode))
    put(prod / 'kit.json', json_bytes(meta))
    call(['mono', str(mode), '--verify'], prod, False, 'PRIVATE_KIT_FAILED')
    # The cache must not mask corruption of the original package.
    with package.open('ab') as f:
        f.write(b'bad')
    call(helper + ['--verify'], dst, False, 'PRIVATE_KIT_FAILED')
    call(pipeline + ['-Kit', str(dst), '-Mode', 'Verify'], source, False, 'Private Verify failed')
    with package.open('r+b') as f:
        f.truncate(package.stat().st_size - 3)
    assert kit.digest(package) == token
    keep = ready / 'work/SoloStoneMods/saves/keep.txt'
    put(keep, b'sample save')
    call(helper + ['--verify'], dst, True, 'PRIVATE_SOURCE_OK')
    for name in ('game/extra.dat', 'app/unlisted.dll'):
        extra = ready / name
        put(extra, b'bad')
        call(helper + ['--verify'], dst, False, 'PRIVATE_KIT_FAILED')
        extra.unlink()
    for name in ('game/Hearthstone.exe', 'app/SoloStone.exe'):
        item = ready / name
        saved = item.read_bytes()
        put(item, b'!' + saved[1:])
        call(helper + ['--verify'], dst, False, 'PRIVATE_KIT_FAILED')
        put(item, saved)
    assert keep.read_bytes() == b'sample save'
    call(helper + ['--verify'], dst, True, 'PRIVATE_SOURCE_OK')
    # Even a new outer checksum cannot authorize path traversal in an archive.
    with zipfile.ZipFile(package, 'a') as z:
        z.writestr('../escaped.txt', 'invalid')
    receipt.write_text(kit.digest(package))
    reject(lambda: kit.verify(package))
    call(helper + ['--extract'], dst, False, 'PRIVATE_KIT_FAILED')
    assert not (dst / 'escaped.txt').exists() and len(list(dst.glob('ready-*'))) == 1
    print('PASS synthetic private kit: ZIP64, warm cache, version isolation, checksums, file sets, paths, preserved saves')


if __name__ == '__main__':
    if not __debug__:
        raise RuntimeError('Run without Python optimization')
    with tempfile.TemporaryDirectory(prefix='kit-qa-') as root:
        tests(Path(root), kit.ROOT, Path(sys.argv[1]).resolve())
