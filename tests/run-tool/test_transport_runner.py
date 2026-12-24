import importlib.util
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch


spec = importlib.util.spec_from_file_location('suite_runner', Path(__file__).resolve().parents[1] / 'run.py')
suite_runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(suite_runner)


class TransportRunnerTests(unittest.TestCase):
    def test_delegates_the_strict_suite_and_propagates_failure(self):
        with tempfile.TemporaryDirectory() as folder:
            prefix = Mock(return_value=['python', 'transport-wrapper.py', '--'])
            runner = suite_runner.Runner('dotnet', folder, True, False, strict_transport=prefix)
            log = runner.logs / 'transport.log'
            with patch.object(runner, 'step', return_value=False) as step:
                self.assertFalse(runner.run_dotnet(suite_runner.BY_NAME['transport-invariants'], log))
            prefix.assert_called_once_with('dotnet')
            step.assert_called_once_with(log, ['python', 'transport-wrapper.py', '--', '--strict'],
                                         'run', env=os.environ)

    def test_declined_delegation_runs_the_standalone_assembly(self):
        with tempfile.TemporaryDirectory() as folder, patch.object(suite_runner, 'ROOT', Path(folder)):
            runner = suite_runner.Runner('dotnet', folder, False, False, strict_transport=lambda _: None)
            suite = suite_runner.BY_NAME['transport-invariants']
            artifacts = runner.artifacts / suite.artifacts if suite.artifacts else runner.shared()
            assembly = artifacts / 'bin' / suite.assembly / 'release' / (suite.assembly + '.dll')
            assembly.parent.mkdir(parents=True)
            assembly.touch()
            log = runner.logs / 'transport.log'

            def run(log_path, command, label, *, pass_fds=()):
                self.assertEqual((log_path, command, label), (log, ['dotnet', assembly, '--strict'], 'run'))
                if os.name != 'nt':
                    self.assertEqual(len(pass_fds), 1)
                    self.assertTrue(os.path.samestat(os.fstat(pass_fds[0]),
                        (Path(folder) / 'sim/.build/transport/run.lock').stat()))
                return True

            with patch.object(runner, 'step', side_effect=run):
                self.assertTrue(runner.run_dotnet(suite, log))
