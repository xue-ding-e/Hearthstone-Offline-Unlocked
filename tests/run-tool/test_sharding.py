"""Sharding tests for tests/run.py --shard K/N."""
import importlib.util
from pathlib import Path
import unittest


spec = importlib.util.spec_from_file_location('suite_runner_shard', Path(__file__).resolve().parents[1] / 'run.py')
suite_runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(suite_runner)


class ShardingTests(unittest.TestCase):
    def test_shards_partition_every_ci_suite_once(self):
        ci_suites = [suite for suite in suite_runner.SUITES if suite.tier == 'ci']
        expected = [suite.name for suite in ci_suites]
        for total in (1, 2, 4, 6):
            seen = []
            for index in range(1, total + 1):
                picked = suite_runner.select_shard(ci_suites, index, total)
                # Order within each shard matches SUITES order.
                positions = [expected.index(suite.name) for suite in picked]
                self.assertEqual(positions, sorted(positions))
                seen.extend(suite.name for suite in picked)
            self.assertEqual(len(seen), len(expected), f'shard count {total} duplicated or dropped suites')
            self.assertEqual(set(seen), set(expected), f'shard count {total} missed or invented suites')

    def test_four_shards_isolate_engine_proof(self):
        ci_suites = [suite for suite in suite_runner.SUITES if suite.tier == 'ci']
        shard1 = [suite.name for suite in suite_runner.select_shard(ci_suites, 1, 4)]
        self.assertEqual(shard1, ['engine-proof'])

    def test_invalid_shard_specs_refused(self):
        for bad in ('', '0/4', '5/4', '1/0', '1', 'a/b', '1/2/3', '-1/4', '²/4', '1/⁴', '1/' + '9' * 5000):
            with self.assertRaises(suite_runner.Usage, msg=bad):
                suite_runner.parse_shard(bad)

    def test_more_shards_than_suites_refused(self):
        ci_suites = [suite for suite in suite_runner.SUITES if suite.tier == 'ci']
        with self.assertRaises(suite_runner.Usage):
            suite_runner.select_shard(ci_suites, 1, len(ci_suites) + 1)

    def test_empty_and_huge_shard_flags_return_usage_exit_code(self):
        self.assertEqual(suite_runner.main(['--list', '--ci', '--shard=']), 2)
        self.assertEqual(suite_runner.main(['--list', '--ci', '--shard', '1/' + '9' * 5000]), 2)


if __name__ == '__main__':
    unittest.main()
