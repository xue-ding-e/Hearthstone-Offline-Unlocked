"""Checks for stage.py and the build files it stages: unittest, no network, no dotnet. Run from the repository root:
    python3 -I installer/test_stage.py
A build from a clean checkout must need nothing outside it.
The SOLOSTONE_PLUGIN compile check and the build-macos.py checks use dotnet when it is on the PATH (or in ~/.dotnet)
and skip with a printed reason when it is not.
"""
import hashlib
import importlib.util
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import stage  # noqa: E402

PRODUCT = Path(__file__).resolve().parent.parent
LEGAL = ('NOTICE', 'LICENSE', 'LICENSE-ADDITIONAL-PERMISSION.md')


def dotnet_on_path():
    found = shutil.which('dotnet')
    if found:
        return Path(found)
    home_dotnet = Path.home() / '.dotnet' / 'dotnet'
    return home_dotnet if home_dotnet.is_file() else None


def load_build_macos():
    spec = importlib.util.spec_from_file_location('build_macos', PRODUCT / 'installer' / 'build-macos.py')
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def write_loader_list(folder, entries):
    """A loader-inputs list shaped like installer/loader-inputs.macos.json, with test hashes."""
    path = folder / 'loader-inputs.test.json'
    path.write_text(json.dumps({'schema': 1, 'files': entries}), encoding='utf-8')
    return path


VERSION = '0.6.0'
REVISION = 'abc'


def make_staged_payload(payload_dir, loader_entries):
    """A launcher-valid payload like build-macos.py writes: loader files, plugin files, payload.json,
    VERSION.txt, release.json."""
    files = {}
    for entry in loader_entries:
        item = payload_dir / entry['path']
        item.parent.mkdir(parents=True, exist_ok=True)
        item.write_bytes(entry['name'].encode('ascii'))
    for rel, content in (
            ('client.config', b'client config'),
            ('BepInEx/core/BepInEx.dll', b'bepinex'),
            ('BepInEx/core/BepInEx.Preloader.dll', b'preloader'),
            ('BepInEx/core/0Harmony.dll', b'harmony'),
            ('BepInEx/unstripped_corlib/mscorlib.dll', b'mscorlib'),
            ('BepInEx/plugins/SoloStone.Plugin.dll', b'plugin'),
            ('BepInEx/plugins/SabberStoneCore.dll', b'engine')):
        item = payload_dir / rel
        item.parent.mkdir(parents=True, exist_ok=True)
        item.write_bytes(content)
    for item in sorted(payload_dir.rglob('*')):
        if item.is_file():
            files[item.relative_to(payload_dir).as_posix()] = hashlib.sha256(item.read_bytes()).hexdigest()
    write_payload_json(payload_dir, files=files)
    (payload_dir / 'VERSION.txt').write_text(VERSION + '\n', encoding='utf-8')
    (payload_dir / 'release.json').write_text(
        json.dumps({'schema': 1, 'version': VERSION, 'saveSchema': 3, 'sourceRevision': REVISION}, indent=1) + '\n',
        encoding='ascii')


def write_payload_json(payload_dir, files, **fields):
    """payload.json as build-macos.py writes it, with per-test overrides."""
    data = {'schema': 1, 'bepInExVersion': '5.4.23.6', 'doorstopVersion': '4.6.0', 'sourceRevision': REVISION,
            'engineSha256': files['BepInEx/plugins/SabberStoneCore.dll'],
            'pluginSha256': files['BepInEx/plugins/SoloStone.Plugin.dll'],
            'files': files}
    data.update(fields)
    (payload_dir / 'payload.json').write_text(json.dumps(data), encoding='utf-8')


def rehash_payload_json(payload_dir):
    """Recompute payload.json's files map from disk (as a forger who fixes payload.json would)."""
    files = {}
    for item in sorted(payload_dir.rglob('*')):
        if item.is_file() and item.name not in ('payload.json', 'VERSION.txt', 'release.json'):
            files[item.relative_to(payload_dir).as_posix()] = hashlib.sha256(item.read_bytes()).hexdigest()
    data = json.loads((payload_dir / 'payload.json').read_text(encoding='utf-8'))
    data['files'] = files
    (payload_dir / 'payload.json').write_text(json.dumps(data), encoding='utf-8')


def git(folder, *args):
    environment = {'GIT_CONFIG_GLOBAL': '/dev/null', 'GIT_CONFIG_SYSTEM': '/dev/null', 'PATH': '/usr/bin:/bin:/usr/local/bin:/opt/homebrew/bin'}
    return subprocess.run(['git', '-C', str(folder), *args], capture_output=True, text=True, check=True, env=environment).stdout.strip()


