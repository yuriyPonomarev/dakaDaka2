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

    def test_network_reserves_primary_while_build_and_local_work_share_extras(self):
        plan = self.plan(["Visual", "NetEcsPlayer", "EcsCues", "NetEcsRaid"], build=True)
        main, build, local = plan["parallelJobs"]
        self.assertEqual(main["gates"], ["NetEcsPlayer", "NetEcsRaid"])
        self.assertEqual(main["mirror"], "main")
        self.assertFalse(main["playerBuild"])
        self.assertTrue(build["playerBuild"])
        self.assertFalse(build["editMode"] or build["gates"])
        for job in (build, local):
            self.assertNotIn("mirror", job)
            self.assertEqual(job["purpose"], "additional")
        self.assertEqual(build["eligibleMirrors"], ["ci3", "ci2"])
        self.assertEqual(local["eligibleMirrors"], ["ci2", "ci3"])
        self.assertEqual(local["editModeFilter"], "A.B;A.C")
        self.assertEqual(local["gates"], ["Visual", "EcsCues"])
        self.assertFalse(local["playerBuild"])
        self.assertEqual(self.plan(["visual"], edit=False)["parallelJobs"][0]["mirror"], "main")

    def test_build_routing_with_zero_one_and_two_extra_editors(self):
        for size in (0, 1, 2):
            pool = ("ci2", "ci3")[:size]
            for network in (False, True):
                for edit in (False, True):
                    for local in ([], ["Local"]):
                        gates = (["NetEcsPlayer"] if network else []) + local
                        jobs = self.plan(gates, edit, build=True, pool=pool)["parallelJobs"]
                        self.assertLessEqual(len(jobs), size + 1)
                        self.assertCountEqual([g for j in jobs for g in j["gates"]], gates)
                        self.assertEqual(sum(j["editMode"] for j in jobs), int(edit))
                        self.assertEqual(sum(j["playerBuild"] for j in jobs), 1)
                        build = next(j for j in jobs if j["playerBuild"])
                        if network and not size:
                            self.assertEqual(build["mirror"], "main")
                        else:
                            self.assertEqual(build["eligibleMirrors"], list(reversed(pool)) or ["main"])
                            self.assertEqual(build["purpose"], "additional" if size else "tests")
                            self.assertNotIn("NetEcsPlayer", build["gates"])
                        if network:
                            self.assertEqual(jobs[0]["mirror"], "main")

    def test_partitions_cover_every_operation_once_even_without_extra_mirrors(self):
        for size in (0, 1, 2):
            for edit in (True, False):
                for gates in ([], ["NetEcsFloor"], ["Visual"], ["Local" + str(i) for i in range(13)]):
                    jobs = self.plan(gates, edit, pool=("ci2", "ci3")[:size])["parallelJobs"]
                    self.assertLessEqual(len(jobs), 1 + size)
                    for job in jobs:
                        if "NetEcsFloor" in job["gates"]:
                            self.assertEqual(job["mirror"], "main")
                        else:
                            self.assertEqual(job["eligibleMirrors"], list(("ci2", "ci3")[:size]) +
                                             ([] if "NetEcsFloor" in gates else ["main"]))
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
                self.assertNotIn("-Mirror", command)
                self.assertEqual(command[command.index("-Purpose") + 1], "tests")
                selection = command[command.index("-SelectionPlan") + 1]
                mirror = "ci3" if Path(selection).stem == "0" else "ci2"
                self.assertIn("-NoBuildCache", command)
                self.assertIn("Hidden", command)
                barrier.wait(timeout=3)
                if mirror == "ci2":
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
            self.assertEqual(data["jobs"][0]["mirror"], "ci3")

    def test_parallel_build_must_publish_a_player_and_excludes_primary(self):
        for published in (True, False):
            with self.subTest(published=published), tempfile.TemporaryDirectory() as tmp:
                root = Path(tmp)
                selected = self.plan(["NetEcsPlayer"], edit=False, build=True)
                exe = root / "Builds/Playable/test/EmberdelveNet.exe"

                def fake(command, **kwargs):
                    selection = command[command.index("-SelectionPlan") + 1]
                    is_build = "-Build" in command
                    if is_build:
                        self.assertIn("-SkipGates", command)
                        self.assertEqual(command[command.index("-Purpose") + 1], "additional")
                        if published:
                            exe.parent.mkdir(parents=True)
                            exe.touch()
                    else:
                        self.assertEqual(command[command.index("-Mirror") + 1], "main")
                        self.assertEqual(command[command.index("-Set") + 1], "NetEcsPlayer")
                    stamp = "20261230-112233-00" + Path(selection).stem
                    out = root / "Logs/runs" / stamp
                    out.mkdir(parents=True)
                    data = dict(stamp=stamp, mirror="ci2" if is_build else "main", passed=True,
                                selectionPlan=selection, build=str(exe) if is_build else None,
                                phaseSeconds={"mirrorWait": 0.05})
                    (out / "run.json").write_text(json.dumps(data))
                    kwargs["stdout"].write(f"Evidence: {out}\r\n".encode())
                    return SimpleNamespace(returncode=0)

                with patch.object(parallel.subprocess, "run", fake), patch("builtins.print"):
                    result = parallel.execute(root, selected, root / "plan.json", False, harness.runner_command)
                self.assertEqual(result == 0, published)
                data = json.loads((root / "plan/summary.json").read_text())
                self.assertEqual(data["jobs"][1]["mirrorWait"], 0.05)

    def test_refuse_evidence_from_an_ineligible_mirror(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            selected = self.plan(["NetEcsPlayer"])

            def fake(command, **kwargs):
                selection = command[command.index("-SelectionPlan") + 1]
                primary = "-Mirror" in command
                if primary:
                    self.assertEqual(command[command.index("-Mirror") + 1], "main")
                else:
                    self.assertEqual(command[command.index("-Purpose") + 1], "additional")
                stamp = "20261230-112233-00" + Path(selection).stem
                out = root / "Logs/runs" / stamp
                out.mkdir(parents=True)
                (out / "run.json").write_text(json.dumps(dict(stamp=stamp, mirror="main", passed=True,
                                                              selectionPlan=selection)))
                kwargs["stdout"].write(f"Evidence: {out}\r\n".encode())
                return SimpleNamespace(returncode=0)

            with patch.object(parallel.subprocess, "run", fake), patch("builtins.print"):
                result = parallel.execute(root, selected, root / "plan.json", False, harness.runner_command)
            data = json.loads((root / "plan/summary.json").read_text())
            self.assertNotEqual(result, 0)
            self.assertEqual([j["passed"] for j in data["jobs"]], [True, False])
