#!/usr/bin/env python3
"""Build a self-contained macOS SoloStone.app bundle (and optional .dmg) for osx-arm64 or osx-x64.

Assembles:
  - Self-contained .NET 10 + Avalonia SoloStone launcher in SoloStone.app/Contents/MacOS/ (no .pdb symbols)
  - Verified macOS loader (Doorstop 4.6.0, BepInEx 5.4.23.6, Unix Unity Mono corlibs),
    release SoloStone.Plugin.dll, SabberStoneCore.dll, client.config, and payload.json
    in SoloStone.app/Contents/Resources/payload/
  - Licence texts and SOURCE.txt in SoloStone.app/Contents/Resources/LEGAL/

Release safety checks (matching installer/stage.py and installer/build.ps1):
  - Verifies every loader archive and file against installer/loader-inputs.macos.json
  - Scans SoloStone.Plugin.dll for any stray test-hook markers (stage.PLUGIN_MARKERS)
  - With --client-reference <Hearthstone folder>, checks by SHA-256 that zero client files leaked into the payload
  - On macOS, ad-hoc signs SoloStone.app and (with --dmg) packages SoloStone-<version>-macos-<arch>.dmg via hdiutil
"""
import argparse
import base64
import hashlib
import json
import os
import re
import shutil
import struct
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True

ROOT = Path(__file__).resolve().parent.parent
INSTALLER = ROOT / "installer"
MAC_LOADER_LIST = INSTALLER / "loader-inputs.macos.json"

sys.path.insert(0, str(INSTALLER))
import stage  # noqa: E402


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def run(cmd, cwd=ROOT):
    print("+", " ".join(str(c) for c in cmd), flush=True)
    subprocess.run([str(c) for c in cmd], cwd=str(cwd), check=True)


def git_revision() -> str:
    return stage.source_revision()


def decode_minisign_public_key(label: str, key: str) -> bytes:
    """Decode and validate a minisign Ed25519 public key (42 bytes: b'Ed' + 8-byte key ID + 32-byte pubkey)."""
    if not stage.KEY_SHAPE.match(key):
        raise RuntimeError(f"{label} must be a minisign public key (RW...). Never pass a private key.")
    try:
        raw = base64.b64decode(key.encode("ascii"), validate=True)
    except Exception as error:
        raise RuntimeError(f"{label} is not valid base64: {error}") from error
    if len(raw) != 42 or raw[:2] != b"Ed":
        raise RuntimeError(f"{label} must decode to a 42-byte minisign Ed25519 public key (prefix 'Ed').")
    return raw