def write_legal(folder):
    for name in LEGAL:
        (folder / name).write_text(name + ' text\n')
    (folder / 'LICENSES').mkdir()
    (folder / 'LICENSES' / 'AGPL-3.0-or-later.txt').write_text('agpl\n')


class Folders(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self.tmp.name).resolve()
        self.addCleanup(self.tmp.cleanup)

    def failing(self, call, *args):
        with self.assertRaises(SystemExit):
            with mock.patch('sys.stderr'):
                call(*args)


class OutputFolder(Folders):
    def test_checkout_is_the_git_toplevel_not_the_folder_above_the_product(self):
        """The product is the repository root; CHECKOUT = PRODUCT.parent made every folder beside it 'inside'."""
        git(self.dir, 'init', '-q')
        (self.dir / 'installer').mkdir()
        with mock.patch.object(stage, 'PRODUCT', self.dir):
            self.assertEqual(stage.git_toplevel(), self.dir)
        (self.dir / 'sub' / 'product').mkdir(parents=True)  # the product inside a larger work tree
        with mock.patch.object(stage, 'PRODUCT', self.dir / 'sub' / 'product'):
            self.assertEqual(stage.git_toplevel(), self.dir)
        with mock.patch.object(stage, 'PRODUCT', self.dir / 'not-git-xyz'), mock.patch('subprocess.run', side_effect=lambda *a, **k: subprocess.CompletedProcess(a, 128, '', '')):
            self.assertEqual(stage.git_toplevel(), self.dir / 'not-git-xyz')

    def test_output_beside_an_export_is_fine_and_inside_or_around_it_is_refused(self):
        export = self.dir / 'work' / 'solostone'
        export.mkdir(parents=True)
        with mock.patch.object(stage, 'CHECKOUT', export):
            self.assertEqual(stage.outside_checkout(self.dir / 'work' / 'stage'), self.dir / 'work' / 'stage')
            self.assertEqual(stage.outside_checkout(self.dir / 'elsewhere'), self.dir / 'elsewhere')
            self.failing(stage.outside_checkout, export)
            self.failing(stage.outside_checkout, export / 'installer' / 'out')   # inside the repository
            self.failing(stage.outside_checkout, self.dir / 'work')              # would contain it
            self.failing(stage.outside_checkout, self.dir)

    def test_dotnet_default_prefers_the_environment_then_the_path(self):
        source = (PRODUCT / 'installer' / 'stage.py').read_text(encoding='utf-8')
        self.assertIn("os.environ.get('DOTNET') or", source)
        self.assertIn("shutil.which('dotnet')", source)


class LegalFiles(Folders):
    def layout(self):
        product = self.dir / 'product'
        (product / 'installer').mkdir(parents=True)
        write_legal(product)
        return product

    def test_licence_files_come_from_the_repository_root(self):
        product = self.layout()
        with mock.patch.object(stage, 'PRODUCT', product):
            self.assertEqual(stage.legal_root(), product)

    def test_missing_licence_files_stop_the_stage(self):
        product = self.layout()
        (product / 'LICENSE').unlink()
        with mock.patch.object(stage, 'PRODUCT', product):
            self.failing(stage.legal_root)

    def test_stage_legal_copies_the_texts_and_writes_the_source_pointer(self):
        product = self.layout()
        out = self.dir / 'stage'
        out.mkdir()
        with mock.patch.object(stage, 'PRODUCT', product):
            stage.stage_legal(out, '0.1.0-beta.1', 'abc123', 'owner/name')
        legal = out / 'legal'
        for name in LEGAL:
            self.assertEqual((legal / name).read_text(), name + ' text\n')
        self.assertTrue((legal / 'LICENSES' / 'AGPL-3.0-or-later.txt').is_file())
        source = (legal / 'SOURCE.txt').read_text()
        self.assertIn('0.1.0-beta.1', source)
        self.assertIn('https://github.com/owner/name', source)
        self.assertIn('abc123', source)
        self.assertNotIn('@', source)
        self.assertNotIn('{{', source)

    def test_without_a_repository_the_source_pointer_says_so_plainly(self):
        text = stage.source_text('1.0.0', 'abc', '')
        self.assertIn('not set', text)
        self.assertNotIn('github.com', text)
        self.assertNotIn('@', text)

    def test_the_required_set_is_the_same_in_stage_py_build_ps1_and_the_launcher(self):
        """stage.py makes it, build.ps1 copies and checks it, UpdateEngine.cs (check-release) requires it. They must name the same files."""
        script = (PRODUCT / 'installer' / 'build.ps1').read_text(encoding='utf-8')
        engine = (PRODUCT / 'installer' / 'SoloStone.Launcher' / 'UpdateEngine.cs').read_text(encoding='utf-8')
        listed = re.search(r'\$licenceFiles=@\((.*?)\)', script).group(1)
        in_script = {item.strip("'").replace('\\', '/') for item in listed.split(',')}
        in_engine = set(re.findall(r'"([A-Za-z0-9./_-]+)"', re.search(r'LicenceFiles=\{(.*?)\};', engine, re.S).group(1)))
        self.assertEqual(in_script, in_engine)
        self.assertTrue({'NOTICE', 'LICENSE', 'LICENSE-ADDITIONAL-PERMISSION.md', 'SOURCE.txt'} <= in_engine)
        self.assertTrue(any(name.startswith('LICENSES/') for name in in_engine))
        base = PRODUCT
        for name in in_engine - {'SOURCE.txt'}:
            self.assertTrue((base / name).is_file(), f'{name} is required in the download but is not in {base}')


