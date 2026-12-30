import json
from pathlib import Path
import tempfile
import threading
import unittest
from unittest.mock import patch
from types import SimpleNamespace

from Tools import harness
from Tools import parallel_checks as parallel


class ParallelChecksTests(unittest.TestCase):
    def plan(self, gates, edit=True, build=False, pool=("ci2", "ci3")):
        selected = dict(gates=gates, editMode=edit, editModeFilter="A.B;A.C" if edit else None,
                        playerBuild=build, playerChecks=[])
        selected["parallelJobs"] = parallel.partition(selected, "main", pool, {"visual": ["Visual"]})
        return selected

    def test_network_and_build_keep_primary_and_local_visual_is_not_named_set(self):
        plan = self.plan(["Visual", "NetEcsPlayer", "EcsCues", "NetEcsRaid"], build=True)
        main, edit, local = plan["parallelJobs"]
        self.assertEqual(main["gates"], ["NetEcsPlayer", "NetEcsRaid"])
        self.assertTrue(main["playerBuild"])
        self.assertEqual(edit["editModeFilter"], "A.B;A.C")
        self.assertEqual(local["gates"], ["Visual", "EcsCues"])
        self.assertFalse(any(j["playerBuild"] for j in (edit, local)))
        self.assertEqual(self.plan(["visual"], edit=False)["parallelJobs"][0]["mirror"], "main")

    def test_partitions_cover_every_operation_once_even_without_extra_mirrors(self):
        for size in (0, 1, 2):
            for edit in (True, False):
                for gates in ([], ["NetEcsFloor"], ["Visual"], ["Local" + str(i) for i in range(13)]):
                    jobs = self.plan(gates, edit, pool=("ci2", "ci3")[:size])["parallelJobs"]
                    self.assertEqual(len(jobs), len({j["mirror"] for j in jobs}))
                    self.assertEqual([g for j in jobs for g in j["gates"]], gates)
                    self.assertEqual(sum(j["editMode"] for j in jobs), int(edit))

    def test_review_and_disabled_mirrors_excluded(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            self.assertEqual(parallel.ready_tests(root), [])
            config = root / "Logs/local-testing/mirror-pool.json"
            config.parent.mkdir(parents=True)
            config.write_text(json.dumps([{"path":"ci2"}, {"path":"review","purpose":"review"},
                                          {"path":"ci3","ready":False}]))
            self.assertEqual(parallel.ready_tests(root), ["ci2"])

    def test_concurrent_runs_keep_evidence_and_propagate_failure(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            evidence = root / "plan.json"
            selected = self.plan(["Visual"])
            barrier = threading.Barrier(2)

            def fake(command, **kwargs):
                mirror = command[command.index("-Mirror") + 1]
                selection = command[command.index("-SelectionPlan") + 1]
                self.assertIn("-NoBuildCache", command)
                self.assertIn("Hidden", command)
                barrier.wait(timeout=3)
                if mirror == "ci3":
                    return SimpleNamespace(returncode=1)
                stamp = "20261230-112233-000"
                out = root / "Logs/runs" / stamp
                out.mkdir(parents=True)
                (out / "run.json").write_text(json.dumps(dict(stamp=stamp, mirror=mirror, passed=True,
                                                              selectionPlan=selection)))
                kwargs["stdout"].write(f"Evidence: {out}\r\n".encode())
                return SimpleNamespace(returncode=0)

            with patch.object(parallel.subprocess, "run", fake), patch("builtins.print"):
                result = parallel.execute(root, selected, evidence, True, harness.runner_command)
            data = json.loads((root / "plan/summary.json").read_text())
            self.assertNotEqual(result, 0)
            self.assertEqual([j["passed"] for j in data["jobs"]], [True, False])
