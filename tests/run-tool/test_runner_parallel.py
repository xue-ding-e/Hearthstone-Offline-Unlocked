"""Tests for build deduplication, parallel MSBuild prebuild and --jobs in tests/run.py."""
import importlib.util
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


spec = importlib.util.spec_from_file_location('suite_runner_parallel', Path(__file__).resolve().parents[1] / 'run.py')
suite_runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(suite_runner)


class RunnerParallelTests(unittest.TestCase):
    def test_invalid_jobs_refused(self):
        self.assertEqual(suite_runner.main(['--list', '--jobs', '0']), 2)
        self.assertEqual(suite_runner.main(['--list', '--jobs', '-2']), 2)

    def test_build_project_deduplicates_shared_csproj(self):
        with tempfile.TemporaryDirectory() as folder:
            runner = suite_runner.Runner('dotnet', folder, True, False)
            log = runner.logs / 'dedup.log'
            with patch.object(runner, 'step', return_value=True) as step:
                self.assertTrue(runner.build_project(log, 'tests/npc-world/NpcWorldTests.csproj', runner.shared()))
                self.assertTrue(runner.build_project(log, 'tests/npc-world/NpcWorldTests.csproj', runner.shared()))
            step.assert_called_once()

    def test_batch_projects_deduplicates_and_filters(self):
        with tempfile.TemporaryDirectory() as folder:
            runner = suite_runner.Runner('dotnet', folder, True, False)
            suites = [
                suite_runner.BY_NAME['npc-world'],
                suite_runner.BY_NAME['npc-world-distribution'],
                suite_runner.BY_NAME['goldens'],
                suite_runner.BY_NAME['fuzz'],
                suite_runner.BY_NAME['dormant'],
                suite_runner.BY_NAME['launcher'],
                suite_runner.BY_NAME['test-control'],
            ]
            projects = runner.batch_projects(suites)
            self.assertEqual(projects, [
                'tests/npc-world/NpcWorldTests.csproj',
                'sim/HsSim/HsSim.csproj',
            ])

    def test_batch_build_caches_on_success_and_falls_back_on_failure(self):
        with tempfile.TemporaryDirectory() as folder:
            suites = [suite_runner.BY_NAME['cards'], suite_runner.BY_NAME['recipes']]
            runner = suite_runner.Runner('dotnet', folder, True, False)
            with patch.object(runner, 'step', return_value=True) as step:
                ok, count, _ = runner.batch_build(suites)
                self.assertTrue(ok)
                self.assertEqual(count, 2)
                self.assertTrue((Path(folder) / 'batch-build.proj').is_file())
                # Subsequent per-suite builds hit the cache and do not invoke step again.
                self.assertTrue(runner.build_project(runner.logs / 'cards.log', suites[0].project, runner.shared()))
                self.assertTrue(runner.build_project(runner.logs / 'recipes.log', suites[1].project, runner.shared()))
            step.assert_called_once()

            runner_fail = suite_runner.Runner('dotnet', folder, True, False)
            with patch.object(runner_fail, 'step', return_value=False):
                ok, count, _ = runner_fail.batch_build(suites)
                self.assertFalse(ok)
                self.assertEqual(count, 2)
                self.assertEqual(runner_fail._built, {})


if __name__ == '__main__':
    unittest.main()