class NothingOutside(unittest.TestCase):
    """The build files must not reach for anything an export lacks or a plain SDK machine does not have."""

    def test_the_engine_build_runs_no_program(self):
        project = (PRODUCT / 'engine' / 'SabberStoneCore' / 'SabberStoneCore.csproj').read_text(encoding='utf-8')
        self.assertNotIn('<Exec', project)
        self.assertNotIn('python3 -c', project)
        self.assertIn('RoslynCodeTaskFactory', project)

    def test_the_sdk_is_pinned(self):
        pin = (PRODUCT / 'global.json').read_text(encoding='utf-8')
        self.assertRegex(pin, r'"version":\s*"10\.0\.\d+"')
        self.assertIn('"rollForward": "disable"', pin)

    def test_stage_and_build_files_do_not_climb_out_of_the_product_folder(self):
        for name in ('installer/stage.py', 'installer/build.ps1', 'installer/test-all.sh'):
            text = (PRODUCT / name).read_text(encoding='utf-8')
            self.assertNotIn('PRODUCT.parent', text, name)
            self.assertNotIn('hearthstone-native-ui-prototype', text, name)
            self.assertNotIn('python3 -c', text, name)
            self.assertNotIn('hs-prototype-tools', text, name)
            self.assertNotIn('/usr/bin/python3', text, name)

    def test_the_plugin_builds_the_engine_from_source_by_default(self):
        project = (PRODUCT / 'plugin' / 'OfflineProbe.csproj').read_text(encoding='utf-8')
        self.assertRegex(project, r"<EngineSource Condition=\"'\$\(EngineSource\)' == '' and '\$\(StandardProof\)' != 'true' and '\$\(SabberStoneCorePath\)' == ''\">true</EngineSource>")
        # The public tree only (tracked, or new and not ignored): a maintainer's ignored private/ checkout has projects
        # that do name the vendor DLL. An export without .git falls back to walking the folder.
        try:
            names = git(PRODUCT, 'ls-files', '--cached', '--others', '--exclude-standard', '--', '*.csproj').splitlines()
        except (OSError, subprocess.CalledProcessError):
            names = [str(p.relative_to(PRODUCT)) for p in PRODUCT.rglob('*.csproj')
                     if not {'bin', 'obj', 'out', 'private'} & set(p.relative_to(PRODUCT).parts)]
        projects = [PRODUCT / name for name in names if (PRODUCT / name).is_file()]
        self.assertIn(PRODUCT / 'plugin' / 'OfflineProbe.csproj', projects)
        for csproj in projects:
            self.assertNotIn('vendor/SabberStoneCore.dll', csproj.read_text(encoding='utf-8'), str(csproj))


    def test_release_builds_carry_no_build_machine_path(self):
        # 2026-11-09: a real 0.1.0 build carried /Users/<owner>/... (the PDB path) in SoloStone.exe and the plugin.
        flags = stage.no_machine_paths()
        self.assertIn('-p:DebugType=none', flags)
        self.assertIn('-p:PathMap=%s=/_/' % PRODUCT.resolve(), flags)
        calls = []
        with mock.patch.object(stage, 'run', side_effect=lambda command, **kw: calls.append(command) or ''), \
                mock.patch.object(stage, 'fail', side_effect=AssertionError):
            try:
                stage.build_plugin('dotnet', Path(tempfile.mkdtemp()), Path(tempfile.mkdtemp()))
            except AssertionError:
                pass  # no plugin file comes out of a mocked build
        self.assertTrue(set(flags) <= set(calls[0]), calls[0])