REPO_SHAPE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}/[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")


def validate_release_args(args):
    """Refuse a bad release build before anything runs: the version must be valid SemVer, the keys valid minisign
    Ed25519 public keys with distinct key IDs, and the output folder outside the checkout."""
    if not valid_semver(args.version):
        raise RuntimeError(f"--version must be a valid SemVer version: {args.version!r}")
    if args.repo and (not REPO_SHAPE.fullmatch(args.repo) or ".." in args.repo):
        raise RuntimeError(f"--repo must be owner/name without '..': {args.repo!r}")
    root_raw = decode_minisign_public_key("--root-key", args.root_key) if args.root_key else None
    sign_raw = decode_minisign_public_key("--signing-key", args.signing_key) if args.signing_key else None
    if (args.root_key or args.signing_key) and (
            not args.root_key or not args.signing_key or args.root_key == args.signing_key or not args.repo):
        raise RuntimeError(
            "--root-key and --signing-key need each other, must differ, and need --repo for SOURCE.txt"
        )
    if root_raw and sign_raw and root_raw[2:10] == sign_raw[2:10]:
        raise RuntimeError("--root-key and --signing-key must have distinct minisign key IDs")
    if isinstance(args.seq_floor, bool) or args.seq_floor < 0:
        raise RuntimeError(f"--seq-floor must be >= 0: {args.seq_floor}")
    if (getattr(args, "staged_app", None) or getattr(args, "skip_launcher_build", False)) and (
            args.root_key or args.signing_key or args.seq_floor > 0):
        raise RuntimeError(
            "--root-key, --signing-key, and --seq-floor compile into SoloStone.Launcher.Mac and cannot be combined "
            "with --staged-app or --skip-launcher-build"
        )
    try:
        return stage.outside_checkout(args.out)
    except SystemExit as error:
        raise RuntimeError(f"--out must be outside the checkout: {args.out}") from error


def plugin_build_command(dotnet, refs: Path, artifacts_path: Path):
    """dotnet build for the release plugin, with every intermediate under --artifacts-path (outside ROOT), so the
    git work tree stays 100% clean (release_build.py stage requires that)."""
    return [
        dotnet, "build", ROOT / "plugin" / "OfflineProbe.csproj",
        "-c", "Debug",
        "-p:EngineSource=true",
        "-p:Installer=true",
        "-p:MacClient=true",
        f"-p:GameReferences={refs / 'game'}",
        f"-p:BepInExReferences={refs / 'bepinex'}",
        "-p:NuGetAudit=false",
        "--artifacts-path", artifacts_path,
        *stage.no_machine_paths(),
    ]


def launcher_publish_command(dotnet, rid, out_dir, root_key, signing_key, repo, seq_floor):
    """dotnet publish for the macOS launcher with the update keys compiled in. Every intermediate goes under
    out_dir/.launcher-build (dotnet publish takes no --no-incremental: wiping .launcher-build and .launcher-publish
    before each run is what stops a variant reusing another's compiled values)."""
    return [
        dotnet, "publish",
        INSTALLER / "SoloStone.Launcher.Mac" / "SoloStone.Launcher.Mac.csproj",
        "-c", "Release",
        "-r", rid,
        "--self-contained", "true",
        "-p:NuGetAudit=false",
        f"-p:SoloStoneRootKey={root_key}",
        f"-p:SoloStoneSigningKey={signing_key}",
        f"-p:SoloStoneRepo={repo}",
        f"-p:SoloStoneSeqFloor={seq_floor}",
        "--artifacts-path", out_dir / ".launcher-build",
        *stage.no_machine_paths(),
        "-o", out_dir / ".launcher-publish",
    ]


def check_launcher_no_hooks(launcher_dll: Path):
    if not launcher_dll.is_file():
        raise RuntimeError(f"Published launcher has no managed DLL: {launcher_dll}")
    found = stage.has_hook_traces(launcher_dll)
    if found:
        raise RuntimeError(f"Release launcher {launcher_dll.name} contains test-hook traces: {', '.join(found)}")
    print(f"hook scan ok: {launcher_dll.name} has zero test-hook markers")


def build_icns_from_ico(ico_path: Path, icns_path: Path):
    """Build a multi-resolution macOS .icns from PNG frames inside installer/assets/launcher.ico."""
    data = ico_path.read_bytes()
    _, ico_type, count = struct.unpack_from("<HHH", data, 0)
    if ico_type != 1 or count == 0:
        raise RuntimeError(f"Invalid ICO file: {ico_path}")

    # macOS .icns chunk tags for raw PNG payloads (16, 32, 64, 128, 256 px).
    tag_for_size = {16: b"icp4", 32: b"icp5", 64: b"icp6", 128: b"ic07", 256: b"ic08"}
    chunks = []
    for i in range(count):
        w, h, _, _, _, _, size, offset = struct.unpack_from("<BBBBHHII", data, 6 + i * 16)
        dim = 256 if w == 0 else w
        tag = tag_for_size.get(dim)
        if tag is None:
            continue
        frame = data[offset:offset + size]
        if not frame.startswith(b"\x89PNG\r\n\x1a\n"):
            continue
        chunks.append(tag + struct.pack(">I", 8 + len(frame)) + frame)

    if not chunks:
        raise RuntimeError(f"No PNG frames found in {ico_path}")

    body = b"".join(chunks)
    icns_path.parent.mkdir(parents=True, exist_ok=True)
    icns_path.write_bytes(b"icns" + struct.pack(">I", 8 + len(body)) + body)


def write_info_plist(app_dir: Path, version: str):
    plist = f"""<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>SoloStone</string>
    <key>CFBundleExecutable</key>
    <string>SoloStone</string>
    <key>CFBundleGetInfoString</key>
    <string>SoloStone {version}</string>
    <key>CFBundleIconFile</key>
    <string>SoloStone.icns</string>
    <key>CFBundleIdentifier</key>
    <string>org.solostone.launcher</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>SoloStone</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>{version}</string>
    <key>CFBundleVersion</key>
    <string>{version}</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.games</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
"""
    (app_dir / "Contents" / "Info.plist").write_text(plist, encoding="utf-8")


def write_source_txt(legal_dir: Path, version: str, repo: str, revision: str):
    template = (INSTALLER / "SOURCE.template.txt").read_text(encoding="utf-8")
    source_line = f"https://github.com/{repo}" if repo else "(local build — no repository specified)"
    text = (
        template
        .replace("@VERSION@", version)
        .replace("@SOURCE_LINE@", source_line)
        .replace("@REVISION@", revision)
    )
    (legal_dir / "SOURCE.txt").write_text(text, encoding="utf-8")


def check_plugin_no_hooks(plugin_dll: Path):
    found = stage.has_hook_traces(plugin_dll, stage.PLUGIN_MARKERS)
    if found:
        raise RuntimeError(f"Release plugin {plugin_dll.name} contains test-hook markers: {', '.join(found)}")
    print(f"hook scan ok: {plugin_dll.name} has zero test-hook markers")


HEX64 = re.compile(r"^[0-9a-fA-F]{64}$")
# Strict SemVer, matching the launcher's SemVer.Valid (ReleaseManifest.cs:12-13):
# <=64 chars, no leading zeros, and at most 6 digits per numeric core component.
SEMVER = re.compile(r"^(0|[1-9]\d{0,5})\.(0|[1-9]\d{0,5})\.(0|[1-9]\d{0,5})(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$")
SEMVER_MAX_LENGTH = 64


def valid_semver(version: str) -> bool:
    return isinstance(version, str) and len(version) <= SEMVER_MAX_LENGTH and bool(SEMVER.fullmatch(version))
# The files the launcher's Payload.Verify (Core.cs) refuses to install without, mirrored here.
MANDATORY_PAYLOAD_FILES = (
    "client.config",
    "libdoorstop.dylib",
    "BepInEx/core/BepInEx.dll",
    "BepInEx/core/BepInEx.Preloader.dll",
    "BepInEx/core/0Harmony.dll",
    "BepInEx/unstripped_corlib/mscorlib.dll",
    "BepInEx/plugins/SoloStone.Plugin.dll",
    "BepInEx/plugins/SabberStoneCore.dll",
)
# The pinned client files a real macOS Hearthstone install must have as regular files.
REQUIRED_CLIENT_FILES = (
    "Hearthstone.app/Contents/MacOS/Hearthstone",
    "Hearthstone.app/Contents/Frameworks/UnityPlayer.dylib",
    "Hearthstone.app/Contents/Resources/Data/Managed/Assembly-CSharp.dll",
    "Hearthstone.app/Contents/Resources/Data/Managed/blizzard.bgsclient.dll",
    "Data/OSX/dbf.unity3d",
    "Data/OSX/asset_manifest.unity3d",
)


def safe_payload_rel(rel, payload_path: Path) -> Path:
    """payload.json keys must be strictly relative POSIX paths inside the payload folder."""
    unsafe = f"Staged payload.json has an unsafe file path in {payload_path.name}: {rel!r}"
    if not isinstance(rel, str) or not rel or "\\" in rel or rel != rel.strip():
        raise RuntimeError(unsafe)
    if os.path.isabs(rel) or Path(rel).is_absolute() or rel.startswith("/"):
        raise RuntimeError(unsafe)
    parts = rel.split("/")
    if any(part in ("", ".", "..") for part in parts):
        raise RuntimeError(unsafe)
    return Path(*parts)


def iter_regular_files(root: Path):
    """Every regular, non-symlink file under root. Symlinked folders are never descended into."""
    def walk_error(error):
        raise error

    for dirpath, dirnames, filenames in os.walk(root, followlinks=False, onerror=walk_error):
        dirnames[:] = [name for name in dirnames if not os.path.islink(os.path.join(dirpath, name))]
        for name in filenames:
            item = Path(dirpath) / name
            if not item.is_symlink() and item.is_file():
                yield item


def resolve_client_root(client_ref: Path) -> Path:
    """The Hearthstone client root to compare against. An empty or unrecognized folder must never pass silently.

    On macOS, Data/OSX is a sibling of Hearthstone.app (<client_root>/Data/OSX), not inside the bundle
    (see MacHost.cs:106,138), so return the root holding both and scan all of it. Symlinks anywhere in
    the checked layout are refused so recursive scanning cannot skip or rewrite its contents.
    """
    if client_ref.is_symlink() or not client_ref.is_dir():
        raise RuntimeError(f"--client-reference folder not found (or a symlink): {client_ref}")

    def looks_like_client(app: Path) -> bool:
        item = app / "Contents" / "MacOS" / "Hearthstone"
        return not item.is_symlink() and item.is_file()

    if looks_like_client(client_ref):
        client_root = client_ref.parent
    elif looks_like_client(client_ref / "Hearthstone.app"):
        if (client_ref / "Hearthstone.app").is_symlink():
            raise RuntimeError(f"--client-reference Hearthstone.app must not be a symlink: {client_ref}")
        client_root = client_ref
    else:
        raise RuntimeError(
            f"--client-reference does not look like a macOS Hearthstone client "
            f"(no Hearthstone executable at Contents/MacOS/Hearthstone): {client_ref}"
        )

    client_root = client_root.resolve()
    data = client_root / "Data"
    osx = data / "OSX"
    for item, name in ((data, "Data"), (osx, "Data/OSX")):
        if item.is_symlink() or not item.is_dir():
            raise RuntimeError(f"--client-reference has no real {name} folder: {client_ref}")
    for rel in REQUIRED_CLIENT_FILES:
        item = client_root / rel
        if item.is_symlink() or not item.is_file() or os.path.realpath(item) != str(item):
            raise RuntimeError(f"--client-reference is missing the required regular client file {rel}: {client_ref}")
    return client_root


def check_no_client_files(payload_dir: Path, client_ref: Path):
    """Refuse the build if any payload file matches any file in the Hearthstone client by SHA-256."""
    client_root = resolve_client_root(client_ref)

    payload_by_size = {}
    payload_count = 0
    for item in iter_regular_files(payload_dir):
        payload_count += 1
        size = item.stat().st_size
        payload_by_size.setdefault(size, []).append((item, sha256(item)))

    checked = 0
    client_count = 0
    for client_file in iter_regular_files(client_root):
        client_count += 1
        size = client_file.stat().st_size
        candidates = payload_by_size.get(size)
        if not candidates:
            continue
        checked += 1
        client_hash = sha256(client_file)
        for payload_file, payload_hash in candidates:
            if client_hash == payload_hash:
                rel_payload = payload_file.relative_to(payload_dir).as_posix()
                rel_client = client_file.relative_to(client_root).as_posix()
                raise RuntimeError(
                    f"REFUSED: payload file {rel_payload} matches Hearthstone client file {rel_client} (SHA-256 {client_hash})"
                )
    if client_count == 0:
        raise RuntimeError(f"--client-reference contains no scannable files: {client_ref}")
    print(f"client-reference check ok: {payload_count} payload files verified clean ({checked} size-matched client files hashed)")


def verify_release_json(payload_dir: Path, expected_revision=None):
    """release.json must match the schema installer/stage.py writes (stage_folder)."""
    path = payload_dir / "release.json"
    if not path.is_file():
        raise RuntimeError(f"Staged app has no release.json: {path}")
    try:
        release = json.loads(path.read_text(encoding="ascii"))
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        raise RuntimeError(f"Staged release.json is not valid ASCII JSON: {path} ({error})")
    schema = release.get("schema") if isinstance(release, dict) else None
    if not isinstance(release, dict) or isinstance(schema, bool) or schema != 1:
        raise RuntimeError(f"Staged release.json has an unexpected schema: {path}")
    version = release.get("version")
    if not isinstance(version, str) or not valid_semver(version):
        raise RuntimeError(f"Staged release.json has no valid SemVer version: {path} ({version!r})")
    save_schema = release.get("saveSchema")
    if isinstance(save_schema, bool) or not isinstance(save_schema, int) or save_schema <= 0:
        raise RuntimeError(f"Staged release.json has no valid saveSchema: {path}")
    revision = release.get("sourceRevision")
    if not isinstance(revision, str) or not revision.strip():
        raise RuntimeError(f"Staged release.json has no sourceRevision: {path}")
    if expected_revision is not None and revision != expected_revision:
        raise RuntimeError(
            f"Staged release.json sourceRevision {revision!r} does not match payload.json {expected_revision!r}: {path}"
        )
    version_file = payload_dir / "VERSION.txt"
    if not version_file.is_file():
        raise RuntimeError(f"Staged app has no VERSION.txt: {version_file}")
    version_text = version_file.read_text(encoding="utf-8").strip()
    if version_text != version:
        raise RuntimeError(
            f"Staged VERSION.txt {version_text!r} does not match release.json {version!r}"
        )


def verify_staged_payload(payload_dir: Path):
    """Verify a staged app's payload before signing: payload.json hashes, the pinned loader files, and release.json."""
    payload_path = payload_dir / "payload.json"
    if not payload_path.is_file():
        raise RuntimeError(f"Staged app has no payload.json: {payload_path}")
    payload = json.loads(payload_path.read_text(encoding="utf-8"))
    schema = payload.get("schema") if isinstance(payload, dict) else None
    if not isinstance(payload, dict) or isinstance(schema, bool) or schema != 1:
        raise RuntimeError(f"Staged payload.json has an unexpected schema: {payload_path}")
    for key in ("doorstopVersion", "bepInExVersion", "sourceRevision"):
        value = payload.get(key)
        if not isinstance(value, str) or not value.strip():
            raise RuntimeError(f"Staged payload.json has no valid {key}: {payload_path}")

    files_map = payload.get("files")
    if not isinstance(files_map, dict) or not files_map:
        raise RuntimeError(f"Staged payload.json lists no files: {payload_path}")
    resolved_payload_dir = payload_dir.resolve()
    for rel, expected in files_map.items():
        safe = safe_payload_rel(rel, payload_path)
        item = payload_dir / safe
        if item.is_symlink() or not item.is_file():
            raise RuntimeError(f"Staged payload file missing or is a symlink: {rel}")
        try:
            item.resolve().relative_to(resolved_payload_dir)
        except ValueError:
            raise RuntimeError(f"Staged payload.json has an unsafe file path: {rel!r}")
        if not isinstance(expected, str) or not HEX64.fullmatch(expected):
            raise RuntimeError(f"Staged payload.json has a non-SHA-256 hash for {rel}: {expected!r}")
        actual = sha256(item)
        if actual != expected:
            raise RuntimeError(f"Staged payload file hash mismatch: {rel} ({actual} != {expected})")

    for rel in MANDATORY_PAYLOAD_FILES:
        if not files_map.get(rel):
            raise RuntimeError(f"Staged payload.json does not list the mandatory file {rel}")

    for key, rel in (("pluginSha256", "BepInEx/plugins/SoloStone.Plugin.dll"),
                     ("engineSha256", "BepInEx/plugins/SabberStoneCore.dll")):
        value = payload.get(key)
        if not isinstance(value, str) or not HEX64.fullmatch(value):
            raise RuntimeError(f"Staged payload.json {key} is not a 64-hex SHA-256: {value!r}")
        if value != files_map.get(rel):
            raise RuntimeError(f"Staged payload.json {key} does not match {rel}")

    loader_meta = json.loads(MAC_LOADER_LIST.read_text(encoding="utf-8"))
    for entry in loader_meta["files"]:
        pinned = entry["path"]
        safe_payload_rel(pinned, payload_path)
        if files_map.get(pinned) != entry["sha256"]:
            raise RuntimeError(
                f"Staged payload.json does not pin the loader file {pinned} with its SHA-256"
            )
        item = payload_dir / pinned
        if item.is_symlink() or not item.is_file():
            raise RuntimeError(f"Staged app is missing the pinned loader file {pinned}")
        actual = sha256(item)
        if actual != entry["sha256"]:
            raise RuntimeError(
                f"Staged loader file hash mismatch: {pinned} ({actual} != {entry['sha256']})"
            )

    verify_release_json(payload_dir, expected_revision=payload.get("sourceRevision"))
    print(f"staged payload ok: {len(files_map)} payload files and {len(loader_meta['files'])} loader files verified")


def package_dmg(app_dir: Path, out_dir: Path, version: str, rid: str) -> Path:
    if sys.platform != "darwin":
        raise RuntimeError("--dmg requires macOS (hdiutil)")
    arch = "arm64" if rid == "osx-arm64" else "x64"
    dmg_path = out_dir / f"SoloStone-{version}-macos-{arch}.dmg"
    dmg_stage = out_dir / ".dmg-stage"
    if dmg_stage.exists():
        shutil.rmtree(dmg_stage)
    if dmg_path.exists():
        dmg_path.unlink()
    dmg_stage.mkdir(parents=True)

    # Preserve executable bits and ad-hoc signature when staging for hdiutil.
    run(["/bin/cp", "-R", app_dir, dmg_stage / "SoloStone.app"])
    os.symlink("/Applications", dmg_stage / "Applications")

    run([
        "/usr/bin/hdiutil", "create",
        "-volname", "SoloStone",
        "-srcfolder", dmg_stage,
        "-ov",
        "-format", "UDZO",
        dmg_path,
    ])
    shutil.rmtree(dmg_stage, ignore_errors=True)
    print(f"Built DMG: {dmg_path} ({dmg_path.stat().st_size / (1024 * 1024):.1f} MiB, SHA-256 {sha256(dmg_path)})")
    return dmg_path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, help="Output folder where SoloStone.app (and .dmg) will be created")
    parser.add_argument("--version", default="0.7.0", help="SoloStone release version")
    parser.add_argument("--rid", default="osx-arm64", choices=("osx-arm64", "osx-x64"))
    parser.add_argument("--repo", default="", help="GitHub owner/name written into SOURCE.txt")
    parser.add_argument("--root-key", default="", help="minisign public key (RW...) the launcher checks updates with")
    parser.add_argument("--signing-key", default="", help="minisign public key (RW...) update signatures are checked against")
    parser.add_argument("--seq-floor", type=int, default=0, help="lowest manifest seq the launcher accepts")
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--references", default=str(ROOT / "references"), help="Folder containing game/ and bepinex/")
    parser.add_argument("--loader-cache", default=None, help="Optional cache dir for loader_inputs.py")
    parser.add_argument("--client-reference", default=None, help="macOS Hearthstone folder to verify zero client files leaked into payload")
    parser.add_argument("--skip-plugin-build", action="store_true", help="Reuse already-built plugin DLLs")
    parser.add_argument("--skip-launcher-build", action="store_true", help="Reuse already-published launcher dir")
    parser.add_argument("--published-launcher", default=None, help="Path to pre-published launcher directory")
    parser.add_argument("--staged-app", default=None, help="Existing SoloStone.app to verify/sign/package as .dmg on macOS")
    parser.add_argument("--dmg", action="store_true", help="Package SoloStone.app into a compressed .dmg (macOS only)")
    parser.add_argument("--sign-identity", default="-", help="macOS codesign identity (default '-' for ad-hoc)")
    parser.add_argument("--keychain", default=None, help="Optional macOS keychain path containing --sign-identity")
    args = parser.parse_args()

    out_dir = validate_release_args(args)
    out_dir.mkdir(parents=True, exist_ok=True)
    app_dir = out_dir / "SoloStone.app"

    if args.staged_app:
        staged = Path(args.staged_app).resolve()
        if not staged.is_dir():
            raise RuntimeError(f"--staged-app not found: {staged}")
        if staged != app_dir:
            if app_dir.exists():
                shutil.rmtree(app_dir)
            shutil.copytree(staged, app_dir)
        payload_dir = app_dir / "Contents" / "Resources" / "payload"
        check_plugin_no_hooks(payload_dir / "BepInEx" / "plugins" / "SoloStone.Plugin.dll")
        check_launcher_no_hooks(app_dir / "Contents" / "MacOS" / "SoloStone.dll")
        verify_staged_payload(payload_dir)
        staged_release = json.loads((payload_dir / "release.json").read_text(encoding="ascii"))
        if staged_release.get("version") != args.version:
            raise RuntimeError(
                f"Staged app release.json version {staged_release.get('version')!r} does not match --version {args.version!r}"
            )
        if args.client_reference:
            check_no_client_files(payload_dir, Path(args.client_reference))
    else:
        macos_dir = app_dir / "Contents" / "MacOS"
        resources_dir = app_dir / "Contents" / "Resources"
        payload_dir = resources_dir / "payload"
        refs = Path(args.references).resolve()

        if app_dir.exists():
            shutil.rmtree(app_dir)
        macos_dir.mkdir(parents=True)
        payload_dir.mkdir(parents=True)

        # 1. Fetch & verify macOS loader files (Doorstop 4.6.0, BepInEx 5.4.23.6, Unix corlibs)
        loader_stage = out_dir / ".loader-stage"
        fetch_cmd = [sys.executable, INSTALLER / "loader_inputs.py", "fetch", "--list", MAC_LOADER_LIST, "--out", loader_stage]
        if args.loader_cache:
            fetch_cmd += ["--cache", args.loader_cache]
        run(fetch_cmd)

        for item in loader_stage.rglob("*"):
            if item.is_file() and item.name != ".solostone-loader":
                rel = item.relative_to(loader_stage)
                dst = payload_dir / rel
                dst.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(item, dst)

        # 2. Build release plugin (SoloStone.Plugin.dll + SabberStoneCore.dll)
        plugin_artifacts = out_dir / ".plugin-build"
        if not args.skip_plugin_build:
            if plugin_artifacts.exists():
                shutil.rmtree(plugin_artifacts)
            run(plugin_build_command(args.dotnet, refs, plugin_artifacts))
            plugins = list((plugin_artifacts / "bin" / "OfflineProbe").rglob("SoloStone.Plugin.dll"))
            if len(plugins) != 1:
                raise RuntimeError(f"Expected exactly one macOS installer plugin build, found {len(plugins)}")
            plugin_dll = plugins[0]
            plugin_out = plugin_dll.parent
        else:
            plugin_out = ROOT / "plugin" / "bin" / "Debug" / "net48"
            plugin_dll = plugin_out / "SoloStone.Plugin.dll"

        check_plugin_no_hooks(plugin_dll)

        plugins_dst = payload_dir / "BepInEx" / "plugins"
        plugins_dst.mkdir(parents=True, exist_ok=True)
        shutil.copy2(plugin_dll, plugins_dst / "SoloStone.Plugin.dll")
        shutil.copy2(plugin_out / "SabberStoneCore.dll", plugins_dst / "SabberStoneCore.dll")
        shutil.copy2(ROOT / "client.config", payload_dir / "client.config")
        if not args.skip_plugin_build:
            shutil.rmtree(plugin_artifacts, ignore_errors=True)

        if args.client_reference:
            check_no_client_files(payload_dir, Path(args.client_reference))

        # 3. Write payload.json & VERSION.txt
        loader_meta = json.loads(MAC_LOADER_LIST.read_text(encoding="utf-8"))
        revision = git_revision()
        files_map = {}
        for item in sorted(payload_dir.rglob("*")):
            if item.is_file():
                files_map[item.relative_to(payload_dir).as_posix()] = sha256(item)

        payload_json = {
            "schema": 1,
            "bepInExVersion": loader_meta["bepInExVersion"],
            "doorstopVersion": loader_meta["doorstopVersion"],
            "sourceRevision": revision,
            "engineSha256": files_map["BepInEx/plugins/SabberStoneCore.dll"],
            "pluginSha256": files_map["BepInEx/plugins/SoloStone.Plugin.dll"],
            "files": files_map,
        }
        (payload_dir / "payload.json").write_text(json.dumps(payload_json, indent=2) + "\n", encoding="utf-8")
        (payload_dir / "VERSION.txt").write_text(args.version + "\n", encoding="utf-8")
        # Same schema as installer/stage.py (stage_folder). Written after files_map, so it is never listed in
        # payload.json and never copied into the game folder by the installer, like payload.json and VERSION.txt.
        release = {"schema": 1, "version": args.version, "saveSchema": stage.save_schema(), "sourceRevision": revision}
        (payload_dir / "release.json").write_text(json.dumps(release, indent=1) + "\n", encoding="ascii")

        # 3b. Verify the staged payload with the same checks as --staged-app mode, before signing.
        verify_staged_payload(payload_dir)

        # 4. Publish macOS Avalonia launcher (strip .pdb debug symbols)
        launcher_artifacts = out_dir / ".launcher-build"
        launcher_temp_publish = None
        if args.skip_launcher_build and args.published_launcher:
            launcher_src = Path(args.published_launcher).resolve()
        else:
            launcher_src = out_dir / ".launcher-publish"
            launcher_temp_publish = launcher_src
            for tmp_dir in (launcher_artifacts, launcher_src):
                if tmp_dir.exists():
                    shutil.rmtree(tmp_dir)
            run(launcher_publish_command(
                args.dotnet,
                args.rid,
                out_dir,
                args.root_key,
                args.signing_key,
                args.repo,
                args.seq_floor,
            ))

        for item in launcher_src.iterdir():
            if item.is_file() and item.suffix.lower() == ".pdb":
                continue
            dst = macos_dir / item.name
            if item.is_dir():
                shutil.copytree(item, dst)
            else:
                shutil.copy2(item, dst)
        check_launcher_no_hooks(macos_dir / "SoloStone.dll")
        if launcher_temp_publish is not None:
            shutil.rmtree(launcher_artifacts, ignore_errors=True)
            shutil.rmtree(launcher_temp_publish, ignore_errors=True)

        # 5. Bundle Info.plist, SoloStone.icns, SOURCE.txt, and legal files
        write_info_plist(app_dir, args.version)
        ico_src = INSTALLER / "assets" / "launcher.ico"
        if ico_src.is_file():
            build_icns_from_ico(ico_src, resources_dir / "SoloStone.icns")
        legal_dir = resources_dir / "LEGAL"
        legal_dir.mkdir(parents=True, exist_ok=True)
        for name in ("LICENSE", "LICENSE-ADDITIONAL-PERMISSION.md", "NOTICE"):
            src = ROOT / name
            if src.is_file():
                shutil.copy2(src, legal_dir / name)
        if (ROOT / "LICENSES").is_dir():
            shutil.copytree(ROOT / "LICENSES", legal_dir / "LICENSES")
        write_source_txt(legal_dir, args.version, args.repo, revision)

        shutil.rmtree(loader_stage, ignore_errors=True)
        print(f"Built {app_dir} ({args.rid}, {len(files_map)} payload files)")

    # Ensure executable bit and ad-hoc signature on macOS
    exe = app_dir / "Contents" / "MacOS" / "SoloStone"
    if exe.is_file() and os.name != "nt":
        exe.chmod(exe.stat().st_mode | 0o755)
    if sys.platform == "darwin":
        run(["/usr/bin/xattr", "-cr", app_dir])
        sign_cmd = ["/usr/bin/codesign", "--force", "--deep", "--sign", args.sign_identity]
        if args.keychain:
            sign_cmd += ["--keychain", args.keychain]
        sign_cmd.append(app_dir)
        run(sign_cmd)

    if args.dmg:
        package_dmg(app_dir, out_dir, args.version, args.rid)


if __name__ == "__main__":
    main()