class PluginCompilesForTheGame(unittest.TestCase):
    """Core.cs and RuntimeProtection.cs are compiled into every installer plugin (SOLOSTONE_PLUGIN, OfflineProbe.csproj)
    on Unity's Mono. CI must catch a compile break without needing the game's references."""

    def project_source(self, launcher, extra_compile=''):
        return f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <DefineConstants>$(DefineConstants);SOLOSTONE_PLUGIN</DefineConstants>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{launcher / 'Core.cs'}" />
    <Compile Include="{launcher / 'RuntimeProtection.cs'}" />
{extra_compile}  </ItemGroup>
</Project>
"""

    def build(self, project):
        dotnet = dotnet_on_path()
        result = subprocess.run([str(dotnet), 'build', 'test.csproj', '-v', 'q', '-nologo'],
                                cwd=str(project), capture_output=True, text=True, timeout=300)
        output = result.stdout + result.stderr
        errors = sorted(set(re.findall(r'error \w+: .*', output)))
        return result.returncode, errors

    def test_core_compiles_with_the_plugin_defines(self):
        """net10.0 matches the pinned SDK (global.json) and needs no targeting packs or NuGet restore."""
        dotnet = dotnet_on_path()
        if not dotnet:
            self.skipTest('dotnet not found')
        launcher = PRODUCT / 'installer' / 'SoloStone.Launcher'
        with tempfile.TemporaryDirectory() as tmp:
            project = Path(tmp) / 'plugin-compile-test'
            project.mkdir()
            # Core.cs under SOLOSTONE_PLUGIN delegates container path checks to plugin/InstallerRuntime.cs.
            stub = project / 'installer_runtime_stub.cs'
            stub.write_text('internal static class InstallerRuntime { internal static bool SandboxPath(string path, bool exact = false) => false; }\n',
                            encoding='utf-8')
            (project / 'test.csproj').write_text(
                self.project_source(launcher, f'    <Compile Include="{stub}" />\n'), encoding='utf-8')
            code, errors = self.build(project)
            self.assertEqual(code, 0, f'SOLOSTONE_PLUGIN compile failed:\n{chr(10).join(errors[:10])}')
            self.assertEqual(errors, [], 'SOLOSTONE_PLUGIN build must be warning-free of errors')

    def test_core_compile_catches_a_missing_emit_default_value_member(self):
        """The stub DataMemberAttribute carries EmitDefaultValue; removing it must break the build, not pass silently."""
        dotnet = dotnet_on_path()
        if not dotnet:
            self.skipTest('dotnet not found')
        launcher = PRODUCT / 'installer' / 'SoloStone.Launcher'
        with tempfile.TemporaryDirectory() as tmp:
            project = Path(tmp) / 'plugin-compile-negative-test'
            project.mkdir()
            core = project / 'Core.cs'
            core.write_text((launcher / 'Core.cs').read_text(encoding='utf-8')
                            .replace('public bool EmitDefaultValue; ', '')
                            .replace('public bool EmitDefaultValue;', ''), encoding='utf-8')
            (project / 'use.cs').write_text("""namespace SoloStone.Launcher {
  internal static class UseEmitDefault {
    internal static bool Use() { DataMemberAttribute a = null; return a != null && a.EmitDefaultValue; }
  }
}
""", encoding='utf-8')
            source = f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <DefineConstants>$(DefineConstants);SOLOSTONE_PLUGIN</DefineConstants>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{core}" />
    <Compile Include="{project / 'use.cs'}" />
  </ItemGroup>
</Project>
"""
            (project / 'test.csproj').write_text(source, encoding='utf-8')
            code, errors = self.build(project)
            self.assertNotEqual(code, 0, 'a Core.cs without EmitDefaultValue on DataMemberAttribute must not compile')
            self.assertTrue(any('EmitDefaultValue' in error for error in errors), errors[:10])


class BuildMacos(unittest.TestCase):
    """Release safeguards in installer/build-macos.py."""

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self.tmp.name).resolve()
        self.addCleanup(self.tmp.cleanup)
        self.build_macos = load_build_macos()

    def loader_list(self, entries=None):
        entries = entries or [{'path': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        return write_loader_list(self.dir, entries)

    def test_plugin_and_launcher_builds_carry_no_machine_paths(self):
        """Release builds must pass stage.no_machine_paths() to both dotnet calls (no build-machine paths in the binaries)."""
        source = (PRODUCT / 'installer' / 'build-macos.py').read_text(encoding='utf-8')
        self.assertEqual(source.count('*stage.no_machine_paths()'), 2, 'both the plugin build and the launcher publish need it')

    def test_the_normal_build_path_verifies_the_payload_before_signing(self):
        """The normal build path runs verify_staged_payload(payload_dir) after writing the manifest files, before codesign."""
        source = (PRODUCT / 'installer' / 'build-macos.py').read_text(encoding='utf-8')
        normal = source[source.index('\n    else:', source.index('def main()')):]
        self.assertIn('verify_staged_payload(payload_dir)', normal)
        self.assertLess(normal.index('verify_staged_payload(payload_dir)'), normal.index('codesign'))

    def test_staged_app_with_valid_payload_loader_and_release_passes(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            self.build_macos.verify_staged_payload(payload)

    def test_staged_app_with_a_tampered_payload_file_is_refused(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        (payload / 'BepInEx' / 'plugins' / 'SoloStone.Plugin.dll').write_bytes(b'plugin tampered')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'SoloStone.Plugin.dll'):
                self.build_macos.verify_staged_payload(payload)

    def test_staged_app_with_a_tampered_loader_file_is_refused_even_when_payload_json_is_forged(self):
        """payload.json's hash for the loader file is updated to match the tampered bytes; the independent
        loader-inputs pin must still catch it."""
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        (payload / 'libdoorstop.dylib').write_bytes(b'libdoorstop.dylib tampered')
        rehash_payload_json(payload)
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'libdoorstop.dylib'):
                self.build_macos.verify_staged_payload(payload)

    def test_staged_app_without_engine_sha256_or_without_the_pinned_loader_entry_is_refused(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        data = json.loads((payload / 'payload.json').read_text(encoding='utf-8'))
        del data['engineSha256']
        (payload / 'payload.json').write_text(json.dumps(data), encoding='utf-8')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'engineSha256'):
                self.build_macos.verify_staged_payload(payload)
        data['engineSha256'] = data['files']['BepInEx/plugins/SabberStoneCore.dll']
        (payload / 'payload.json').write_text(json.dumps(data), encoding='utf-8')
        # The loader file stays on disk, but payload.json no longer lists it; the pinned-loader check must refuse.
        del data['files']['libdoorstop.dylib']
        (payload / 'payload.json').write_text(json.dumps(data), encoding='utf-8')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'libdoorstop.dylib'):
                self.build_macos.verify_staged_payload(payload)

    def test_staged_app_without_client_config_or_doorstop_version_is_refused(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        (payload / 'client.config').unlink()
        rehash_payload_json(payload)
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'client.config'):
                self.build_macos.verify_staged_payload(payload)
        data = json.loads((payload / 'payload.json').read_text(encoding='utf-8'))
        del data['doorstopVersion']
        (payload / 'payload.json').write_text(json.dumps(data), encoding='utf-8')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'doorstopVersion'):
                self.build_macos.verify_staged_payload(payload)

    def test_staged_app_with_bad_versions_or_mismatched_metadata_is_refused(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        for bad_version in ('0.6', 'not.a.version', '0.6.0-'):
            (payload / 'release.json').write_text(json.dumps(
                {'schema': 1, 'version': bad_version, 'saveSchema': 3, 'sourceRevision': REVISION}), encoding='ascii')
            with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
                with self.assertRaisesRegex(RuntimeError, 'SemVer'):
                    self.build_macos.verify_staged_payload(payload)
        (payload / 'release.json').write_text(json.dumps(
            {'schema': 1, 'version': '0.6.1', 'saveSchema': 3, 'sourceRevision': REVISION}), encoding='ascii')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'VERSION.txt'):
                self.build_macos.verify_staged_payload(payload)
        (payload / 'release.json').write_text(json.dumps(
            {'schema': 1, 'version': VERSION, 'saveSchema': 3, 'sourceRevision': 'def456'}), encoding='ascii')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'sourceRevision'):
                self.build_macos.verify_staged_payload(payload)
        (payload / 'release.json').write_text(json.dumps(
            {'schema': 1, 'version': VERSION, 'saveSchema': 3, 'sourceRevision': REVISION}), encoding='ascii')
        data = json.loads((payload / 'payload.json').read_text(encoding='utf-8'))
        data['sourceRevision'] = 'def456'
        (payload / 'payload.json').write_text(json.dumps(data), encoding='utf-8')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'sourceRevision'):
                self.build_macos.verify_staged_payload(payload)

    def test_verify_release_json_rejects_bad_semver_and_boolean_schema(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        (payload / 'VERSION.txt').write_text(VERSION + '\n', encoding='utf-8')
        for bad in ('01.2.3', '1.02.3', '1.2.03', '1000000.0.0', '2147483647.0.0', '0.1000000.0', '0.0.1000000', '1.2.3-' + 'a' * 60, '1.2.3 ', ' 1.2.3'):
            (payload / 'release.json').write_text(json.dumps(
                {'schema': 1, 'version': bad, 'saveSchema': 3, 'sourceRevision': REVISION}), encoding='ascii')
            with self.assertRaisesRegex(RuntimeError, 'SemVer'):
                self.build_macos.verify_release_json(payload)
        for schema in (True, False):
            (payload / 'release.json').write_text(json.dumps(
                {'schema': schema, 'version': VERSION, 'saveSchema': 3, 'sourceRevision': REVISION}), encoding='ascii')
            with self.assertRaisesRegex(RuntimeError, 'schema'):
                self.build_macos.verify_release_json(payload)
        for good in ('1.2.3', '999999.999999.999999', '0.6.0-beta.1', '10.20.30-rc.2'):
            (payload / 'release.json').write_text(json.dumps(
                {'schema': 1, 'version': good, 'saveSchema': 3, 'sourceRevision': REVISION}), encoding='ascii')
            (payload / 'VERSION.txt').write_text(good + '\n', encoding='utf-8')
            self.build_macos.verify_release_json(payload)

    def test_staged_payload_rejects_a_boolean_schema(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        data = json.loads((payload / 'payload.json').read_text(encoding='utf-8'))
        data['schema'] = True
        (payload / 'payload.json').write_text(json.dumps(data), encoding='utf-8')
        with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
            with self.assertRaisesRegex(RuntimeError, 'schema'):
                self.build_macos.verify_staged_payload(payload)

    def test_verify_release_json_checks_the_revision_against_the_payload(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        (payload / 'release.json').write_text(json.dumps(
            {'schema': 1, 'version': VERSION, 'saveSchema': 3, 'sourceRevision': REVISION}), encoding='ascii')
        (payload / 'VERSION.txt').write_text(VERSION + '\n', encoding='utf-8')
        self.build_macos.verify_release_json(payload, expected_revision=REVISION)
        with self.assertRaisesRegex(RuntimeError, 'sourceRevision'):
            self.build_macos.verify_release_json(payload, expected_revision='def456')

    def test_staged_app_with_bad_release_json_is_refused(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        for bad in ({'schema': 2, 'version': '0.6.0', 'saveSchema': 3, 'sourceRevision': 'abc'},
                    {'schema': 1, 'saveSchema': 3, 'sourceRevision': 'abc'},
                    {'schema': 1, 'version': '0.6.0', 'saveSchema': 0, 'sourceRevision': 'abc'},
                    {'schema': 1, 'version': '0.6.0', 'saveSchema': 3, 'sourceRevision': ''}):
            (payload / 'release.json').write_text(json.dumps(bad), encoding='ascii')
            with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
                with self.assertRaises(RuntimeError):
                    self.build_macos.verify_staged_payload(payload)

    def test_client_reference_check_refuses_an_empty_or_unrecognized_folder(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        (payload / 'SoloStone.Plugin.dll').write_bytes(b'plugin data, not client data')
        for empty in (self.dir / 'empty', self.dir / 'notclient', self.dir / 'broken.app'):
            empty.mkdir()
            if empty.name == 'notclient':
                (empty / 'readme.txt').write_text('nothing to see here\n')
            if empty.name == 'broken.app':
                (empty / 'Contents' / 'MacOS').mkdir(parents=True)
            with self.assertRaises(RuntimeError):
                self.build_macos.check_no_client_files(payload, empty)

    def client_folder(self, name='client', client_bytes=b'unity data'):
        """The real macOS Hearthstone layout: Data/OSX sits beside Hearthstone.app, not inside it."""
        client = self.dir / name
        contents = client / 'Hearthstone.app' / 'Contents'
        for sub in ('MacOS', 'Frameworks', 'Resources/Data/Managed'):
            (contents / sub).mkdir(parents=True, exist_ok=True)
        (contents / 'MacOS' / 'Hearthstone').write_bytes(b'mach-o')
        (contents / 'Frameworks' / 'UnityPlayer.dylib').write_bytes(b'unity player')
        (contents / 'Resources' / 'Data' / 'Managed' / 'Assembly-CSharp.dll').write_bytes(b'assembly-csharp')
        (contents / 'Resources' / 'Data' / 'Managed' / 'blizzard.bgsclient.dll').write_bytes(b'bgs client')
        data = client / 'Data' / 'OSX'
        data.mkdir(parents=True, exist_ok=True)
        (data / 'dbf.unity3d').write_bytes(client_bytes)
        (data / 'asset_manifest.unity3d').write_bytes(client_bytes + b' manifest')
        (data / 'sharedscripts.unity3d').write_bytes(client_bytes)
        return client

    def test_client_reference_check_passes_on_a_client_shaped_folder(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        (payload / 'SoloStone.Plugin.dll').write_bytes(b'plugin data, not client data')
        client = self.client_folder()
        # Same byte size as a client file but different content must pass (guards the hash-compare branch).
        (payload / 'same-size.unity3d').write_bytes(b'unity datz')
        self.build_macos.check_no_client_files(payload, client)
        # Passing the .app bundle directly also works (it resolves to the parent client root).
        self.build_macos.check_no_client_files(payload, client / 'Hearthstone.app')

    def test_client_reference_check_refuses_symlinks_and_fake_game_data(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        (payload / 'SoloStone.Plugin.dll').write_bytes(b'plugin data, not client data')
        # A symlinked Data/OSX (e.g. pointing at data the recursive scan must not skip).
        client = self.client_folder('client-symlink-data')
        real = self.dir / 'elsewhere-data'
        real.mkdir()
        (client / 'Data' / 'OSX').rename(real / 'OSX')
        (client / 'Data' / 'OSX').symlink_to(real / 'OSX')
        with self.assertRaisesRegex(RuntimeError, 'Data/OSX'):
            self.build_macos.check_no_client_files(payload, client)
        # A folder merely named *.unity3d is not game data.
        client = self.client_folder('client-fake-dbf')
        dbf = client / 'Data' / 'OSX' / 'dbf.unity3d'
        dbf.unlink()
        dbf.mkdir()
        with self.assertRaisesRegex(RuntimeError, 'dbf.unity3d'):
            self.build_macos.check_no_client_files(payload, client)
        # A bundle without the managed assemblies is not a real client.
        client = self.client_folder('client-no-assembly')
        (client / 'Hearthstone.app' / 'Contents' / 'Resources' / 'Data' / 'Managed' / 'Assembly-CSharp.dll').unlink()
        with self.assertRaisesRegex(RuntimeError, 'Assembly-CSharp.dll'):
            self.build_macos.check_no_client_files(payload, client)
        # A symlinked Hearthstone.app is refused too.
        client = self.client_folder('client-symlink-app')
        target = self.dir / 'other.app'
        client.joinpath('Hearthstone.app').rename(target)
        client.joinpath('Hearthstone.app').symlink_to(target)
        with self.assertRaisesRegex(RuntimeError, 'must not be a symlink'):
            self.build_macos.check_no_client_files(payload, client)

    def test_client_reference_check_refuses_a_symlinked_client_reference_path(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        (payload / 'SoloStone.Plugin.dll').write_bytes(b'plugin data, not client data')
        client = self.client_folder('client-real')
        link = self.dir / 'client-link'
        link.symlink_to(client)
        with self.assertRaisesRegex(RuntimeError, 'symlink'):
            self.build_macos.check_no_client_files(payload, link)
        # The build must not resolve the reference before checking it either.
        source = (PRODUCT / 'installer' / 'build-macos.py').read_text(encoding='utf-8')
        self.assertNotIn('Path(args.client_reference).resolve()', source)

    def test_client_reference_check_propagates_walk_errors(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        (payload / 'SoloStone.Plugin.dll').write_bytes(b'plugin data, not client data')
        client = self.client_folder('client-error')
        real_walk = self.build_macos.os.walk

        def walk_with_error(top, **kwargs):
            onerror = kwargs.get('onerror')
            yield from real_walk(top, **{k: v for k, v in kwargs.items() if k != 'onerror'})
            if onerror:
                onerror(OSError(13, 'Permission denied', str(top)))

        with mock.patch.object(self.build_macos.os, 'walk', walk_with_error):
            with self.assertRaisesRegex(OSError, 'Permission denied'):
                self.build_macos.check_no_client_files(payload, client)

    def test_client_reference_check_refuses_a_matching_hash(self):
        payload = self.dir / 'payload'
        payload.mkdir()
        client = self.client_folder()
        (payload / 'leaked.unity3d').write_bytes(b'unity data')  # identical content to a client file
        with self.assertRaisesRegex(RuntimeError, 'REFUSED'):
            self.build_macos.check_no_client_files(payload, client)

    def test_release_json_rejects_a_boolean_save_schema(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        for bad in (True, False):
            (payload / 'release.json').write_text(json.dumps(
                {'schema': 1, 'version': '0.6.0', 'saveSchema': bad, 'sourceRevision': 'abc'}), encoding='ascii')
            with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
                with self.assertRaises(RuntimeError):
                    self.build_macos.verify_staged_payload(payload)

    def test_staged_payload_rejects_path_traversal_and_absolute_keys(self):
        entries = [{'path': 'libdoorstop.dylib', 'name': 'libdoorstop.dylib', 'sha256': hashlib.sha256(b'libdoorstop.dylib').hexdigest()}]
        loader = self.loader_list(entries)
        payload = self.dir / 'payload'
        make_staged_payload(payload, entries)
        files = json.loads((payload / 'payload.json').read_text(encoding='utf-8'))['files']
        outside = self.dir / 'outside.txt'
        outside.write_bytes(b'secret')
        # The absolute key points at a real file inside the payload with its real SHA-256, so only path validation can refuse it.
        real = payload / 'BepInEx' / 'plugins' / 'SoloStone.Plugin.dll'
        keys = ('../outside.txt', str(real))
        for rel in keys:
            files[rel] = hashlib.sha256((outside if rel.startswith('..') else real).read_bytes()).hexdigest()
            write_payload_json(payload, files=files)
            with mock.patch.object(self.build_macos, 'MAC_LOADER_LIST', loader):
                with self.assertRaisesRegex(RuntimeError, 'unsafe'):
                    self.build_macos.verify_staged_payload(payload)
            del files[rel]

    def test_validate_release_args_enforces_semver_keys_seq_floor_and_outside_out(self):
        import base64
        root_key = base64.b64encode(b'Ed' + b'\x01' * 8 + b'\x11' * 32).decode('ascii')
        sign_key = base64.b64encode(b'Ed' + b'\x02' * 8 + b'\x22' * 32).decode('ascii')
        same_id_key = base64.b64encode(b'Ed' + b'\x01' * 8 + b'\x33' * 32).decode('ascii')
        bad_prefix_key = 'RW' + 'A' * 54  # decodes to E\x60, not Ed

        def make_args(**overrides):
            values = dict(
                version='0.7.0',
                repo='KeyStarr/SoloStone',
                root_key=root_key,
                signing_key=sign_key,
                seq_floor=2,
                out=str(self.dir / 'out'),
                staged_app=None,
                skip_launcher_build=False,
            )
            values.update(overrides)
            return type('Args', (), values)()

        self.assertEqual(self.build_macos.validate_release_args(make_args()), (self.dir / 'out').resolve())
        self.assertEqual(self.build_macos.validate_release_args(make_args(repo='', root_key='', signing_key='', seq_floor=0)),
                         (self.dir / 'out').resolve())

        for label, bad in (
            ('SemVer', make_args(version='0.7')),
            ('--root-key', make_args(root_key='not-a-key')),
            ("prefix 'Ed'", make_args(root_key=bad_prefix_key)),
            ('--signing-key', make_args(signing_key='not-a-key')),
            ('differ', make_args(signing_key=root_key)),
            ('distinct minisign key IDs', make_args(signing_key=same_id_key)),
            ('need each other', make_args(signing_key='')),
            ('--repo', make_args(repo='')),
            ('--repo', make_args(repo='owner/repo..name')),
            ('--repo', make_args(repo='not-a-repo')),
            ('--seq-floor', make_args(seq_floor=-1)),
            ('--staged-app', make_args(staged_app='/tmp/staged.app')),
            ('--skip-launcher-build', make_args(skip_launcher_build=True)),
            ('outside the checkout', make_args(out=str(PRODUCT / 'tmp-out'))),
        ):
            with self.assertRaisesRegex(RuntimeError, label):
                self.build_macos.validate_release_args(bad)

    def test_plugin_and_launcher_commands_keep_artifacts_outside_checkout_and_pass_update_keys(self):
        import base64
        root_key = base64.b64encode(b'Ed' + b'\x01' * 8 + b'\x11' * 32).decode('ascii')
        sign_key = base64.b64encode(b'Ed' + b'\x02' * 8 + b'\x22' * 32).decode('ascii')
        plugin_cmd = [str(part) for part in self.build_macos.plugin_build_command('dotnet', self.dir / 'refs', self.dir / '.plugin-build')]
        self.assertIn('--artifacts-path', plugin_cmd)
        self.assertIn(str(self.dir / '.plugin-build'), plugin_cmd)
        self.assertIn('-p:MacClient=true', plugin_cmd)

        launcher_cmd = [str(part) for part in self.build_macos.launcher_publish_command(
            'dotnet', 'osx-arm64', self.dir, root_key, sign_key, 'KeyStarr/SoloStone', 2)]
        self.assertIn('--artifacts-path', launcher_cmd)
        self.assertIn(str(self.dir / '.launcher-build'), launcher_cmd)
        self.assertIn(f'-p:SoloStoneRootKey={root_key}', launcher_cmd)
        self.assertIn(f'-p:SoloStoneSigningKey={sign_key}', launcher_cmd)
        self.assertIn('-p:SoloStoneRepo=KeyStarr/SoloStone', launcher_cmd)
        self.assertIn('-p:SoloStoneSeqFloor=2', launcher_cmd)


if __name__ == '__main__':
    unittest.main()
